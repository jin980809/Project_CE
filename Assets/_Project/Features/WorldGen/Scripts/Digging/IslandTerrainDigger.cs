using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 섬 땅을 삽으로 파는 곳(12-10). IslandWorld가 Play 때 붙이고 <see cref="TerrainDig.Current"/>로 알린다.
    /// 한 번에 약 반 미터씩 가운데는 평평하고 둘레는 비탈지게 파고, 흙 쌓기는 그 반대로 올린다. 가운데 높이는 .5m 단위라 이어 파면 평평한 토대가 된다.
    /// 판 자리를 메우거나 쌓은 자리를 팔 때는 처음 땅에서 멈춰 둘레와 평평해진다(높이 계산은 모두 <see cref="DigShape"/>).
    /// 윗면은 흙으로 칠하고 풀은 없앤다.
    ///
    /// 결과가 그때 땅 높이에 따라 달라지므로 판 자리를 순서대로 적어 두고, 저장·늦게 들어온 사람에게는 이 목록을 보낸다.
    /// 되돌릴 때(아침 되감기·저장본 되살리기)는 처음 땅으로 돌린 뒤 같은 순서로 다시 판다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class IslandTerrainDigger : MonoBehaviour, ITerrainDigger
    {
        // 이 높이(m) 아래로는 파지 않는다(해수면 0 + 여유). 더 파면 구덩이에 바닷물이 비친다.
        private const float MinBottom = .5f;
        // 높이 한도를 견줄 때의 오차(m). 높이맵이 16비트라 6.0으로 넣어도 6.0005처럼 읽힌다.
        private const float HeightEpsilon = .01f;
        // 원 안 격자 점이 이만큼(m)도 안 바뀌면 헛일로 보고 막는다(삽만 닳거나, 흙이 거저 나오거나 사라지지 않게).
        // 높이맵 오차(약 .003)보다는 커야 한다.
        private const float MinChange = .005f;
        // 파는 곳 둘레 이 거리(m) 안에 물(바다·연못)이 있으면 못 판다.
        private const float WaterMargin = 1.5f;
        // 파는 범위 둘레 이 거리(m) 안에 건물·나무·바위가 있으면 못 판다(가장자리에 걸친 것이 뜨지 않게).
        private const float ObjectMargin = .3f;
        // 덤불(Terrain 나무)은 몸통이 없어 점으로 보므로 조금 더 넓게 본다.
        private const float TreeMargin = .6f;
        private const float TreeCell = 8f;

        /// <summary>한 번 판 것을 되돌리는 데 필요한 것: 바꾸기 전에 잘라 둔 높이·텍스처·풀 조각.</summary>
        private sealed class DigUndo
        {
            public int HeightX, HeightZ;
            public float[,] Heights;
            public int AlphaX, AlphaZ;
            public float[,,] Alpha;
            public int DetailX, DetailZ;
            public int[][,] Details;
        }

        private readonly List<DigSpot> _digs = new List<DigSpot>();
        private readonly List<DigUndo> _undo = new List<DigUndo>();
        // 섬이 만들어지기 전에 온 판 자리. 섬이 생기면 순서대로 판다.
        private readonly List<DigSpot> _queued = new List<DigSpot>();
        private readonly Collider[] _hits = new Collider[64];
        private Dictionary<long, List<Vector2>> _treeCells;
        private int _treeCount = -1;
        private IslandWorld _world;
        private Terrain _terrain;
        private TerrainData _ownedCopy;

        public static IslandTerrainDigger Instance { get; private set; }

        /// <summary>저장본을 되살릴 때 아직 이 컴포넌트가 없으면 여기 두었다가 생길 때 맞춘다.</summary>
        internal static List<DigSpot> PendingRestore { get; set; }

        public bool Ready => _world != null && _world.Map != null && _world.Terrain != null && _world.Terrain.terrainData != null;

        public IReadOnlyList<DigSpot> Digs => _digs;

        private void Awake()
        {
            Instance = this;
            _world = GetComponent<IslandWorld>();
            if (_world != null) _world.Built += OnBuilt;
            if (PendingRestore != null)
            {
                _queued.AddRange(PendingRestore);
                PendingRestore = null;
            }
            TerrainDig.Register(this);
        }

        private void OnDestroy()
        {
            if (_world != null) _world.Built -= OnBuilt;
            TerrainDig.Unregister(this);
            if (Instance == this) Instance = null;
            if (_ownedCopy != null) Destroy(_ownedCopy);
        }

        // 섬을 새로 만들면 이전 섬에서 판 것은 의미가 없다(지형이 새것). 기다리던 판 자리만 새 섬에 판다.
        private void OnBuilt(IslandWorld world)
        {
            _digs.Clear();
            _undo.Clear();
            _trimmed.Clear();
            _treeCells = null;
            _treeCount = -1;
            if (_terrain != null && _terrain != world.Terrain && _ownedCopy != null)
            {
                Destroy(_ownedCopy);
                _ownedCopy = null;
            }
            _terrain = null;
            FlushQueued();
        }

        private void FlushQueued()
        {
            if (!Ready || _queued.Count == 0) return;
            var queued = _queued.ToArray();
            _queued.Clear();
            foreach (var spot in queued) DigNow(spot);
        }

        // ================= ITerrainDigger =================

        public bool CanDig(Vector3 center, out string reason) => CanChange(center, false, out reason);

        public bool CanFill(Vector3 center, out string reason) => CanChange(center, true, out reason);

        private bool CanChange(Vector3 center, bool fill, out string reason)
        {
            reason = null;
            if (!Ready)
            {
                reason = "섬이 아직 준비되지 않았어요";
                return false;
            }
            if (!Finite(center))
            {
                reason = fill ? "여기에는 흙을 쌓을 수 없어요" : "여기서는 땅을 팔 수 없어요";
                return false;
            }
            var field = _world.Map.Field;
            float x = center.x, z = center.z;
            float r = TerrainDig.Radius;
            if (!field.Contains(x - r, z - r) || !field.Contains(x + r, z + r))
            {
                reason = fill ? "여기에는 흙을 쌓을 수 없어요" : "여기서는 땅을 팔 수 없어요";
                return false;
            }
            float surface = SurfaceAt(x, z);
            var plan = PlanAt(_world.Terrain, x, z, fill);
            float target = plan.Target;
            // 쌓기도 물가는 막는다: 물 판정(마시기·수영)은 처음 땅으로 하므로 물을 메우면 흙 위에서 헤엄치게 된다.
            if (_world.WaterNear(new Vector3(x, surface, z), r + WaterMargin) != WaterKind.None)
            {
                reason = fill ? "물가에는 흙을 쌓을 수 없어요" : "물가에서는 땅을 팔 수 없어요";
                return false;
            }
            // 물가가 아니어도 낮은 땅은 바다 높이까지만 판다. 예전에는 이때도 "물가"라고 나와 까닭을 알 수 없었다(12-22 사용자).
            if (!fill && !plan.Restoring && target < MinBottom - HeightEpsilon)
            {
                reason = "바다 높이까지 파서 더 깊이 팔 수 없어요";
                return false;
            }
            // 섬이 처음 만들어졌을 때 높이(생성 데이터)보다 MaxDepth 넘게 못 내려가고, MaxHeight 넘게 못 올라간다.
            float original = field.SampleHeight(x, z);
            if (fill ? target - original > TerrainDig.MaxHeight + HeightEpsilon : original - target > TerrainDig.MaxDepth + HeightEpsilon)
            {
                reason = fill ? "더 높이 쌓을 수 없어요" : "더 깊이 팔 수 없어요";
                return false;
            }
            if (BlockedByObject(x, z, r + ObjectMargin, fill ? surface - .5f : target - .5f, fill ? target + 1.5f : surface + 2.5f))
            {
                reason = fill ? "건물·나무·바위가 있어서 쌓을 수 없어요" : "건물·나무·바위가 있어서 팔 수 없어요";
                return false;
            }
            if (BushNear(x, z, r + TreeMargin))
            {
                reason = fill ? "덤불이 있어서 쌓을 수 없어요" : "덤불이 있어서 팔 수 없어요";
                return false;
            }
            // 가운데는 비탈이라 목표와 달라도, 원 안 격자 점이 이미 다 목표에 닿아 있으면 해도 땅이 그대로다.
            if (plan.Change < MinChange)
            {
                reason = fill ? "조금 옆에 쌓아 주세요" : "조금 옆을 파 주세요";
                return false;
            }
            return true;
        }

        public float SurfaceAt(Vector3 position) => Ready ? SurfaceAt(position.x, position.z) : float.NegativeInfinity;

        // 밭(12-29): 지면 텍스처에서 모래·조개·바닷속·바위 몫이 절반 넘으면 흙이 없는 땅으로 본다.
        public bool CanFarm(Vector3 at, out string reason)
        {
            reason = null;
            if (!Ready)
            {
                reason = "섬이 아직 준비되지 않았어요";
                return false;
            }
            if (_world.WaterNear(at, .6f) != WaterKind.None)
            {
                reason = "물가에는 밭을 갈 수 없어요";
                return false;
            }
            var terrain = _world.Terrain;
            var td = terrain.terrainData;
            var origin = terrain.transform.position;
            int res = td.alphamapResolution;
            if (td.alphamapLayers == 0) return true;
            int x = Mathf.Clamp(Mathf.FloorToInt((at.x - origin.x) / td.size.x * res), 0, res - 1);
            int z = Mathf.Clamp(Mathf.FloorToInt((at.z - origin.z) / td.size.z * res), 0, res - 1);
            var alpha = td.GetAlphamaps(x, z, 1, 1);
            var roles = _world.Map.Rules.Surface;
            float barren = 0f;
            for (int l = 0; l < td.alphamapLayers; l++)
                if (l == roles.SeaFloor || l == roles.Beach || l == roles.Shells || l == roles.Shallow || l == roles.Rock) barren += alpha[0, 0, l];
            if (barren < .5f) return true;
            reason = "흙이나 풀밭에서만 밭을 갈 수 있어요";
            return false;
        }

        // 밭 밑에서 없앤 풀(칸마다 레이어별 양)과 그 칸을 덮은 밭 수. 이웃한 밭은 가장자리 칸을 함께 덮는다.
        private readonly Dictionary<Vector2Int, (int[] Grass, int Plots)> _trimmed = new Dictionary<Vector2Int, (int[], int)>();

        public void TrimGrass(Vector3 at, float half) => ChangeGrass(at, half, true);

        public void RestoreGrass(Vector3 at, float half) => ChangeGrass(at, half, false);

        private void ChangeGrass(Vector3 at, float half, bool trim)
        {
            if (!Ready) return;
            PrepareTerrain();
            var td = _terrain.terrainData;
            var origin = _world.Terrain.transform.position;
            int res = td.detailResolution, layers = td.detailPrototypes.Length;
            if (res == 0) return;
            float cell = td.size.x / res;
            int x0 = Mathf.Clamp(Mathf.FloorToInt((at.x - half - origin.x) / cell), 0, res - 1);
            int x1 = Mathf.Clamp(Mathf.FloorToInt((at.x + half - origin.x) / cell), 0, res - 1);
            int z0 = Mathf.Clamp(Mathf.FloorToInt((at.z - half - origin.z) / cell), 0, res - 1);
            int z1 = Mathf.Clamp(Mathf.FloorToInt((at.z + half - origin.z) / cell), 0, res - 1);
            int w = x1 - x0 + 1, h = z1 - z0 + 1;
            var grass = new int[layers][,];
            for (int l = 0; l < layers; l++) grass[l] = td.GetDetailLayer(x0, z0, w, h, l);
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                {
                    var key = new Vector2Int(x0 + i, z0 + j);
                    bool known = _trimmed.TryGetValue(key, out var kept);
                    if (trim)
                    {
                        if (!known) kept.Grass = new int[layers];
                        for (int l = 0; l < layers; l++)
                        {
                            if (!known) kept.Grass[l] = grass[l][j, i];
                            grass[l][j, i] = 0;
                        }
                        kept.Plots++;
                        _trimmed[key] = kept;
                    }
                    else if (known && --kept.Plots > 0) _trimmed[key] = kept;
                    else if (known)
                    {
                        for (int l = 0; l < layers; l++) grass[l][j, i] = kept.Grass[l];
                        _trimmed.Remove(key);
                    }
                }
            for (int l = 0; l < layers; l++) td.SetDetailLayer(x0, z0, l, grass[l]);
        }

        public void Dig(DigSpot spot)
        {
            if (!Ready)
            {
                _queued.Add(spot);
                return;
            }
            DigNow(spot);
        }

        public void ReplaceAll(IReadOnlyList<DigSpot> digs)
        {
            if (!Ready)
            {
                // 아직 판 것이 없다(섬이 생기면 OnBuilt가 지운다). 기다리는 목록만 바꾼다.
                _queued.Clear();
                if (digs != null) _queued.AddRange(digs);
                return;
            }
            UndoAll();
            if (digs == null) return;
            foreach (var spot in digs) DigNow(spot);
        }

        // ================= 파기·쌓기 =================

        private void DigNow(DigSpot spot)
        {
            PrepareTerrain();
            var td = _terrain.terrainData;
            var origin = _terrain.transform.position;
            var plan = PlanAt(_terrain, spot.x, spot.y, spot.Fill);
            var undo = new DigUndo { HeightX = plan.X, HeightZ = plan.Z, Heights = plan.Before };
            td.SetHeights(plan.X, plan.Z, plan.After);
            PaintSoil(td, origin, spot.x, spot.y, undo);
            ClearGrass(td, origin, spot.x, spot.y, undo);
            _undo.Add(undo);
            _digs.Add(spot);
        }

        private float SurfaceAt(float x, float z) => _world.Terrain.SampleHeight(new Vector3(x, 0f, z)) + _world.Terrain.transform.position.y;

        // 파거나 쌓은 뒤의 높이(지형에 넣기 전). 규칙은 DigShape.
        private struct Plan
        {
            public int X, Z;
            public float[,] Before, After;
            public float Change, Target;
            public bool Restoring;
        }

        private Plan PlanAt(Terrain terrain, float x, float z, bool fill)
        {
            var td = terrain.terrainData;
            var origin = terrain.transform.position;
            var field = _world.Map.Field;
            var size = td.size;
            float r = DigShape.RestoreReach;
            int res = td.heightmapResolution;
            float cellX = size.x / (res - 1), cellZ = size.z / (res - 1);
            int x0 = Mathf.Clamp(Mathf.FloorToInt((x - r - origin.x) / cellX), 0, res - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt((x + r - origin.x) / cellX), 0, res - 1);
            int z0 = Mathf.Clamp(Mathf.FloorToInt((z - r - origin.z) / cellZ), 0, res - 1);
            int z1 = Mathf.Clamp(Mathf.CeilToInt((z + r - origin.z) / cellZ), 0, res - 1);
            int w = x1 - x0 + 1, h = z1 - z0 + 1;
            var plan = new Plan { X = x0, Z = z0, Before = td.GetHeights(x0, z0, w, h) };
            var now = new float[h, w];
            var original = new float[h, w];
            var distance = new float[h, w];
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                {
                    float dx = origin.x + (x0 + i) * cellX - x, dz = origin.z + (z0 + j) * cellZ - z;
                    distance[j, i] = Mathf.Sqrt(dx * dx + dz * dz);
                    now[j, i] = origin.y + plan.Before[j, i] * size.y;
                    // 지형 격자는 생성 데이터의 격자와 같다(IslandWorld가 그대로 넣는다).
                    original[j, i] = field.Heights[field.Index(x0 + i, z0 + j)];
                }
            var shaped = (float[,])now.Clone();
            plan.Change = DigShape.Apply(shaped, original, distance, TerrainDig.Radius, SurfaceAt(x, z), field.SampleHeight(x, z), fill,
                fill ? TerrainDig.MaxHeight : TerrainDig.MaxDepth, out plan.Target, out plan.Restoring);
            plan.After = (float[,])plan.Before.Clone();
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                    if (shaped[j, i] != now[j, i]) plan.After[j, i] = Mathf.Clamp01((shaped[j, i] - origin.y) / size.y);
            return plan;
        }

        // 지면 텍스처: 원 안 텍셀을 흙(Mud 역할) 하나로. 텍스처 격자가 약 2.3m라 가장자리 텍셀은 덮인 만큼만 섞는다.
        private void PaintSoil(TerrainData td, Vector3 origin, float x, float z, DigUndo undo)
        {
            int layers = td.alphamapLayers;
            int soil = SoilLayer(td);
            if (soil < 0) return;
            int res = td.alphamapResolution;
            float texel = td.size.x / res;
            float r = TerrainDig.Radius;
            float reach = r + texel;
            int x0 = Mathf.Clamp(Mathf.FloorToInt((x - reach - origin.x) / texel), 0, res - 1);
            int x1 = Mathf.Clamp(Mathf.FloorToInt((x + reach - origin.x) / texel), 0, res - 1);
            int z0 = Mathf.Clamp(Mathf.FloorToInt((z - reach - origin.z) / texel), 0, res - 1);
            int z1 = Mathf.Clamp(Mathf.FloorToInt((z + reach - origin.z) / texel), 0, res - 1);
            var alpha = td.GetAlphamaps(x0, z0, x1 - x0 + 1, z1 - z0 + 1);
            undo.AlphaX = x0;
            undo.AlphaZ = z0;
            undo.Alpha = (float[,,])alpha.Clone();
            for (int j = 0; j <= z1 - z0; j++)
            {
                float dz = origin.z + (z0 + j + .5f) * texel - z;
                for (int i = 0; i <= x1 - x0; i++)
                {
                    float dx = origin.x + (x0 + i + .5f) * texel - x;
                    float cover = Mathf.Clamp01((r + texel * .5f - Mathf.Sqrt(dx * dx + dz * dz)) / texel);
                    if (cover <= 0f) continue;
                    for (int l = 0; l < layers; l++) alpha[j, i, l] *= 1f - cover;
                    alpha[j, i, soil] += cover;
                }
            }
            td.SetAlphamaps(x0, z0, alpha);
        }

        // 흙 레이어 번호(Mud 역할, 없으면 Rock). 없으면 -1.
        private int SoilLayer(TerrainData td)
        {
            int layers = td.alphamapLayers;
            int soil = _world.Map.Rules.Surface.Mud;
            if (soil < 0 || soil >= layers) soil = _world.Map.Rules.Surface.Rock;
            return soil >= 0 && soil < layers ? soil : -1;
        }

        // 풀·해초(디테일): 원에 걸친 칸은 모두 비운다.
        private void ClearGrass(TerrainData td, Vector3 origin, float x, float z, DigUndo undo)
        {
            int layers = td.detailPrototypes.Length;
            if (layers == 0) return;
            int res = td.detailResolution;
            float cell = td.size.x / res;
            float reach = TerrainDig.Radius + cell * .5f;
            int x0 = Mathf.Clamp(Mathf.FloorToInt((x - reach - origin.x) / cell), 0, res - 1);
            int x1 = Mathf.Clamp(Mathf.FloorToInt((x + reach - origin.x) / cell), 0, res - 1);
            int z0 = Mathf.Clamp(Mathf.FloorToInt((z - reach - origin.z) / cell), 0, res - 1);
            int z1 = Mathf.Clamp(Mathf.FloorToInt((z + reach - origin.z) / cell), 0, res - 1);
            int w = x1 - x0 + 1, h = z1 - z0 + 1;
            // 판 자리는 밭을 치워도 풀이 돌아오지 않는다.
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                {
                    float dx = origin.x + (x0 + i + .5f) * cell - x, dz = origin.z + (z0 + j + .5f) * cell - z;
                    if (dx * dx + dz * dz <= reach * reach) _trimmed.Remove(new Vector2Int(x0 + i, z0 + j));
                }
            undo.DetailX = x0;
            undo.DetailZ = z0;
            undo.Details = new int[layers][,];
            for (int l = 0; l < layers; l++)
            {
                var detail = td.GetDetailLayer(x0, z0, w, h, l);
                undo.Details[l] = (int[,])detail.Clone();
                for (int j = 0; j < h; j++)
                {
                    float dz = origin.z + (z0 + j + .5f) * cell - z;
                    for (int i = 0; i < w; i++)
                    {
                        float dx = origin.x + (x0 + i + .5f) * cell - x;
                        if (dx * dx + dz * dz <= reach * reach) detail[j, i] = 0;
                    }
                }
                td.SetDetailLayer(x0, z0, l, detail);
            }
        }

        // 처음 땅으로: 판 순서의 반대로 잘라 둔 조각을 붙인다.
        private void UndoAll()
        {
            if (_undo.Count > 0 && _terrain != null && _terrain.terrainData != null)
            {
                var td = _terrain.terrainData;
                for (int k = _undo.Count - 1; k >= 0; k--)
                {
                    var undo = _undo[k];
                    td.SetHeights(undo.HeightX, undo.HeightZ, undo.Heights);
                    if (undo.Alpha != null) td.SetAlphamaps(undo.AlphaX, undo.AlphaZ, undo.Alpha);
                    if (undo.Details != null)
                        for (int l = 0; l < undo.Details.Length && l < td.detailPrototypes.Length; l++)
                            td.SetDetailLayer(undo.DetailX, undo.DetailZ, l, undo.Details[l]);
                }
            }
            _undo.Clear();
            _digs.Clear();
        }

        // 에디터에서는 씬에 배치된 섬(Build WorldGen Test Scene)의 TerrainData가 에셋이라, 그대로 고치면 Play를 끝내도 판 땅이 남는다.
        // 처음 팔 때 복사본으로 바꿔 끼운다. 게임 중에 만든 섬(에셋 아님)이나 빌드에서는 그대로 쓴다.
        private void PrepareTerrain()
        {
            if (_terrain == _world.Terrain) return;
            _terrain = _world.Terrain;
#if UNITY_EDITOR
            var data = _terrain.terrainData;
            if (!UnityEditor.AssetDatabase.Contains(data)) return;
            var copy = Instantiate(data);
            copy.name = data.name + " (Play 중 판 땅)";
            _terrain.terrainData = copy;
            var collider = _terrain.GetComponent<TerrainCollider>();
            if (collider != null) collider.terrainData = copy;
            if (_ownedCopy != null) Destroy(_ownedCopy);
            _ownedCopy = copy;
#endif
        }

        // ================= 막는 것 =================

        // 원기둥(bottom ~ top, 반지름 radius) 안에 걸친 고정된 물체(건물·시설·채집 나무·바위·비행기 등)가 있는지.
        private bool BlockedByObject(float x, float z, float radius, float bottom, float top)
        {
            var low = new Vector3(x, bottom + radius, z);
            var high = new Vector3(x, Mathf.Max(top - radius, low.y), z);
            int count = Physics.OverlapCapsuleNonAlloc(low, high, radius, _hits, ObjectMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = _hits[i];
                if (!Blocks(hit)) continue;
                // 원기둥 위아래 둥근 끝에만 걸친 것은 빼고, 원 안(평면 거리)에 걸쳤는지 한 번 더 본다.
                // 바위·건물은 오목한 MeshCollider라 Collider.ClosestPoint를 못 쓰므로 바운딩 박스로 넉넉하게 본다.
                var bounds = hit.bounds;
                var closest = bounds.ClosestPoint(new Vector3(x, Mathf.Clamp(bounds.center.y, bottom, top), z));
                float dx = closest.x - x, dz = closest.z - z;
                if (dx * dx + dz * dz <= radius * radius) return true;
            }
            return false;
        }

        // 땅(지형)과 허리 끈은 빼고 본다.
        private static int ObjectMask => ~((1 << WorldLayers.Ground) | (1 << WorldLayers.Carried));

        // 사람·동물은 CharacterController·Rigidbody·Animator가 있어 건너뛴다(파면 구덩이로 떨어질 뿐). 땅에 떨어진 물건(Rigidbody)도.
        private static bool Blocks(Collider hit)
        {
            if (hit == null || hit is TerrainCollider || hit is CharacterController || hit.attachedRigidbody != null) return false;
            // 그루터기는 밑을 파서 치우는 것이라 막지 않는다.
            if (hit.TryGetComponent<SoftObstacle>(out _)) return false;
            return hit.GetComponentInParent<Animator>() == null && hit.GetComponentInParent<CharacterController>() == null;
        }

        // 덤불 같은 비채집 식생은 Terrain 나무(콜라이더 없음)라 따로 본다. 위치는 칸으로 나눠 한 번만 모아 둔다.
        private bool BushNear(float x, float z, float reach)
        {
            var td = _world.Terrain.terrainData;
            if (_treeCells == null || _treeCount != td.treeInstanceCount) IndexTrees(td);
            int cx0 = Mathf.FloorToInt((x - reach) / TreeCell), cx1 = Mathf.FloorToInt((x + reach) / TreeCell);
            int cz0 = Mathf.FloorToInt((z - reach) / TreeCell), cz1 = Mathf.FloorToInt((z + reach) / TreeCell);
            for (int cz = cz0; cz <= cz1; cz++)
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    if (!_treeCells.TryGetValue(CellKey(cx, cz), out var list)) continue;
                    foreach (var p in list)
                    {
                        // 열매·가지를 다 따서 잠시 사라진 덤불은 없는 것으로 본다(12-11, Core ClearedBushes).
                        if (ClearedBushes.Contains(p.x, p.y)) continue;
                        float dx = p.x - x, dz = p.y - z;
                        if (dx * dx + dz * dz <= reach * reach) return true;
                    }
                }
            return false;
        }

        private void IndexTrees(TerrainData td)
        {
            _treeCells = new Dictionary<long, List<Vector2>>();
            _treeCount = td.treeInstanceCount;
            var origin = _world.Terrain.transform.position;
            foreach (var tree in td.treeInstances)
            {
                float x = origin.x + tree.position.x * td.size.x;
                float z = origin.z + tree.position.z * td.size.z;
                long key = CellKey(Mathf.FloorToInt(x / TreeCell), Mathf.FloorToInt(z / TreeCell));
                if (!_treeCells.TryGetValue(key, out var list)) _treeCells[key] = list = new List<Vector2>();
                list.Add(new Vector2(x, z));
            }
        }

        private static long CellKey(int x, int z) => ((long)x << 32) ^ (uint)z;

        private static bool Finite(Vector3 v) =>
            !float.IsNaN(v.x) && !float.IsNaN(v.y) && !float.IsNaN(v.z) && !float.IsInfinity(v.x) && !float.IsInfinity(v.y) && !float.IsInfinity(v.z);
    }
}

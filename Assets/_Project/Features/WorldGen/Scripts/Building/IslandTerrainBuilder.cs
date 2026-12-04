using System.Diagnostics;
using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 시드로 섬 높이맵을 만들고 청크 메시·콜라이더·바다를 씬에 배치합니다. (런타임 생성)
    /// 지금은 오프라인 테스트용으로 Awake에서 바로 만들고, 네트워크를 붙일 때는 서버가 보낸 시드로 Build(seed)를 부릅니다.
    /// 사냥이 지면·장애물을 레이어로 구분하므로 청크는 WorldLayers.Ground, 자연물·장소는 WorldLayers.Obstacle에 둡니다.
    /// 시드마다 동물 서식지(IslandHabitat)도 계산해 IWildlifeHabitat로 내줍니다.
    /// </summary>
    public class IslandTerrainBuilder : MonoBehaviour, IWildlifeHabitat, IWaterMap, IIslandMap
    {
        [SerializeField] private IslandGenSettings _settings;
        [Tooltip("섬 시드. 같은 시드면 항상 같은 섬이 나옵니다.")]
        [SerializeField] private long _seed = 12345;
        [Tooltip("켜면 Play할 때마다 시드를 무작위로 바꿉니다. (테스트용)")]
        [SerializeField] private bool _randomSeedOnPlay;
        [SerializeField] private bool _buildOnAwake = true;

        [Header("머티리얼 (TerrainSurface 순서: 모래, 풀, 바위)")]
        [SerializeField] private Material _sandMaterial;
        [SerializeField] private Material _grassMaterial;
        [SerializeField] private Material _rockMaterial;
        [SerializeField] private Material _waterMaterial;

        [Header("장소와 자연물")]
        [SerializeField] private WorldPropCatalog _propCatalog;
        [SerializeField] private bool _buildProps = true;
        [SerializeField] private bool _buildPonds = true;

        [Header("테스트")]
        [Tooltip("생성 후 섬 중앙 땅 위로 옮길 대상 (플레이어 등). 비워 두면 옮기지 않습니다.")]
        [SerializeField] private Transform _spawnTarget;

        private Transform _chunkRoot;
        // 월드 좌표의 동물 서식지. 섬을 다시 만들 때마다 새로 채웁니다.
        private readonly List<Vector3> _habitat = new List<Vector3>();
        [SerializeField, HideInInspector] private Transform _generatedRoot;
        [SerializeField, HideInInspector] private List<Mesh> _ownedMeshes = new List<Mesh>();

        public IslandHeightmap Heightmap { get; private set; }

        // 미니맵·전체 지도용 그림. 처음 쓸 때 그리고, 섬을 다시 만들면 지운다.
        private Texture2D _mapTexture;

        public Texture2D MapTexture
        {
            get
            {
                if (_mapTexture == null && Heightmap != null && _settings != null) _mapTexture = IslandMapPainter.Paint(Heightmap, _settings);
                return _mapTexture;
            }
        }

        public Rect MapArea
        {
            get
            {
                if (Heightmap == null) return default;
                var min = transform.TransformPoint(new Vector3(Heightmap.OriginX, 0f, Heightmap.OriginZ));
                var max = transform.TransformPoint(new Vector3(Heightmap.OriginX + Heightmap.WidthMeters, 0f, Heightmap.OriginZ + Heightmap.DepthMeters));
                return Rect.MinMaxRect(Mathf.Min(min.x, max.x), Mathf.Min(min.z, max.z), Mathf.Max(min.x, max.x), Mathf.Max(min.z, max.z));
            }
        }
        public ulong Seed => (ulong)_seed;
        public bool HabitatReady => Heightmap != null;
        public IReadOnlyList<Vector3> HabitatPoints => _habitat;

        private void Awake()
        {
            if (!_buildOnAwake) return;
            if (_randomSeedOnPlay) _seed = (long)((ulong)System.DateTime.UtcNow.Ticks * 0x9E3779B97F4A7C15UL);
            Build((ulong)_seed);
        }

        /// <summary>이전 섬을 지우고 시드로 새 섬을 만듭니다.</summary>
        public void Build(ulong seed)
        {
            if (_settings == null)
            {
                Debug.LogError("[IslandTerrainBuilder] IslandGenSettings가 비어 있습니다.", this);
                return;
            }

            _seed = (long)seed;
            Clear();

            var watch = Stopwatch.StartNew();
            Heightmap = IslandTerrainGenerator.Generate(seed, _settings);
            long genMs = watch.ElapsedMilliseconds;

            _generatedRoot = new GameObject("GeneratedIsland").transform;
            _generatedRoot.SetParent(transform, false);
            MarkTemporary(_generatedRoot.gameObject);
            _chunkRoot = new GameObject("Chunks").transform;
            _chunkRoot.SetParent(_generatedRoot, false);
            MarkTemporary(_chunkRoot.gameObject);
            var materials = new[] { _sandMaterial, _grassMaterial, _rockMaterial };

            int cellsX = Heightmap.PointsX - 1;
            int cellsZ = Heightmap.PointsZ - 1;
            int chunk = _settings.ChunkCells;
            int chunkCount = 0;
            for (int z0 = 0; z0 < cellsZ; z0 += chunk)
            {
                for (int x0 = 0; x0 < cellsX; x0 += chunk)
                {
                    int w = Mathf.Min(chunk, cellsX - x0);
                    int d = Mathf.Min(chunk, cellsZ - z0);
                    if (IsDeepSea(x0, z0, w, d)) continue;
                    CreateChunk(x0, z0, w, d, materials);
                    chunkCount++;
                }
            }

            CreateWater();
            if (_buildPonds) CreatePonds();
            if (_buildProps) CreateProps();
            CreateHabitat();
            PlaceSpawnTarget();

            Debug.Log($"[IslandTerrainBuilder] 시드 {seed} · 생성 {genMs}ms · 메시 {watch.ElapsedMilliseconds - genMs}ms · " +
                      $"{Heightmap.Archetype} · 청크 {chunkCount}개 · 연못 {Heightmap.Ponds.Count} · 장소 {Heightmap.Landmarks.Count} · 소품 {Heightmap.Props.Count} · 서식지 {_habitat.Count} · 체크섬 {Heightmap.ComputeContentChecksum():X16}", this);
        }

        public void Clear()
        {
            // 에디터 미리보기에서도 쓰므로 DestroyImmediate/Destroy를 구분합니다.
            if (_generatedRoot != null)
            {
                // 같은 프레임에 다시 생성해도 이전 콜라이더와 겹치지 않게 먼저 비활성화합니다.
                _generatedRoot.gameObject.SetActive(false);
                Release(_generatedRoot.gameObject);
            }
            foreach (var mesh in _ownedMeshes) if (mesh != null) Release(mesh);
            _ownedMeshes.Clear();
            _generatedRoot = null;
            _chunkRoot = null;
            _habitat.Clear();
            if (_mapTexture != null) Release(_mapTexture);
            _mapTexture = null;
            Heightmap = null;
        }

        private void OnDestroy() => Clear();
        private static void Release(Object value)
        {
            if (Application.isPlaying) Destroy(value);
            else DestroyImmediate(value);
        }

        /// <summary>월드 좌표의 지면 높이(m). 섬이 아직 없으면 0.</summary>
        public float GetHeight(float worldX, float worldZ)
        {
            if (Heightmap == null) return transform.position.y;
            var local = transform.InverseTransformPoint(new Vector3(worldX, transform.position.y, worldZ));
            return transform.TransformPoint(new Vector3(local.x, Heightmap.SampleHeight(local.x, local.z), local.z)).y;
        }

        // 물을 뜰 수 있는 수면 아래 깊이(m). 젖은 모래 정도로는 뜨지 못한다.
        private const float ScoopDepth = 0.05f;
        private static readonly Vector2[] WaterProbes =
            { Vector2.zero, Vector2.right, Vector2.left, Vector2.up, Vector2.down, new Vector2(.7f, .7f), new Vector2(-.7f, .7f), new Vector2(.7f, -.7f), new Vector2(-.7f, -.7f) };

        /// <summary>바다는 이 물체의 높이(바다 평면), 연못은 생성한 연못 수면. 둘레 몇 군데를 찍어 물가에서도 뜰 수 있게 합니다.</summary>
        public WaterKind WaterNear(Vector3 position, float reach)
        {
            if (Heightmap == null) return WaterKind.None;
            bool sea = false;
            foreach (var probe in WaterProbes)
            {
                var world = position + new Vector3(probe.x, 0f, probe.y) * reach;
                var local = transform.InverseTransformPoint(world);
                float ground = Heightmap.SampleHeight(local.x, local.z);
                foreach (var pond in Heightmap.Ponds)
                    if (pond.Contains(local.x, local.z) && ground < pond.WaterHeight - ScoopDepth) return WaterKind.Fresh;
                if (ground < -ScoopDepth) sea = true;
            }
            return sea ? WaterKind.Sea : WaterKind.None;
        }

        private void CreateChunk(int x0, int z0, int w, int d, Material[] materials)
        {
            var mesh = IslandChunkMeshBuilder.Build(Heightmap, _settings, x0, z0, w, d);
            _ownedMeshes.Add(mesh);
            var go = new GameObject($"Chunk_{x0 / _settings.ChunkCells}_{z0 / _settings.ChunkCells}");
            go.transform.SetParent(_chunkRoot, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = materials;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            go.layer = WorldLayers.Ground;
            MarkTemporary(go);
            MarkTemporary(mesh);
        }

        // 에디터에서 미리 생성한 섬이 씬 파일에 저장되지 않게 합니다. (메시가 씬에 통째로 들어가 수십 MB가 되는 것 방지)
        private static void MarkTemporary(Object obj)
        {
            if (!Application.isPlaying) obj.hideFlags = HideFlags.DontSave;
        }

        // 청크 전체가 깊은 바다(바닥이 해수면 3m 아래보다 깊음)면 메시를 만들지 않습니다. 바다 평면이 가립니다.
        private bool IsDeepSea(int x0, int z0, int w, int d)
        {
            const short limitCm = -300;
            for (int z = z0; z <= z0 + d; z++)
                for (int x = x0; x <= x0 + w; x++)
                    if (Heightmap.GetCm(x, z) > limitCm) return false;
            return true;
        }

        private void CreateWater()
        {
            if (_waterMaterial == null) return;
            var water = GameObject.CreatePrimitive(PrimitiveType.Plane);
            water.name = "Water";
            water.transform.SetParent(_generatedRoot, false);
            MarkTemporary(water);
            // Plane 기본 크기가 10m라 섬 영역 + 여백만큼 늘립니다.
            water.transform.localScale = new Vector3(Heightmap.WidthMeters / 10f * 1.6f, 1f, Heightmap.DepthMeters / 10f * 1.6f);
            if (Application.isPlaying) Destroy(water.GetComponent<Collider>());
            else DestroyImmediate(water.GetComponent<Collider>());
            var renderer = water.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = _waterMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private void PlaceSpawnTarget()
        {
            if (_spawnTarget == null) return;
            var camp = Heightmap.Landmarks[0];
            // 캠프 모델 중심(화덕)과 겹치지 않는 평탄한 부지에 시작합니다.
            float z = camp.Z - 8f * camp.Scale;
            var position = transform.TransformPoint(new Vector3(camp.X, Heightmap.SampleHeight(camp.X, z) + 0.15f, z));
            // CharacterController가 켜져 있으면 위치를 덮어쓰므로 잠깐 끕니다.
            var controller = _spawnTarget.GetComponent<CharacterController>();
            bool wasEnabled = controller != null && controller.enabled;
            if (wasEnabled) controller.enabled = false;
            _spawnTarget.position = position;
            if (wasEnabled) controller.enabled = true;
        }

        private void CreateProps()
        {
            var catalog = _propCatalog != null ? _propCatalog : Resources.Load<WorldPropCatalog>(WorldPropCatalog.DefaultResourcePath);
            if (catalog == null)
            {
                Debug.LogWarning("[IslandTerrainBuilder] 소품 카탈로그가 없습니다. ProjectCE > WorldGen > Prepare World Props를 실행하세요.", this);
                return;
            }
            var root = new GameObject("PlacesAndNature").transform;
            root.SetParent(_generatedRoot, false);
            MarkTemporary(root.gameObject);
            var prefabs = new Dictionary<WorldPropKind, GameObject>();
            foreach (WorldPropKind kind in System.Enum.GetValues(typeof(WorldPropKind)))
            {
                prefabs[kind] = catalog.Find(kind);
                if (prefabs[kind] == null) Debug.LogWarning($"[IslandTerrainBuilder] 소품 프리팹 누락: {kind}", this);
            }
            foreach (var list in new[] { Heightmap.Landmarks, Heightmap.Props })
                foreach (var point in list)
                {
                    var prefab = prefabs[point.Kind];
                    if (prefab == null) continue;
                    var go = Instantiate(prefab, root);
                    go.name = point.Kind.ToString();
                    go.transform.localPosition = new Vector3(point.X, point.Y, point.Z);
                    go.transform.localRotation = Quaternion.Euler(0f, point.Yaw, 0f);
                    go.transform.localScale = prefab.transform.localScale * point.Scale;
                    foreach (var child in go.GetComponentsInChildren<Transform>(true))
                    {
                        child.gameObject.layer = WorldLayers.Obstacle;
                        MarkTemporary(child.gameObject);
                    }
                }
        }

        // 서식지는 지형·배치 체크섬에 넣지 않습니다. 동물 배치를 바꿔도 같은 시드의 섬 모양은 그대로입니다.
        private void CreateHabitat()
        {
            foreach (var point in IslandHabitat.Compute(Heightmap, _settings))
                _habitat.Add(transform.TransformPoint(new Vector3(point.X, point.Y, point.Z)));
        }

        private void CreatePonds()
        {
            if (_waterMaterial == null) return;
            foreach (var pond in Heightmap.Ponds)
            {
                const int segments = 64;
                var vertices = new Vector3[segments + 1];
                var triangles = new int[segments * 3];
                for (int i = 0; i < segments; i++)
                {
                    float angle = i * Mathf.PI * 2f / segments;
                    // 수면 가장자리를 한 칸 안쪽으로 넣어 격자 보간으로 인한 제방 관통을 피합니다.
                    float inset = Mathf.Clamp01(1f - Heightmap.CellSize / Mathf.Min(pond.RadiusX, pond.RadiusZ));
                    vertices[i + 1] = new Vector3(Mathf.Cos(angle) * pond.RadiusX * Mathf.Max(0.1f, pond.ShoreRadius(angle) - (1f - inset)), 0f, Mathf.Sin(angle) * pond.RadiusZ * Mathf.Max(0.1f, pond.ShoreRadius(angle) - (1f - inset)));
                    triangles[i * 3] = 0;
                    triangles[i * 3 + 1] = (i + 1) % segments + 1;
                    triangles[i * 3 + 2] = i + 1;
                }
                var mesh = new Mesh { name = "PondSurface", vertices = vertices, triangles = triangles };
                mesh.RecalculateNormals(); mesh.RecalculateBounds();
                MarkTemporary(mesh); _ownedMeshes.Add(mesh);
                var water = new GameObject("Pond");
                water.transform.SetParent(_generatedRoot, false);
                water.transform.localPosition = new Vector3(pond.X, pond.WaterHeight, pond.Z);
                water.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = water.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _waterMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                MarkTemporary(water);
            }
        }
    }
}


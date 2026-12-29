using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using ProjectCE.Core;
using ProjectCE.Shared.Procedural;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 시드로 Pure Nature 섬(Terrain + 나무·바위·수중 식물 + 시작 캠프)을 만드는 진입점.
    /// 오프라인 테스트는 Awake에서 바로 만들고, 호스트-클라이언트 방식에서는 IslandNetworkSeed가 받은 시드로 Build(seed)를 부릅니다.
    /// 같은 시드면 생성 결과(IslandMap)가 같으므로 맵 데이터는 보내지 않고 시드만 맞추면 됩니다.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public sealed partial class IslandWorld : MonoBehaviour, IWildlifeHabitat
    {
        [SerializeField] private IslandSeedSettings _settings;
        [SerializeField] private IslandBiomeProfile _profile;
        [Tooltip("섬 시드. 같은 시드면 항상 같은 섬이 나옵니다.")]
        [SerializeField] private long _seed = 12345;
        [Tooltip("켜면 Play할 때마다 시드를 무작위로 바꿉니다.")]
        [SerializeField] private bool _randomSeedOnPlay;
        [Tooltip("네트워크 씬에서는 끄고 IslandNetworkSeed가 Build를 부르게 합니다.")]
        [SerializeField] private bool _buildOnAwake = true;
        [Tooltip("생성 후 시작 캠프 옆으로 옮길 대상(플레이어). 비워 두면 옮기지 않습니다.")]
        [SerializeField] private Transform _spawnTarget;
        [Tooltip("이 거리보다 먼 나무·바위는 그리지 않습니다(쿼터뷰 기준). 0이면 끔")]
        [SerializeField, Min(0f)] private float _objectCullDistance = 220f;

        [Tooltip("씬에 미리 배치해 둔 섬(Build WorldGen Test Scene이 채움). 시드와 생성 결과가 같으면 Play할 때 다시 만들지 않고 그대로 씁니다.")]
        [SerializeField] private Transform _placed;
        [SerializeField] private uint _placedChecksum;

        private readonly Dictionary<int, GameObject> _objects = new Dictionary<int, GameObject>();
        private TerrainData _terrainData;
        private Transform _generated;
        private Action<TerrainData> _persistTerrain;
        // 이번 Build에 쓸 검증 결과·지형 배열(대기실에서 미리 계산했거나 Build가 계산함). Build가 끝나면 놓는다.
        private IslandPrebuilt _prebuilt;
        // 아직 지형에 넣지 않은 풀 배열. 바위 밑 식물을 지운 뒤 한 번만 넣는다(ClearPlantsUnderRocks).
        private byte[][] _pendingDetails;

        public static IslandWorld Current { get; private set; }
        public event Action<IslandWorld> Built;

        public IslandMap Map { get; private set; }
        public Terrain Terrain { get; private set; }
        public ulong Seed => Map != null ? Map.Seed : (ulong)_seed;
        public float MaxWadeDepth => _settings != null ? _settings.MaxWadeDepth : 1.2f;
        public bool HabitatReady => Map != null;
        public IReadOnlyList<Vector3> HabitatPoints => Map != null ? (IReadOnlyList<Vector3>)Map.Habitat : Array.Empty<Vector3>();

        private readonly List<WildlifeZone> _zones = new List<WildlifeZone>();
        private IslandMap _zonesMap;

        /// <summary>생성 데이터의 멧돼지·늑대 서식지(L02). 늑대 서식지 가운데에 뼈 굴이 있습니다. 섬이 바뀌면 다시 모읍니다.</summary>
        public IReadOnlyList<WildlifeZone> Zones
        {
            get
            {
                if (Map == null) return Array.Empty<WildlifeZone>();
                if (_zonesMap != Map)
                {
                    _zonesMap = Map;
                    _zones.Clear();
                    foreach (var l in Map.Landmarks)
                    {
                        if (l.Kind == IslandLandmarkKind.BoarHabitat)
                            _zones.Add(new WildlifeZone { Kind = WildlifeZoneKind.Boar, Center = l.Position, Gather = Wallow(l.Position), Radius = l.Radius });
                        else if (l.Kind == IslandLandmarkKind.WolfHabitat)
                            _zones.Add(new WildlifeZone { Kind = WildlifeZoneKind.Wolf, Center = l.Position, Gather = DenFront(l.Position), Radius = l.Radius });
                        else if (l.Kind == IslandLandmarkKind.GameMeadow)
                            _zones.Add(new WildlifeZone { Kind = WildlifeZoneKind.Meadow, Center = l.Position, Gather = l.Position, Radius = l.Radius });
                    }
                }
                return _zones;
            }
        }

        private Vector3 Wallow(Vector3 fallback)
        {
            foreach (var l in Map.Landmarks)
                if (l.Kind == IslandLandmarkKind.MudWallow) return l.Position;
            return fallback;
        }

        // 굴 입구(가운데에서 약 16m) 앞 트인 땅까지의 거리(m).
        private const float DenFrontDistance = 28f;

        private Vector3 DenFront(Vector3 fallback)
        {
            foreach (var l in Map.Landmarks)
            {
                if (l.Kind != IslandLandmarkKind.WolfDen) continue;
                var p = l.Position + Quaternion.Euler(0f, l.Yaw, 0f) * Vector3.forward * DenFrontDistance;
                p.y = Map.Field.SampleHeight(p.x, p.z);
                return p;
            }
            return fallback;
        }

        /// <summary>배치 Id로 생성된 오브젝트를 찾습니다(채집 상태 동기화용).</summary>
        public bool TryGetObject(int id, out GameObject go) => _objects.TryGetValue(id, out go);

        private void Awake()
        {
            Current = this;
            // 삽으로 땅 파기(12-10). Build보다 먼저 붙여야 Built 소식을 받는다.
            if (GetComponent<IslandTerrainDigger>() == null) gameObject.AddComponent<IslandTerrainDigger>();
            if (!_buildOnAwake) return;
            Build(_randomSeedOnPlay ? NewSeed() : (ulong)_seed);
        }

        private void OnDestroy()
        {
            if (Current == this) Current = null;
            if (_terrainData != null) Destroy(_terrainData);
        }

        /// <summary>
        /// 섬 만들기 한 단계가 끝났다는 알림(<see cref="BuildSteps"/>). Progress(0~1)·Label은 다음에 할 일이다.
        /// 다음 단계는 한 프레임 안에 끝나므로, 그 프레임 동안 화면에 이 글을 보여 주면 된다.
        /// </summary>
        public readonly struct BuildStep
        {
            public BuildStep(float progress, string label, bool finishing = false)
            {
                Progress = progress;
                Label = label;
                Finishing = finishing;
            }

            public float Progress { get; }
            public string Label { get; }

            /// <summary>
            /// 이 뒤로는 멈추지 않고 끝(Built)까지 이어서 만든다. 섬 씬의 다른 기능을 꺼 두었다면 지금 켠다.
            /// 마무리(랜드마크·탈출 자리·Built)는 생존자 등이 켜져 있어야 찾을 수 있고, 그 기능들의 Start는 Built 뒤여야 한다.
            /// </summary>
            public bool Finishing { get; }
        }

        /// <summary>이전 섬을 지우고 시드로 새 섬을 만듭니다(한 번에, 멈추지 않고).</summary>
        public void Build(ulong seed)
        {
            var steps = BuildSteps(seed, false);
            while (steps.MoveNext()) { }
        }

        /// <summary>
        /// 같은 섬을 여러 프레임에 나눠 만듭니다. MoveNext 한 번이 한 단계이고, 부르는 쪽이 단계 사이에 한 프레임씩 쉬면 그 사이 화면이 그려집니다.
        /// 섬 데이터·지형 배열은 다른 스레드에서 계산하고(대기실에서 미리 계산했으면 그걸 기다림), 끝날 때까지 같은 단계를 계속 돌려줍니다.
        /// <see cref="BuildStep.Finishing"/>을 받은 뒤로는 끝까지 멈추지 않으므로 쉬지 말고 바로 MoveNext를 이어 부릅니다.
        /// </summary>
        public IEnumerator<BuildStep> BuildSteps(ulong seed) => BuildSteps(seed, true);

        private IEnumerator<BuildStep> BuildSteps(ulong seed, bool spread)
        {
            if (_settings == null || _profile == null)
            {
                Debug.LogError("[IslandWorld] Settings와 Profile을 연결하세요. 메뉴 ProjectCE > WorldGen > Pure Nature 섬 프로필 만들기를 먼저 실행합니다.", this);
                yield break;
            }
            bool mayAdopt = Application.isPlaying && _placed != null && (ulong)_seed == seed;
            if (!mayAdopt) Clear();
            _seed = (long)seed;
            var total = Stopwatch.StartNew();

            var sw = Stopwatch.StartNew();
            // 프로필의 유효 항목 목록(ValidObjects 등)을 채우므로 미리 계산한 데이터를 써도 부른다.
            var rules = _profile.CreateRules();
            // 대기실에서 같은 seed로 미리 계산해 두었으면 그걸 쓴다(덜 끝났으면 기다림). 없으면 지금 계산한다.
            // 미리 계산한 것에는 섬 데이터와 함께 검증 결과·지형 배열(높이·지면 색·풀)이 들어 있다.
            _prebuilt = null;
            _pendingDetails = null;
            bool prebuilt = false;
            long arraysMs = 0;
            if (spread)
            {
                var task = Application.isPlaying ? IslandMapCache.Take(seed, _settings, _profile) : null;
                prebuilt = task != null;
                if (task == null) task = ComputeAsync(seed, rules, mayAdopt);
                // 다른 스레드가 계산하는 동안 화면을 그린다. 얼마나 남았는지 모르므로 진행률은 조금씩 느려지며 차오른다.
                float waitStart = Time.realtimeSinceStartup;
                while (!task.IsCompleted)
                    yield return new BuildStep(Creep(Time.realtimeSinceStartup - waitStart, 0.02f, DataDone), "섬 모양을 계산하는 중");
                _prebuilt = prebuilt ? IslandMapCache.Result(seed, task) : OwnResult(seed, task);
                if (_prebuilt == null)
                {
                    // 다른 스레드 계산이 실패했다. 여기서 다시 계산한다(멈추지만 섬은 만든다).
                    prebuilt = false;
                    Map = IslandMapGenerator.Generate(seed, _settings.CreateParams(), rules);
                    _prebuilt = mayAdopt ? IslandPrebuilt.ValidateOnly(Map) : ComputePrebuilt();
                }
                else Map = _prebuilt.Map;
            }
            else
            {
                prebuilt = Application.isPlaying && IslandMapCache.TryTake(seed, _settings, _profile, out _prebuilt);
                Map = prebuilt ? _prebuilt.Map : IslandMapGenerator.Generate(seed, _settings.CreateParams(), rules);
            }
            long genMs = sw.ElapsedMilliseconds;
            if (prebuilt) Debug.Log($"[IslandWorld] 시드 {seed} 대기실에서 미리 계산한 섬 데이터·지형 배열을 씁니다(기다린 시간 {genMs}ms).", this);
            // 새로 세울 섬이면 검증·지형 배열을 여기서 한꺼번에(동시에) 계산한다. 섬을 세우며 데이터를 고치기 전이어야 한다.
            // 배치된 섬을 쓸 수 있으면 지형 배열이 필요 없으므로 검증만 한다(ReportValidation).
            sw.Restart();
            if (!prebuilt && !mayAdopt && _prebuilt == null) _prebuilt = ComputePrebuilt();
            arraysMs = sw.ElapsedMilliseconds;
            ReportValidation(_prebuilt?.Problems);

            if (mayAdopt)
            {
                // 배치된 섬은 고칠 것이 적어 나누지 않고 한 번에 마무리한다.
                yield return new BuildStep(DataDone, "섬을 마무리하는 중", finishing: true);
                // 맵은 툴(Build WorldGen Test Scene)로만 만듭니다. 생성 규칙이 바뀌어 체크섬이 달라도 Play에서 섬을 새로 만들지 않고 배치된 섬을 씁니다.
                if (TryAdoptPlaced())
                {
                    if (Map.Checksum != _placedChecksum)
                        Debug.LogWarning($"[IslandWorld] 씬에 배치된 섬이 현재 생성 규칙(v{IslandMapGenerator.GenVersion})과 다릅니다. 배치된 섬을 그대로 씁니다. 새 규칙을 반영하려면 Build WorldGen Test Scene을 다시 실행하세요.", this);
                    ThinRocks();
                    RaiseRocks();
                    ReplaceFieldRocks();
                    ClearPlantsUnderRocks();
                    PrepareFormationPlants();
                    PrepareRocks();
                    ShareTreesWithLadders();
                    BuildBirdPerches();
                    DropSmallShadows();
                    Debug.Log($"[IslandWorld] 시드 {seed} {IslandShapeBuilder.ShapeName(seed)} (v{IslandMapGenerator.GenVersion}, 체크섬 {Map.Checksum:X8}) 씬에 배치된 섬 사용 {total.ElapsedMilliseconds}ms · 오브젝트 {_objects.Count}, 돌산 {Map.Formations.Count}", this);
                    ConfigureMapReveal();
                    _prebuilt = null;
                    Built?.Invoke(this);
                    yield break;
                }
                // 배치된 섬이 깨진 경우(지형이나 Objects가 없음)에만 새로 만듭니다.
                Debug.LogWarning("[IslandWorld] 씬에 배치된 섬에 지형이나 Objects가 없어 새로 만듭니다. Build WorldGen Test Scene을 다시 실행하세요.", this);
                var map = Map;
                Clear();
                Map = map;
            }

            _generated = new GameObject("Generated").transform;
            _generated.SetParent(transform, false);

            // 진행률은 빌드에서 잰 단계별 시간(12-18)에 맞춰 나눴다. 글은 다음 단계에서 하는 일이다.
            yield return new BuildStep(DataDone, "땅을 다지는 중");
            sw.Restart();
            EnsureEnvironment();
            BuildTerrain();
            long terrainMs = sw.ElapsedMilliseconds;

            yield return new BuildStep(.47f, "나무와 바위를 심는 중");
            sw.Restart();
            BuildObjects();
            long objectMs = sw.ElapsedMilliseconds;

            yield return new BuildStep(.55f, "돌산과 바위를 다듬는 중");
            sw.Restart();
            BuildFormationPlants();
            if (Application.isPlaying)
            {
                ThinRocks();
                RaiseRocks();
                ReplaceFieldRocks();
            }
            objectMs += sw.ElapsedMilliseconds;

            yield return new BuildStep(.60f, "바위 밑 풀을 정리하는 중");
            sw.Restart();
            ClearPlantsUnderRocks();
            if (Application.isPlaying)
            {
                PrepareFormationPlants();
                PrepareRocks();
            }
            objectMs += sw.ElapsedMilliseconds;

            // 여기부터는 끝까지 한 프레임에 이어서 만든다(BuildStep.Finishing).
            yield return new BuildStep(.72f, "표지판을 세우는 중", finishing: true);
            sw.Restart();
            // 12-10 사용자: 시작 구역에는 비행기·기장 말고 아무것도 두지 않는다 → 시작 캠프 소품(텐트·모닥불 등)을 놓지 않는다.
            BuildLandmarks();
            BuildSigns();
            ShareTreesWithLadders();
            BuildBirdPerches();
            DropSmallShadows();
            objectMs += sw.ElapsedMilliseconds;

            MoveSpawnTarget();
            ConfigureCamera();
            var atmosphere = FindFirstObjectByType<IslandAtmosphere>();
            if (atmosphere != null && Application.isPlaying) atmosphere.RefreshReflections();

            Debug.Log($"[IslandWorld] 시드 {seed} {IslandShapeBuilder.ShapeName(seed)} (v{IslandMapGenerator.GenVersion}, 체크섬 {Map.Checksum:X8}) 완료 {total.ElapsedMilliseconds}ms{(spread ? "(나눠 만들어 화면 그린 시간 포함)" : "")} " +
                      $"(데이터 {genMs}ms, 검증·지형 배열 {(prebuilt ? "미리 계산" : spread ? "데이터와 함께 다른 스레드" : arraysMs + "ms")},지형 {terrainMs}ms, 오브젝트 {objectMs}ms) · 오브젝트 {Map.Objects.Count}, 지형 나무 {Map.TerrainTrees.Count}, 돌산 {Map.Formations.Count}", this);
            ConfigureMapReveal();
            // 지형 배열은 80MB쯤이라 다 넣은 뒤 바로 놓아 준다.
            _prebuilt = null;
            _pendingDetails = null;
            Built?.Invoke(this);
        }

        // 섬 데이터 계산이 끝났을 때의 진행률. 섬 데이터는 미리 계산이 없으면 가장 오래 걸려서 앞쪽 40%를 준다.
        private const float DataDone = .40f;

        // 섬 데이터(Map)로 검증·지형 배열을 계산한다. 에셋 값은 여기(메인 스레드)에서 읽어 넘긴다.
        private IslandPrebuilt ComputePrebuilt() =>
            IslandPrebuilt.Compute(Map, _settings.AlphamapResolution, _profile.Layers != null && _profile.Layers.Length > 0, _settings.DetailResolution);

        // 섬 데이터부터 검증·지형 배열까지 다른 스레드에서 계산한다. 에셋 값은 여기(메인 스레드)에서 읽어 넘긴다.
        private Task<IslandPrebuilt> ComputeAsync(ulong seed, IslandRules rules, bool validateOnly)
        {
            var shape = _settings.CreateParams();
            int alphaResolution = _settings.AlphamapResolution;
            int detailResolution = _settings.DetailResolution;
            bool paintAlphas = _profile.Layers != null && _profile.Layers.Length > 0;
            return Task.Run(() =>
            {
                var map = IslandMapGenerator.Generate(seed, shape, rules);
                return validateOnly ? IslandPrebuilt.ValidateOnly(map) : IslandPrebuilt.Compute(map, alphaResolution, paintAlphas, detailResolution);
            });
        }

        private IslandPrebuilt OwnResult(ulong seed, Task<IslandPrebuilt> task)
        {
            try
            {
                return task.Result;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[IslandWorld] 시드 {seed} 섬 데이터를 다른 스레드에서 계산하지 못해 다시 계산합니다: {(e as AggregateException)?.InnerException?.Message ?? e.Message}", this);
                return null;
            }
        }

        // 얼마나 남았는지 모르는 기다림의 진행률: from에서 시작해 to에 가까워질수록 느려진다(닿지는 않음).
        private static float Creep(float seconds, float from, float to) =>
            from + (to - from) * (1f - Mathf.Exp(-seconds / 4f));

        /// <summary>씬에 배치된 섬을 생성 결과로 받아들입니다. 손으로 옮기거나 지운 것도 그대로 유지됩니다.</summary>
        private bool TryAdoptPlaced()
        {
            var terrain = _placed.GetComponentInChildren<Terrain>();
            var root = _placed.Find("Objects");
            if (terrain == null || terrain.terrainData == null || root == null) return false;
            _generated = _placed;
            Terrain = terrain;
            _objects.Clear();
            foreach (Transform child in root)
            {
                int mark = child.name.LastIndexOf('#');
                if (mark >= 0 && int.TryParse(child.name.Substring(mark + 1), out int id)) _objects[id] = child.gameObject;
            }
            EnsureEnvironment();
            MoveSpawnTarget();
            ConfigureCamera();
            var atmosphere = FindFirstObjectByType<IslandAtmosphere>();
            if (atmosphere != null) atmosphere.RefreshReflections();
            return true;
        }

#if UNITY_EDITOR
        /// <summary>에디터에서 섬을 만들어 씬에 배치합니다. persistTerrain은 TerrainData를 에셋으로 저장합니다(지면 텍스처를 칠하기 전에 불림).</summary>
        public void PlaceInScene(ulong seed, Action<TerrainData> persistTerrain)
        {
            _persistTerrain = persistTerrain;
            try
            {
                Build(seed);
            }
            finally
            {
                _persistTerrain = null;
            }
            // 저장된 에셋이므로 이 컴포넌트가 없어질 때 지우지 않습니다.
            _terrainData = null;
            _placed = _generated;
            _placedChecksum = Map != null ? Map.Checksum : 0u;
        }
#endif

        /// <summary>씬에 배치할 때는 프리팹 연결을 유지하고, 게임 중에는 복제합니다.</summary>
        private static GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent)
        {
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                var placed = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(prefab, parent);
                placed.transform.SetPositionAndRotation(position, rotation);
                return placed;
            }
#endif
            return Instantiate(prefab, position, rotation, parent);
        }

        private static void Remove(Object target)
        {
            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }

        private void Clear()
        {
            _objects.Clear();
            // 지우는 것은 프레임 끝에 되므로, 새 섬의 레이캐스트에 걸리지 않게 먼저 끕니다.
            if (_placed != null && _placed != _generated)
            {
                _placed.gameObject.SetActive(false);
                Remove(_placed.gameObject);
            }
            _placed = null;
            if (_generated != null)
            {
                _generated.gameObject.SetActive(false);
                Remove(_generated.gameObject);
            }
            _generated = null;
            if (_terrainData != null) Remove(_terrainData);
            _terrainData = null;
            Terrain = null;
            Map = null;
        }

        private void EnsureEnvironment()
        {
            if (_profile.EnvironmentPrefab == null || FindFirstObjectByType<IslandAtmosphere>() != null) return;
            Instantiate(_profile.EnvironmentPrefab).name = _profile.EnvironmentPrefab.name;
        }

        // ---------------- Terrain ----------------

        private void BuildTerrain()
        {
            var f = Map.Field;
            int n = f.Resolution;
            float range = f.MaxY - f.MinY;
            // 높이·지면 색·풀 배열은 계산만 하는 일이라 대기실에서 미리 해 둔다. 여기서는 넣기만 한다.
            if (_prebuilt == null || !_prebuilt.HasTerrain) _prebuilt = ComputePrebuilt();
            var arrays = _prebuilt;
            var td = new TerrainData { name = "IslandTerrain_" + Map.Seed };
            _persistTerrain?.Invoke(td);
            td.heightmapResolution = n;
            td.size = new Vector3(f.Size, range, f.Size);
            td.SetHeights(0, 0, arrays.Heights);

            // 지면 텍스처
            td.terrainLayers = _profile.Layers;
            int alphaRes = arrays.AlphaResolution;
            td.alphamapResolution = alphaRes;
            td.baseMapResolution = Mathf.Min(1024, alphaRes * 2);
            if (_profile.Layers.Length > 0 && arrays.Alphas != null) td.SetAlphamaps(0, 0, arrays.Alphas);

            // 풀·해초. 배열은 바위 밑 식물을 지운 뒤 한 번에 넣는다(ClearPlantsUnderRocks). 넣었다 꺼내 다시 넣으면 그만큼 느리다.
            int detailRes = arrays.DetailResolution;
            td.SetDetailResolution(detailRes, 32);
            td.SetDetailScatterMode(DetailScatterMode.CoverageMode);
            var details = _profile.ValidDetails;
            var prototypes = new DetailPrototype[details.Count];
            for (int i = 0; i < details.Count; i++) prototypes[i] = ToPrototype(details[i]);
            td.detailPrototypes = prototypes;
            _pendingDetails = arrays.Details;
            td.wavingGrassTint = _profile.WavingGrassTint;
            td.wavingGrassStrength = 0.5f;
            td.wavingGrassAmount = 0.5f;
            td.wavingGrassSpeed = 0.5f;

            // 덤불 같은 비채집 식생은 Terrain 나무로 둡니다(빌보드·LOD를 Terrain이 처리).
            BuildTerrainTrees(td);

            _terrainData = td;
            var go = Terrain.CreateTerrainGameObject(td);
            go.name = "Terrain";
            go.layer = WorldLayers.Ground;
            go.transform.SetParent(_generated, false);
            go.transform.position = new Vector3(f.Origin, f.MinY, f.Origin);
            var terrain = go.GetComponent<Terrain>();
            if (_profile.TerrainMaterial != null) terrain.materialTemplate = _profile.TerrainMaterial;
            terrain.detailObjectDistance = _profile.DetailDistance;
            terrain.detailObjectDensity = _profile.DetailDensity;
            terrain.treeDistance = _profile.TreeDistance;
            terrain.treeBillboardDistance = _profile.TreeBillboardDistance;
            terrain.treeCrossFadeLength = 5f;
            terrain.treeMaximumFullLODCount = 50;
            terrain.heightmapPixelError = _profile.HeightmapPixelError;
            // 지형 조각을 GPU 인스턴싱으로 묶어 그립니다. 화면은 같고 드로우콜·CPU 부담이 줄어듭니다.
            terrain.drawInstanced = true;
            terrain.basemapDistance = _profile.BasemapDistance;
            terrain.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided;
            Terrain = terrain;
        }

        private static DetailPrototype ToPrototype(IslandBiomeProfile.DetailEntry e)
        {
            var p = new DetailPrototype
            {
                prototype = e.Prefab,
                usePrototypeMesh = true,
                renderMode = DetailRenderMode.VertexLit,
                useInstancing = true,
                minWidth = e.MinWidth,
                maxWidth = e.MaxWidth,
                minHeight = e.MinHeight,
                maxHeight = e.MaxHeight,
                noiseSeed = e.NoiseSeed,
                noiseSpread = e.NoiseSpread,
                density = e.Density,
                healthyColor = e.HealthyColor,
                dryColor = e.DryColor,
                useDensityScaling = true,
                alignToGround = 1f,
                positionJitter = 0f,
            };
            if (!p.Validate(out string message)) Debug.LogWarning($"[IslandWorld] 디테일 '{e.Name}' 설정 확인: {message}");
            return p;
        }

        private void BuildTerrainTrees(TerrainData td)
        {
            var f = Map.Field;
            var objects = _profile.ValidObjects;
            var prototypes = new List<TreePrototype>();
            var prototypeIndex = new Dictionary<GameObject, int>();
            var instances = new List<TreeInstance>(Map.TerrainTrees.Count);
            float range = f.MaxY - f.MinY;
            foreach (var t in Map.TerrainTrees)
            {
                var prefab = IslandBiomeProfile.Pick(objects[t.Rule], Map.Seed, t.Id);
                if (prefab == null) continue;
                if (!prototypeIndex.TryGetValue(prefab, out int index))
                {
                    index = prototypes.Count;
                    prototypeIndex.Add(prefab, index);
                    prototypes.Add(new TreePrototype { prefab = prefab });
                }
                instances.Add(new TreeInstance
                {
                    prototypeIndex = index,
                    position = new Vector3((t.Position.x - f.Origin) / f.Size, (t.Position.y - f.MinY) / range, (t.Position.z - f.Origin) / f.Size),
                    widthScale = t.Scale,
                    heightScale = t.Scale,
                    rotation = t.Rotation.eulerAngles.y * Mathf.Deg2Rad,
                    color = Color.white,
                    lightmapColor = Color.white,
                });
            }
            td.treePrototypes = prototypes.ToArray();
            td.SetTreeInstances(instances.ToArray(), true);
        }

        // ---------------- 나무·바위·소품 ----------------

        private void BuildObjects()
        {
            var root = new GameObject("Objects").transform;
            root.SetParent(_generated, false);
            var objects = _profile.ValidObjects;
            // 콜라이더를 모양에 맞춘 뒤에 켜야 채집물(ResourceNode)이 고친 콜라이더를 모은다(Awake). 그래서 꺼진 부모 아래에서 만든다.
            var staging = NewStaging();
            foreach (var o in Map.Objects)
            {
                var entry = objects[o.Rule];
                var prefab = IslandBiomeProfile.Pick(entry, Map.Seed, o.Id);
                if (prefab == null) continue;
                var pt = prefab.transform;
                var go = Spawn(prefab, o.Position, o.Rotation * pt.localRotation, staging);
                go.transform.localScale = pt.localScale * o.Scale;
                go.name = prefab.name + "#" + o.Id;
                ColliderFit.Fit(go, prefab.name);
                go.transform.SetParent(root, true);
                if (entry.Obstacle) SetLayer(go.transform, WorldLayers.Obstacle);
                _objects[o.Id] = go;
            }
            Remove(staging.gameObject);
        }

        private Transform NewStaging()
        {
            var staging = new GameObject("ColliderFitStaging");
            staging.SetActive(false);
            staging.transform.SetParent(_generated, false);
            return staging.transform;
        }

        /// <summary>
        /// 돌산 윗면의 평평한 곳에 야자·덤불을 얹습니다. 모델 표면에 맞춰야 해서 레이캐스트를 씁니다.
        /// 게임 규칙에 영향이 없는 장식이라 생성 데이터(IslandMap)에는 넣지 않습니다.
        /// </summary>
        private void BuildFormationPlants()
        {
            var plants = _profile.FormationPlants;
            if (plants == null || plants.Length == 0 || Map.Formations.Count == 0) return;
            Physics.SyncTransforms();
            var root = new GameObject("FormationPlants").transform;
            root.SetParent(_generated, false);
            var scatter = Map.Rules.Scatter;
            var rocks = new HashSet<Transform>();
            foreach (var o in Map.Objects)
            {
                var part = scatter[o.Rule].Formation;
                if (part != IslandFormationPart.Pillar && part != IslandFormationPart.Base) continue;
                if (_objects.TryGetValue(o.Id, out var go)) rocks.Add(go.transform);
            }
            var rng = new DeterministicRandom(SeedHash.Combine(Map.Seed, SeedHash.Id("formation-plants")));
            var spots = new List<RaycastHit>();
            foreach (var formation in Map.Formations)
            {
                int tries = (int)(formation.Radius * 5f);
                for (int i = 0; i < tries; i++)
                {
                    float a = rng.Range(0f, 360f) * Mathf.Deg2Rad;
                    float r = formation.Radius * Mathf.Sqrt(rng.NextFloat());
                    var from = new Vector3(formation.Center.x + Mathf.Cos(a) * r, 300f, formation.Center.z + Mathf.Sin(a) * r);
                    if (!Physics.Raycast(from, Vector3.down, out var hit, 400f, 1 << WorldLayers.Obstacle, QueryTriggerInteraction.Ignore)) continue;
                    if (hit.normal.y < 0.8f || hit.point.y < 1.5f || !IsRock(hit.transform)) continue;
                    spots.Add(hit);
                }
            }
            // 심는 동안 새 나무가 레이를 막지 않도록 자리를 모두 찾은 뒤에 만듭니다.
            var staging = NewStaging();
            // 나무는 그 자리 구역에 맞는 종류만 얹습니다(안쪽 돌산에 야자가 서지 않게).
            var zones = new IslandTreeZones(Map);
            var bySpecies = new Dictionary<IslandTreeSpecies, List<GameObject>>();
            foreach (var plant in plants)
            {
                if (plant == null) continue;
                var species = IslandTreeZones.SpeciesOf(plant.name);
                if (!bySpecies.TryGetValue(species, out var same)) bySpecies[species] = same = new List<GameObject>();
                same.Add(plant);
            }
            foreach (var hit in spots)
            {
                bool bush = rng.NextFloat() < FormationBushShare;
                var wanted = bush ? IslandTreeSpecies.None : zones.Choose(hit.point.x, hit.point.z, rng.NextFloat());
                var prefab = bySpecies.TryGetValue(wanted, out var choices) ? choices[rng.Range(0, choices.Count)] : null;
                // 생존자(1.75m)와 크기를 맞춰 덤불·판다누스·야자를 실제 크기 안쪽으로 둔다(예전 0.8~1.4).
                float yaw = rng.Range(0f, 360f), scale = rng.Range(0.45f, 0.8f);
                if (prefab == null) continue;
                var go = Spawn(prefab, hit.point - Vector3.up * 0.2f, Quaternion.Euler(0f, yaw, 0f) * prefab.transform.localRotation, staging);
                go.transform.localScale = prefab.transform.localScale * scale;
                ColliderFit.Fit(go, prefab.name);
                go.transform.SetParent(root, true);
                SetLayer(go.transform, WorldLayers.Obstacle);
            }
            Remove(staging.gameObject);

            bool IsRock(Transform t)
            {
                for (; t != null; t = t.parent)
                    if (rocks.Contains(t)) return true;
                return false;
            }
        }

        /// <summary>
        /// 돌산 위 식생을 쓸 수 있게 고칩니다(12-11, Play 중에만). 장식으로만 놓아서 나무는 벨 수 없고, 덤불은 열매·가지를 딸 수 없고
        /// 덤불 전체를 감싸는 막는 콜라이더(ColliderFit.EnsureSolid)가 생겨 이상하게 막혔다.
        /// - 나무: 같은 모델의 채집 프리팹(PN_이름_Harvest, 프로필 Objects에 있는 것)으로 같은 자리·방향·크기로 바꿉니다.
        /// - 덤불: 막는 콜라이더를 지우고(땅 위 덤불처럼 지나감) Core PropBushes에 적어 사냥(덤불 열매·가지)이 읽게 합니다.
        /// 씬에 배치된 섬도 Play에서 이것을 거치므로 섬을 다시 굽지 않아도 됩니다. 자리는 시드(또는 배치된 씬)로 정해져 모든 PC가 같습니다.
        /// </summary>
        private void PrepareFormationPlants()
        {
            PropBushes.Clear();
            var root = _generated != null ? _generated.Find("FormationPlants") : null;
            if (root == null) return;
            var plants = new Dictionary<string, GameObject>();
            foreach (var p in _profile.FormationPlants)
                if (p != null) plants[p.name] = p;
            var harvest = new Dictionary<string, GameObject>();
            foreach (var entry in _profile.Objects)
            {
                if (entry?.Prefabs == null) continue;
                foreach (var p in entry.Prefabs)
                {
                    if (p == null || !p.name.StartsWith(HarvestPrefix) || !p.name.EndsWith(HarvestSuffix)) continue;
                    harvest[p.name.Substring(HarvestPrefix.Length, p.name.Length - HarvestPrefix.Length - HarvestSuffix.Length)] = p;
                }
            }
            var children = new List<Transform>();
            foreach (Transform child in root) children.Add(child);
            Transform staging = null;
            foreach (var t in children)
            {
                string name = BaseName(t.name);
                if (name.ToLowerInvariant().Contains("bush"))
                {
                    foreach (var c in t.GetComponentsInChildren<Collider>(true))
                        if (!c.isTrigger) Remove(c);
                    PropBushes.Add(t.gameObject);
                    continue;
                }
                if (!harvest.TryGetValue(name, out var tree) || !plants.TryGetValue(name, out var plant)) continue;
                // 채집물은 Awake에서 콜라이더를 모으므로 꺼진 부모 아래에서 콜라이더를 고친 뒤 옮긴다(BuildObjects와 같음).
                if (staging == null) staging = NewStaging();
                var pt = plant.transform;
                var yaw = t.rotation * Quaternion.Inverse(pt.localRotation);
                float scale = Mathf.Abs(pt.localScale.x) > 1e-4f ? t.localScale.x / pt.localScale.x : 1f;
                var go = Spawn(tree, t.position, yaw * tree.transform.localRotation, staging);
                go.transform.localScale = tree.transform.localScale * scale;
                go.name = tree.name;
                ColliderFit.Fit(go, tree.name);
                go.transform.SetParent(root, true);
                SetLayer(go.transform, WorldLayers.Obstacle);
                t.gameObject.SetActive(false);
                Remove(t.gameObject);
            }
            if (staging != null) Remove(staging.gameObject);
        }

        /// <summary>돌산 위 식생 중 덤불의 비율. 나머지는 나무입니다.</summary>
        private const float FormationBushShare = 0.43f;

        private const string HarvestPrefix = "PN_", HarvestSuffix = "_Harvest";

        // "Coconut1(Clone)"·"Coconut1#12" → "Coconut1".
        private static string BaseName(string name)
        {
            int cut = name.IndexOf('(');
            if (cut >= 0) name = name.Substring(0, cut);
            cut = name.IndexOf('#');
            if (cut >= 0) name = name.Substring(0, cut);
            return name.Trim();
        }

        private void MoveSpawnTarget()
        {
            if (_spawnTarget == null) return;
            var controller = _spawnTarget.GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;
            // 바다를 등지고 섬 안쪽을 보게 둡니다.
            _spawnTarget.SetPositionAndRotation(Map.SpawnPosition + Vector3.up * 0.1f, Quaternion.Euler(0f, Map.CampYaw + 180f, 0f));
            if (controller != null) controller.enabled = true;
            Physics.SyncTransforms();
            var cam = Camera.main;
            if (cam != null && Application.isPlaying) cam.SendMessage("SnapToTarget", SendMessageOptions.DontRequireReceiver);
        }

        private void ConfigureCamera()
        {
            var cam = Camera.main;
            if (cam == null || _objectCullDistance <= 0f) return;
            var distances = cam.layerCullDistances;
            distances[WorldLayers.Obstacle] = _objectCullDistance;
            cam.layerCullDistances = distances;
        }

        private static void SetLayer(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            for (int i = 0; i < t.childCount; i++) SetLayer(t.GetChild(i), layer);
        }
    }

    /// <summary>새 섬 시드. 0은 "아직 없음"으로 쓰므로 나오지 않게 합니다.</summary>
    public static class IslandSeeds
    {
        public static ulong NewRandom()
        {
            ulong a = (ulong)DateTime.UtcNow.Ticks;
            ulong b = (ulong)Guid.NewGuid().GetHashCode();
            ulong seed = SeedHash.Combine(a, b);
            // 사람이 읽고 입력하기 쉽게 9자리 이하로 줄입니다.
            seed %= 1_000_000_000UL;
            return seed == 0 ? 1UL : seed;
        }
    }
}

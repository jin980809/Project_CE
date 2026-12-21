using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 섬에 무엇을 어디에 둘지(Pure Nature 에셋 연결). 메뉴 ProjectCE > WorldGen > Pure Nature 섬 프로필 만들기가 채웁니다.
    /// 규칙 수치는 Inspector에서 바로 고칠 수 있습니다. 순서를 바꾸면 같은 시드에서 다른 배치가 나옵니다.
    /// </summary>
    [CreateAssetMenu(menuName = "ProjectCE/WorldGen/Island Biome Profile", fileName = "IslandBiomeProfile")]
    public sealed class IslandBiomeProfile : ScriptableObject
    {
        [Serializable]
        public sealed class ObjectEntry
        {
            public string Name;
            [Tooltip("여러 개면 시드로 하나씩 골라 씁니다")]
            public GameObject[] Prefabs = Array.Empty<GameObject>();
            [Tooltip("켜면 길·건축을 막는 장애물 레이어(WorldLayers.Obstacle)에 둡니다")]
            public bool Obstacle = true;
            public IslandScatterRule Rule;
        }

        [Serializable]
        public sealed class DetailEntry
        {
            public string Name;
            public GameObject Prefab;
            public float MinWidth = 1f, MaxWidth = 2f, MinHeight = 1f, MaxHeight = 2f;
            public float NoiseSpread = 0.1f;
            public float Density = 1f;
            public int NoiseSeed;
            public Color HealthyColor = Color.white;
            public Color DryColor = Color.white;
            public IslandDetailRule Rule;
        }

        [Header("지면")]
        [Tooltip("역할 순서: 해저 모래, 해변, 조개 모래, 얕은 물, 진흙, 바위 진흙, 풀, 풀2")]
        public TerrainLayer[] Layers = Array.Empty<TerrainLayer>();
        public IslandSurfaceRoles Roles = new IslandSurfaceRoles { SeaFloor = 0, Beach = 1, Shells = 2, Shallow = 3, Mud = 4, Rock = 5, Grass = 6, GrassAlt = 7 };
        public Material TerrainMaterial;

        [Header("배치")]
        public ObjectEntry[] Objects = Array.Empty<ObjectEntry>();
        public DetailEntry[] Details = Array.Empty<DetailEntry>();
        [Tooltip("돌산 윗면에 얹는 장식 식생(채집 안 됨)")]
        public GameObject[] FormationPlants = Array.Empty<GameObject>();

        [Header("씬 구성")]
        [Tooltip("바다·수중 안개·포스트프로세스·해·밤낮이 들어 있는 환경 프리팹. 씬에 이미 IslandAtmosphere가 있으면 만들지 않습니다.")]
        public GameObject EnvironmentPrefab;
        public GameObject StartCampPrefab;

        [Header("Terrain 표시 (쿼터뷰 기준)")]
        public float DetailDistance = 80f;
        [Tooltip("풀·해초를 그리는 비율. 1이면 배치한 만큼 다 그리고, 줄이면 고르게 솎아 그립니다(배치 데이터는 그대로)")]
        [Range(0f, 1f)] public float DetailDensity = 1f;
        public float TreeDistance = 400f;
        public float TreeBillboardDistance = 120f;
        [Tooltip("낮을수록 지형이 정확합니다. 크게 하면 물가 경사가 뭉개져 파도선이 계단처럼 보입니다.")]
        public float HeightmapPixelError = 1f;
        public float BasemapDistance = 300f;
        public Color WavingGrassTint = new Color(0.7f, 0.6f, 0.5f);

        [Header("필수 구조물 (레벨 요청서 L01)")]
        [Tooltip("일반 연료통")]
        public GameObject FuelCanPrefab;
        [Tooltip("금 간 연료통(연료 미량: 시작 위치·작은 섬)")]
        public GameObject CrackedFuelCanPrefab;
        [Tooltip("화물 잔해(시작 위치에는 여러 개를 흩뿌리고, 단서 잔해는 하나씩)")]
        public GameObject[] CargoPrefabs = Array.Empty<GameObject>();
        [Tooltip("비행기 모델이 나오기 전까지 불시착 자리에 둘 큰 잔해(동체 조각을 키워서 씀)")]
        public GameObject PlaneStandInPrefab;
        public float PlaneStandInScale = 5f;
        [Tooltip("동굴 입구")]
        public GameObject[] CaveEntrancePrefabs = Array.Empty<GameObject>();
        [Tooltip("동굴 입구 모델의 입구가 +Z(앞)를 보면 0. 모델 방향이 다르면 여기서 돌립니다(도).")]
        public float CaveEntranceYawOffset = 0f;
        [Tooltip("동굴 입구 모델 배율(원본 폭 약 5m)")]
        public float CaveEntranceScale = 1.8f;
        [Tooltip("입구 안쪽 검은 막 머티리얼. 비우면 검정 Unlit을 만들어 씀")]
        public Material CaveDarkMaterial;
        [Tooltip("검은 막 폭·높이(모델 기준 m)")]
        public Vector2 CaveDarkSize = new Vector2(3.4f, 3.2f);
        [Tooltip("검은 막 깊이(모델 기준 m, 입구 앞이 +Z). 테두리가 보이면 더 작은 값으로")]
        public float CaveDarkDepth = -1.2f;
        [Tooltip("큰 나무로 키워 쓸 나무 모델(채집용 아님)")]
        public GameObject[] BigTreePrefabs = Array.Empty<GameObject>();
        public float BigTreeScale = 2.8f;
        [Tooltip("연못 수면. 비우면 단색 물 머티리얼을 만들어 씁니다.")]
        public Material PondWaterMaterial;
        public GameObject PondShorePrefab;
        public GameObject DamagedPlanePrefab;
        [Tooltip("파손된 비행기에서 부서진 쪽(모델 -X)이 캠프를 보도록 돌린 뒤 더할 각도(도). 부서진 쪽이 +X인 모델이면 180.")]
        public float PlaneDamageYawOffset = 0f;
        public GameObject RepairingPlanePrefab;
        public GameObject RepairedPlanePrefab;

        [NonSerialized] private readonly List<ObjectEntry> _validObjects = new List<ObjectEntry>();
        [NonSerialized] private readonly List<DetailEntry> _validDetails = new List<DetailEntry>();

        /// <summary>CreateRules()가 만든 Scatter 규칙 번호 → 항목.</summary>
        public IReadOnlyList<ObjectEntry> ValidObjects => _validObjects;
        /// <summary>CreateRules()가 만든 Detail 규칙 번호 → 항목.</summary>
        public IReadOnlyList<DetailEntry> ValidDetails => _validDetails;

        /// <summary>프리팹이 빠진 항목은 건너뛰고 생성기용 규칙을 만듭니다.</summary>
        public IslandRules CreateRules()
        {
            _validObjects.Clear();
            _validDetails.Clear();
            var scatter = new List<IslandScatterRule>();
            var kinds = new List<IslandScatterKind>();
            var species = new List<IslandTreeSpecies>();
            foreach (var o in Objects)
            {
                if (o == null || o.Prefabs == null || o.Prefabs.Length == 0 || Array.TrueForAll(o.Prefabs, p => p == null)) continue;
                _validObjects.Add(o);
                scatter.Add(o.Rule);
                var kind = KindOf(o);
                kinds.Add(kind);
                species.Add(kind == IslandScatterKind.Tree ? SpeciesOf(o) : IslandTreeSpecies.None);
            }
            var details = new List<IslandDetailRule>();
            foreach (var d in Details)
            {
                if (d == null || d.Prefab == null) continue;
                _validDetails.Add(d);
                details.Add(d.Rule);
            }
            return new IslandRules
            {
                Scatter = scatter.ToArray(),
                Kinds = kinds.ToArray(),
                Species = species.ToArray(),
                Details = details.ToArray(),
                Surface = Roles,
                LayerCount = Layers.Length,
            };
        }

        // 프로필에 갈래 칸을 따로 두면 에셋마다 다시 채워야 해서, 이미 있는 값에서 알아냅니다.
        private static IslandScatterKind KindOf(ObjectEntry o)
        {
            if (o.Rule.AsTerrainTree) return IslandScatterKind.Bush;
            if (!o.Obstacle || o.Rule.MaxHeight < 10f) return IslandScatterKind.Other;
            foreach (var p in o.Prefabs)
                if (p != null) return ColliderFit.LooksLikeTree(p.name) ? IslandScatterKind.Tree : IslandScatterKind.Rock;
            return IslandScatterKind.Other;
        }

        private static IslandTreeSpecies SpeciesOf(ObjectEntry o)
        {
            foreach (var p in o.Prefabs)
                if (p != null) return IslandTreeZones.SpeciesOf(p.name);
            return IslandTreeSpecies.None;
        }

        /// <summary>배치 Id로 프리팹 하나를 고릅니다(시드와 Id가 같으면 항상 같은 것).</summary>
        public static GameObject Pick(ObjectEntry entry, ulong seed, int id)
        {
            ulong h = Shared.Procedural.SeedHash.Combine(seed, (ulong)id, 0x5EEDUL);
            int count = entry.Prefabs.Length;
            for (int k = 0; k < count; k++)
            {
                var prefab = entry.Prefabs[(int)((h + (ulong)k) % (ulong)count)];
                if (prefab != null) return prefab;
            }
            return null;
        }
    }
}

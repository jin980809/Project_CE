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
        public float TreeDistance = 400f;
        public float TreeBillboardDistance = 120f;
        [Tooltip("낮을수록 지형이 정확합니다. 크게 하면 물가 경사가 뭉개져 파도선이 계단처럼 보입니다.")]
        public float HeightmapPixelError = 1f;
        public float BasemapDistance = 300f;
        public Color WavingGrassTint = new Color(0.7f, 0.6f, 0.5f);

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
            foreach (var o in Objects)
            {
                if (o == null || o.Prefabs == null || o.Prefabs.Length == 0 || Array.TrueForAll(o.Prefabs, p => p == null)) continue;
                _validObjects.Add(o);
                scatter.Add(o.Rule);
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
                Details = details.ToArray(),
                Surface = Roles,
                LayerCount = Layers.Length,
            };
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

using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 시드 섬(Pure Nature 지형) 생성 수치. 기획이 Data/WorldGen/의 에셋에서 조정합니다.
    /// 값을 바꾸면 같은 시드라도 다른 섬이 나오므로, 저장된 섬이 생긴 뒤에는 IslandMapGenerator.GenVersion도 올립니다.
    /// 높이는 해수면 = 0m 기준입니다.
    /// </summary>
    [CreateAssetMenu(menuName = "ProjectCE/WorldGen/Island Seed Settings", fileName = "IslandSeedSettings")]
    public sealed class IslandSeedSettings : ScriptableObject
    {
        [Header("크기·해상도")]
        [Tooltip("섬 영역 한 변, m. 바다 여백 포함. L01 2장: 지형 전체 2km")]
        [SerializeField, Min(256)] private int _size = 2000;
        [Tooltip("높이맵 해상도. 2km 섬에서 2049 = 1m 간격, 1025 = 2m 간격(생성이 4배 빠름)")]
        [SerializeField] private HeightmapQuality _heightmap = HeightmapQuality.Large2049;
        [Tooltip("지면 텍스처(스플랫) 해상도")]
        [SerializeField] private int _alphamapResolution = 1024;
        [Tooltip("풀·해초 배치 해상도")]
        [SerializeField] private int _detailResolution = 1024;

        [Header("섬 모양 (가운데 만을 큰 섬과 작은 섬들이 둘러싼 형태)")]
        [Tooltip("큰 섬 반지름 (영역 반 변 대비). 2km에서 육지 1.56km(L01 2장)가 되려면 0.8 이상")]
        [SerializeField, Range(0.35f, 1f)] private float _mainRadius = 0.9f;
        [Tooltip("가운데 만 반지름 (영역 반 변 대비)")]
        [SerializeField, Range(0.15f, 0.5f)] private float _bayRadius = 0.31f;
        [SerializeField] private Vector2Int _satelliteCount = new Vector2Int(2, 4);
        [SerializeField] private Vector2Int _isletCount = new Vector2Int(6, 14);
        [Tooltip("해안선이 구불구불한 정도")]
        [SerializeField, Range(0f, 0.2f)] private float _coastNoise = 0.07f;
        [Tooltip("섬 전체를 휘게 하는 정도")]
        [SerializeField, Range(0f, 0.2f)] private float _warp = 0.08f;

        [Header("높이 (해수면 = 0m)")]
        [Tooltip("먼 바다 깊이, m")]
        [SerializeField, Min(5f)] private float _seaDepth = 36f;
        [Tooltip("해변 폭, m")]
        [SerializeField, Min(2f)] private float _beachWidth = 16f;
        [Tooltip("해변이 끝나는 높이, m")]
        [SerializeField, Min(0.3f)] private float _beachHeight = 1.8f;
        [Tooltip("완만한 언덕 높이, m")]
        [SerializeField, Min(0f)] private float _rollingHeight = 7f;
        [Tooltip("산 최고 높이, m (데모 섬은 약 94m)")]
        [SerializeField, Min(0f)] private float _mountainHeight = 80f;
        [Tooltip("산이 생기는 땅 비율")]
        [SerializeField, Range(0.05f, 0.9f)] private float _mountainCoverage = 0.35f;
        [Tooltip("해안 절벽이 생기는 비율")]
        [SerializeField, Range(0f, 0.8f)] private float _cliffCoverage = 0.25f;
        [SerializeField, Min(0f)] private float _cliffHeight = 10f;

        [Header("배치 밀도 (프로필 규칙에 곱함)")]
        [SerializeField, Range(0f, 3f)] private float _objectDensity = 1f;
        [SerializeField, Range(0f, 3f)] private float _detailDensity = 1f;
        [Tooltip("시작 캠프 주변에 물건을 두지 않는 반지름, m")]
        [SerializeField, Min(0f)] private float _campClearRadius = 14f;
        [Tooltip("플레이어가 들어갈 수 있는 최대 물 깊이, m")]
        [SerializeField, Min(0f)] private float _maxWadeDepth = 1.2f;

        public enum HeightmapQuality { Fast513 = 513, Fine1025 = 1025, Large2049 = 2049 }

        /// <summary>설정 값 요약. 검증된 시드 목록이 지금 설정으로 만든 것인지 확인할 때 씁니다.</summary>
        public string Fingerprint() => ProjectCE.Shared.Procedural.SeedHash.Id(JsonUtility.ToJson(this)).ToString("X16");

        public int Size => _size;
        public int HeightmapResolution => (int)_heightmap;
        public int AlphamapResolution => Mathf.Clamp(Mathf.ClosestPowerOfTwo(_alphamapResolution), 64, 2048);
        public int DetailResolution => Mathf.Clamp(Mathf.ClosestPowerOfTwo(_detailResolution), 64, 2048);
        public float MaxWadeDepth => _maxWadeDepth;

        /// <summary>생성기에 넘길 순수 값. ScriptableObject를 생성 코드에서 직접 읽지 않아 다른 스레드에서도 돌릴 수 있습니다.</summary>
        public IslandShapeParams CreateParams() => new IslandShapeParams
        {
            Size = _size,
            Resolution = HeightmapResolution,
            MainRadius = _mainRadius,
            BayRadius = _bayRadius,
            SatelliteMin = Mathf.Max(0, _satelliteCount.x),
            SatelliteMax = Mathf.Max(_satelliteCount.x, _satelliteCount.y),
            IsletMin = Mathf.Max(0, _isletCount.x),
            IsletMax = Mathf.Max(_isletCount.x, _isletCount.y),
            CoastNoise = _coastNoise,
            Warp = _warp,
            SeaDepth = _seaDepth,
            BeachWidth = _beachWidth,
            BeachHeight = _beachHeight,
            RollingHeight = _rollingHeight,
            MountainHeight = _mountainHeight,
            MountainCoverage = _mountainCoverage,
            CliffCoverage = _cliffCoverage,
            CliffHeight = _cliffHeight,
            ObjectDensity = _objectDensity,
            DetailDensity = _detailDensity,
            CampClearRadius = _campClearRadius,
        };
    }

    /// <summary>섬 생성 수치(값 복사본).</summary>
    public struct IslandShapeParams
    {
        public int Size;
        public int Resolution;
        public float MainRadius, BayRadius;
        public int SatelliteMin, SatelliteMax, IsletMin, IsletMax;
        public float CoastNoise, Warp;
        public float SeaDepth, BeachWidth, BeachHeight, RollingHeight, MountainHeight, MountainCoverage, CliffCoverage, CliffHeight;
        public float ObjectDensity, DetailDensity, CampClearRadius;
    }
}

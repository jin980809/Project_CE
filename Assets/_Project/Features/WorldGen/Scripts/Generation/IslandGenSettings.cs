using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 섬 생성 수치. 기획이 Data/WorldGen/ 의 에셋에서 조정합니다.
    /// 값을 바꾸면 같은 시드라도 다른 섬이 나오므로, 실서비스 섬이 생긴 뒤에는 IslandTerrainGenerator.GenVersion도 올립니다.
    /// </summary>
    [CreateAssetMenu(menuName = "ProjectCE/WorldGen/Island Gen Settings", fileName = "IslandGenSettings")]
    public class IslandGenSettings : ScriptableObject
    {
        [Header("크기")]
        [Tooltip("섬 영역 가로(X) 길이, m. 바다 여백 포함")]
        [SerializeField, Min(64)] private int _sizeX = 1500;
        [Tooltip("섬 영역 세로(Z) 길이, m. 바다 여백 포함")]
        [SerializeField, Min(64)] private int _sizeZ = 1100;
        [Tooltip("높이맵 한 칸 크기, m. 땅 파기를 고려해 1m를 기본으로 둡니다.")]
        [SerializeField, Min(1)] private int _cellSize = 1;
        [Tooltip("메시 청크 한 변의 칸 수")]
        [SerializeField, Range(16, 128)] private int _chunkCells = 64;

        [Header("해안선")]
        [Tooltip("섬 타원이 영역에서 차지하는 비율. 1이면 가장자리까지 꽉 참")]
        [SerializeField, Range(0.5f, 1f)] private float _islandFill = 0.8f;
        [Tooltip("해안선을 구불구불하게 만드는 노이즈 크기, m")]
        [SerializeField, Min(10f)] private float _coastNoiseScale = 320f;
        [Tooltip("해안선이 흔들리는 정도. 클수록 만·곶·작은 섬이 많아짐")]
        [SerializeField, Range(0f, 0.8f)] private float _coastNoiseStrength = 0.45f;
        [Tooltip("해안에서 내륙으로 땅이 올라오는 폭 (정규화 거리)")]
        [SerializeField, Range(0.02f, 0.5f)] private float _coastFalloff = 0.22f;

        [Header("높이")]
        [Tooltip("바다 바닥 높이, m (해수면 = 0)")]
        [SerializeField] private float _seaFloor = -6f;
        [Tooltip("해안 바로 안쪽 땅 높이, m")]
        [SerializeField] private float _landBase = 1f;
        [Tooltip("언덕·산이 추가로 올라가는 최대 높이, m")]
        [SerializeField, Min(0f)] private float _hillHeight = 38f;
        [Tooltip("언덕 노이즈 크기, m")]
        [SerializeField, Min(10f)] private float _hillNoiseScale = 220f;
        [SerializeField, Range(1, 8)] private int _hillOctaves = 5;
        [Tooltip("언덕 높낮이 대비. 클수록 평지와 산의 차이가 커짐")]
        [SerializeField, Range(0.5f, 3f)] private float _hillContrast = 1.6f;
        [Tooltip("1보다 크면 낮은 땅이 넓어지고 높은 곳만 뾰족하게 솟음")]
        [SerializeField, Range(0.5f, 4f)] private float _hillSharpness = 2.2f;

        [Header("표면 (색 구분)")]
        [Tooltip("이 높이(m) 아래는 모래")]
        [SerializeField] private float _sandMaxHeight = 1.8f;
        [Tooltip("이 높이(m) 위는 바위")]
        [SerializeField] private float _rockMinHeight = 24f;
        [Tooltip("면의 기울기(위를 향하는 정도)가 이보다 작으면 바위. 0.8 ≈ 37도")]
        [SerializeField, Range(0f, 1f)] private float _rockMaxNormalY = 0.8f;

        [Header("시드별 지형과 콘텐츠")]
        [SerializeField] private IslandArchetype _archetype = IslandArchetype.Automatic;
        [SerializeField, Range(0f, 1f)] private float _terraceChance = 0.4f;
        [SerializeField, Min(1f)] private float _terraceHeight = 5f;
        [SerializeField, Range(0, 12)] private int _pondCount = 4;
        [SerializeField, Range(1, 12)] private int _landmarkCount = 5;
        [SerializeField, Range(0f, 1f)] private float _propDensity = 0.58f;
        [SerializeField, Min(5f)] private float _propSpacing = 11f;
        [SerializeField, Range(0, 12000)] private int _maxProps = 5000;

        public IslandArchetype Archetype => _archetype;
        public float TerraceChance => _terraceChance;
        public float TerraceHeight => _terraceHeight;
        public int PondCount => _pondCount;
        public int LandmarkCount => _landmarkCount;
        public float PropDensity => _propDensity;
        public float PropSpacing => _propSpacing;
        public int MaxProps => _maxProps;

        public int SizeX => _sizeX;
        public int SizeZ => _sizeZ;
        public int CellSize => _cellSize;
        public int ChunkCells => _chunkCells;
        public float IslandFill => _islandFill;
        public float CoastNoiseScale => _coastNoiseScale;
        public float CoastNoiseStrength => _coastNoiseStrength;
        public float CoastFalloff => _coastFalloff;
        public float SeaFloor => _seaFloor;
        public float LandBase => _landBase;
        public float HillHeight => _hillHeight;
        public float HillNoiseScale => _hillNoiseScale;
        public int HillOctaves => _hillOctaves;
        public float HillContrast => _hillContrast;
        public float HillSharpness => _hillSharpness;
        public float SandMaxHeight => _sandMaxHeight;
        public float RockMinHeight => _rockMinHeight;
        public float RockMaxNormalY => _rockMaxNormalY;
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>배치된 물건 하나. Id는 생성 순서라 같은 시드·같은 규칙이면 항상 같습니다(나중에 채집 상태 동기화 키로 씁니다).</summary>
    public struct IslandPlacement
    {
        public int Id;
        public int Rule;
        public Vector3 Position;
        public Quaternion Rotation;
        public float Scale;
    }

    /// <summary>돌산 하나의 자리. 위에 얹을 식생을 놓을 때 씁니다.</summary>
    public struct IslandFormation
    {
        public Vector3 Center;
        public float Radius;
    }

    /// <summary>
    /// 필수 구조물 종류(레벨 요청서 L01, 기준 섬 배치 L02). Plateau는 사다리로만 오르는 절벽 고원이고,
    /// CliffTop(돌산 위 연료통)은 L02에서 절벽 고원으로 합쳐져 더 쓰지 않습니다(번호가 밀리지 않게 남겨 둠).
    /// Cave는 고인돌 바위 굴(중거리 구조물), WolfDen은 늑대 서식지 가운데의 뼈 굴(12-10)입니다. 새 종류는 맨 뒤에 붙입니다.
    /// </summary>
    public enum IslandLandmarkKind
    {
        Plane, Pilot, BaseSite, Cargo, FuelCan, Pond, Plateau, Ladder, Cave, CliffTop, BigTree, ClueCargo, BoarHabitat, WolfHabitat,
        WolfDen,
        /// <summary>멧돼지 서식지 가운데의 박치기 바위(L01 5-1). Yaw는 모델 회전이고 둥지는 모델 옆으로 뻗은 가지 끝에 있습니다.</summary>
        RamRock,
        /// <summary>멧돼지 서식지의 진흙탕. 사람이 마실 수 없어 Pond와 따로 둡니다.</summary>
        MudWallow,
        /// <summary>산줄기의 정상. Radius = 나무 없는 봉우리 반지름, Height = 해발 높이. 등성이와 고개는 IslandMap.Mountain.</summary>
        Mountain,
        /// <summary>강이 시작하는 산 위 샘. 물길 전체는 IslandMap.River.</summary>
        River,
        /// <summary>기믹으로 가는 길 중간의 화물 잔해 무리. 뒤질 수 있는 짐은 같은 Site의 ClueCargo로 하나씩 적습니다.</summary>
        CargoPile,
        /// <summary>바위틈의 작은 민물 샘과 둘레의 바나나 나무. Position.y = 수면.</summary>
        BananaSpring,
        /// <summary>사슴·토끼가 모이는 트인 풀밭.</summary>
        GameMeadow,
    }

    /// <summary>지면에 그리는 자국의 종류. 칠하기와 풀 비우기가 같이 읽습니다.</summary>
    public enum IslandGroundKind { Trail, Earth, DryChannel, Riverbed }

    /// <summary>지면 자국 한 점(짐승 길·맨땅·마른 물길). 점을 이어 찍어 띠를 만듭니다.</summary>
    public struct IslandGroundMark
    {
        public Vector2 Center;
        public float Radius;
        public float Strength;
        public IslandGroundKind Kind;
    }

    /// <summary>서식지를 알려 주는 표지 소품의 종류(L01 5-1·5-2).</summary>
    public enum IslandPropKind { FallenTree, BoarRoot, WolfPaw, SmallBone, LargeBone }

    /// <summary>표지 소품 하나. 게임 상태가 없는 장식이라 배치 물건(IslandPlacement)과 나눕니다.</summary>
    public struct IslandProp
    {
        public IslandPropKind Kind;
        public Vector3 Position;
        public float Yaw;
        public float Scale;
        public int Variant;
    }

    /// <summary>파 놓은 물가 하나. 지형을 깎을 때와 똑같은 모양을 지면 칠하기와 풀 분포가 다시 씁니다.</summary>
    public struct IslandPondShape
    {
        public Vector2 Center;
        public ulong Seed;
        public float Stretch, Turn, Radius, Wobble;
        public bool Mud;
    }

    /// <summary>
    /// 필수 구조물 하나. Site는 연료통·단서 잔해가 어느 구조물에 속하는지(시작 구역은 BaseSite)입니다.
    /// Radius·Height 뜻은 종류마다 다릅니다: 연못 = 물가 최대 반지름, 고원 = 모델 긴 쪽 반지름·아래층 절벽 높이,
    /// 동굴·늑대 굴·박치기 바위 = 모델이 차지하는 반지름, 서식지 = 활동 범위 반지름, 사다리 = 발에서 벽 가장자리까지 수평 거리·높이.
    /// Yaw는 Unity 회전(+Z 기준, 도)입니다. 동굴·늑대 굴은 입구 모델 앞(+Z)이 보는 방향, 고원은 모델 회전(사다리 쪽 +Z), 사다리는 사람 쪽(벽 반대쪽) 방향입니다.
    /// 큰 나무 위 연료통의 높이는 모델에 맞춰 그릴 때 정합니다.
    /// </summary>
    public struct IslandLandmark
    {
        public IslandLandmarkKind Kind;
        public IslandLandmarkKind Site;
        public Vector3 Position;
        public float Yaw;
        public float Radius;
        public float Height;
        /// <summary>연료가 미량인 통(시작 위치의 금 간 통, 해안·작은 섬의 통).</summary>
        public bool Small;
    }

    /// <summary>시드 하나로 만든 섬 데이터 전체. Unity 오브젝트를 들고 있지 않습니다.</summary>
    public sealed class IslandMap
    {
        public ulong Seed;
        public IslandHeightField Field;
        public IslandShapeParams Params;
        public IslandRules Rules;
        public Vector3 CampPosition;
        /// <summary>캠프가 바다를 바라보는 방향(도).</summary>
        public float CampYaw;
        public Vector3 SpawnPosition;
        public readonly List<IslandPlacement> Objects = new List<IslandPlacement>();
        public readonly List<IslandPlacement> TerrainTrees = new List<IslandPlacement>();
        public readonly List<IslandFormation> Formations = new List<IslandFormation>();
        public readonly List<Vector3> Habitat = new List<Vector3>();
        /// <summary>필수 구조물(시작 구역, 절벽 고원, 동굴, 연못, 서식지, 큰 나무, 연료통, 단서 잔해).</summary>
        public readonly List<IslandLandmark> Landmarks = new List<IslandLandmark>();
        internal readonly List<IslandPondShape> Ponds = new List<IslandPondShape>();
        /// <summary>섬 안쪽을 가로지르는 산줄기. 자리가 없으면 null(검증에서 떨어짐).</summary>
        public IslandMountain Mountain;
        /// <summary>산에서 바다까지 흐르는 강. 없으면 null(검증에서 떨어짐).</summary>
        public IslandRiver River;
        public readonly List<IslandGroundMark> GroundMarks = new List<IslandGroundMark>();
        public readonly List<IslandProp> Props = new List<IslandProp>();
        /// <summary>필수 구조물 자리를 찾지 못한 이유. 비어 있지 않으면 검증에서 떨어집니다.</summary>
        public readonly List<string> LandmarkErrors = new List<string>();
        /// <summary>생성 결과 요약값. 호스트와 클라이언트가 같은 섬을 만들었는지 비교할 때 씁니다.</summary>
        public uint Checksum;
    }
}

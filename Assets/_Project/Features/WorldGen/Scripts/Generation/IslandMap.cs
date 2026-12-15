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
    }

    /// <summary>
    /// 필수 구조물 하나. Site는 연료통·단서 잔해가 어느 구조물에 속하는지(시작 구역은 BaseSite)입니다.
    /// Radius·Height 뜻은 종류마다 다릅니다: 연못 = 물가 최대 반지름, 고원 = 모델 긴 쪽 반지름·아래층 절벽 높이,
    /// 동굴·늑대 굴 = 모델이 차지하는 반지름, 서식지 = 구역 반지름, 사다리 = 발에서 벽 가장자리까지 수평 거리·높이.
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
        // 지형을 깎을 때와 똑같은 물가를 지표 및 풀 분포에도 사용한다.
        internal readonly List<(Vector2 Center, ulong Seed, float Stretch, float Turn, float Radius)> Ponds = new();
        /// <summary>필수 구조물 자리를 찾지 못한 이유. 비어 있지 않으면 검증에서 떨어집니다.</summary>
        public readonly List<string> LandmarkErrors = new List<string>();
        /// <summary>생성 결과 요약값. 호스트와 클라이언트가 같은 섬을 만들었는지 비교할 때 씁니다.</summary>
        public uint Checksum;
    }
}

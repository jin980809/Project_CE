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

    /// <summary>필수 구조물 종류(레벨 요청서 L01). 모델이 나오기 전까지는 임시 도형으로 그립니다.</summary>
    public enum IslandLandmarkKind
    {
        Plane, Pilot, BaseSite, Cargo, FuelCan, Pond, Plateau, Ladder, Cave, WolfDen, BoarDen, BigTree, ClueCargo,
    }

    /// <summary>
    /// 필수 구조물 하나. Site는 연료통·단서 잔해가 어느 구조물에 속하는지(시작 구역은 BaseSite)입니다.
    /// Radius·Height 뜻은 종류마다 다릅니다: 연못 = 수면 반지름, 고원 = 윗면 반지름·절벽 높이, 동굴 = 바닥 반지름·깊이,
    /// 서식지 = 구역 반지름, 큰 나무·사다리 = 높이. 고원·동굴의 Yaw는 입구(사다리·경사로) 방향의 수학 각도(+X에서 +Z 쪽, 도)이고,
    /// 나머지의 Yaw는 Unity 회전(+Z 기준, 도)입니다.
    /// </summary>
    public struct IslandLandmark
    {
        public IslandLandmarkKind Kind;
        public IslandLandmarkKind Site;
        public Vector3 Position;
        public float Yaw;
        public float Radius;
        public float Height;
        /// <summary>연료가 미량인 통(시작 위치의 금 간 통, 작은 섬의 통).</summary>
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
        /// <summary>필수 구조물(시작 구역, 고원·절벽, 동굴, 연못, 서식지, 큰 나무, 연료통, 단서 잔해).</summary>
        public readonly List<IslandLandmark> Landmarks = new List<IslandLandmark>();
        /// <summary>필수 구조물 자리를 찾지 못한 이유. 비어 있지 않으면 검증에서 떨어집니다.</summary>
        public readonly List<string> LandmarkErrors = new List<string>();
        /// <summary>생성 결과 요약값. 호스트와 클라이언트가 같은 섬을 만들었는지 비교할 때 씁니다.</summary>
        public uint Checksum;
    }
}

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
        /// <summary>생성 결과 요약값. 호스트와 클라이언트가 같은 섬을 만들었는지 비교할 때 씁니다.</summary>
        public uint Checksum;
    }
}

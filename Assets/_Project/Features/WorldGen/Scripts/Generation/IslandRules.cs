using System;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>돌산을 이루는 조각의 역할. None이면 보통 배치 규칙입니다.</summary>
    public enum IslandFormationPart { None, Pillar, Base, Boulder }

    /// <summary>배치 규칙이 놓는 것의 갈래. 서식지·빈터에서 무엇을 뺄지 정할 때 씁니다.</summary>
    public enum IslandScatterKind { Other, Tree, Rock, Bush }

    /// <summary>물건 하나를 어디에 얼마나 둘지. 높이는 해수면 기준 m, 해안 거리는 땅 + / 물 - (m).</summary>
    [Serializable]
    public struct IslandScatterRule
    {
        public bool AsTerrainTree;
        public float Spacing;
        public float Chance;
        public float MinHeight, MaxHeight;
        public float MinCoast, MaxCoast;
        public float MinSlope, MaxSlope;
        public float ClusterScale;
        public float ClusterThreshold;
        public float MinScale, MaxScale;
        public float AlignToNormal;
        public float Sink;
        public float Radius;
        public bool MainIslandOnly;
        /// <summary>0보다 크면 이 반지름(배율 곱) 안의 가장 낮은 지면에 맞춰, 큰 바위 아래가 뜨지 않게 합니다.</summary>
        public float FitRadius;
        /// <summary>돌산 조각이면 흩뿌리지 않고 IslandRockFormations가 조합합니다.</summary>
        public IslandFormationPart Formation;
    }

    /// <summary>풀·해초(Terrain 디테일) 한 종류의 분포.</summary>
    [Serializable]
    public struct IslandDetailRule
    {
        public float MinHeight, MaxHeight;
        public float MinCoast, MaxCoast;
        public float MaxSlope;
        public float PatchScale;
        public float PatchThreshold;
        public int Coverage;
    }

    /// <summary>지면 레이어 역할별 번호(프로필의 TerrainLayer 배열 기준). 없으면 -1.</summary>
    [Serializable]
    public struct IslandSurfaceRoles
    {
        public int SeaFloor, Beach, Shells, Shallow, Mud, Rock, Grass, GrassAlt;
    }

    /// <summary>생성기에 넘기는 규칙 묶음(값만). IslandBiomeProfile.CreateRules()가 만듭니다.</summary>
    public sealed class IslandRules
    {
        public IslandScatterRule[] Scatter = Array.Empty<IslandScatterRule>();
        /// <summary>Scatter와 같은 번호의 갈래.</summary>
        public IslandScatterKind[] Kinds = Array.Empty<IslandScatterKind>();
        /// <summary>Scatter와 같은 번호의 나무 종류(나무가 아니면 None).</summary>
        public IslandTreeSpecies[] Species = Array.Empty<IslandTreeSpecies>();
        public IslandDetailRule[] Details = Array.Empty<IslandDetailRule>();
        public IslandSurfaceRoles Surface;
        public int LayerCount;
    }
}

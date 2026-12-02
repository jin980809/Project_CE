using System;
using System.Collections.Generic;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 섬 높이맵. 높이는 cm 단위 정수(short)로 저장합니다.
    /// 서버·클라이언트가 비트 단위로 같은 값을 가져야 하고, 나중에 땅 파기 변경층(같은 격자의 cm 차이값)을 더하기 쉽게 하기 위해서입니다.
    /// 월드 좌표에서 섬 중심이 (0, 0)이고, 격자점 (0, 0)은 (-SizeX/2, -SizeZ/2)에 있습니다.
    /// </summary>
    public sealed class IslandHeightmap
    {
        private readonly short[] _heightsCm;

        public IslandHeightmap(ulong seed, int genVersion, int pointsX, int pointsZ, int cellSize)
        {
            Seed = seed;
            GenVersion = genVersion;
            PointsX = pointsX;
            PointsZ = pointsZ;
            CellSize = cellSize;
            OriginX = -(pointsX - 1) * cellSize * 0.5f;
            OriginZ = -(pointsZ - 1) * cellSize * 0.5f;
            _heightsCm = new short[pointsX * pointsZ];
        }

        public ulong Seed { get; }
        public IslandArchetype Archetype { get; internal set; }
        public bool Terraced { get; internal set; }
        public List<IslandPond> Ponds { get; } = new List<IslandPond>();
        public List<IslandPlacement> Landmarks { get; } = new List<IslandPlacement>();
        public List<IslandPlacement> Props { get; } = new List<IslandPlacement>();
        public int GenVersion { get; }
        /// <summary>X 방향 격자점 수 (칸 수 + 1)</summary>
        public int PointsX { get; }
        public int PointsZ { get; }
        public int CellSize { get; }
        public float OriginX { get; }
        public float OriginZ { get; }
        public float WidthMeters => (PointsX - 1) * CellSize;
        public float DepthMeters => (PointsZ - 1) * CellSize;

        public short GetCm(int ix, int iz) => _heightsCm[iz * PointsX + ix];

        public void SetCm(int ix, int iz, short value) => _heightsCm[iz * PointsX + ix] = value;

        public float GetMeters(int ix, int iz) => _heightsCm[iz * PointsX + ix] * 0.01f;

        public float WorldX(int ix) => OriginX + ix * CellSize;

        public float WorldZ(int iz) => OriginZ + iz * CellSize;

        /// <summary>월드 좌표의 높이(m). 격자 사이는 메시와 같은 삼각형 분할로 보간해서 메시 표면과 정확히 맞춥니다.</summary>
        public float SampleHeight(float worldX, float worldZ)
        {
            float gx = (worldX - OriginX) / CellSize;
            float gz = (worldZ - OriginZ) / CellSize;
            if (gx < 0f || gz < 0f || gx > PointsX - 1 || gz > PointsZ - 1) return GetMeters(0, 0);

            int ix = Math.Min((int)gx, PointsX - 2);
            int iz = Math.Min((int)gz, PointsZ - 2);
            float fx = gx - ix;
            float fz = gz - iz;
            float h00 = GetMeters(ix, iz);
            float h10 = GetMeters(ix + 1, iz);
            float h01 = GetMeters(ix, iz + 1);
            float h11 = GetMeters(ix + 1, iz + 1);
            // IslandChunkMeshBuilder와 같은 대각선(00-11)으로 나눈 두 삼각형
            return fx >= fz
                ? h00 + (h10 - h00) * fx + (h11 - h10) * fz
                : h00 + (h11 - h01) * fx + (h01 - h00) * fz;
        }

        /// <summary>높이맵 전체의 해시. 서버와 클라이언트가 같은 섬을 만들었는지 비교할 때 씁니다.</summary>
        public ulong ComputeChecksum()
        {
            ulong h = 0xCBF29CE484222325UL;
            foreach (short v in _heightsCm)
            {
                h ^= (ushort)v;
                h *= 0x100000001B3UL;
            }
            return h;
        }

        public float SampleSlope(float x, float z)
        {
            float d = CellSize;
            float dx = (SampleHeight(x + d, z) - SampleHeight(x - d, z)) / (2f * d);
            float dz = (SampleHeight(x, z + d) - SampleHeight(x, z - d)) / (2f * d);
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        public bool IsPond(float x, float z, float margin = 0f)
        {
            foreach (var pond in Ponds)
            {
                if (pond.Contains(x, z, margin)) return true;
            }
            return false;
        }

        /// <summary>지형과 모든 배치를 포함한 비교용 체크섬입니다.</summary>
        public ulong ComputeContentChecksum()
        {
            ulong h = ComputeChecksum();
            Hash(ref h, GenVersion); Hash(ref h, (int)Archetype); Hash(ref h, Terraced ? 1 : 0);
            Hash(ref h, Ponds.Count);
            foreach (var p in Ponds)
            {
                Hash(ref h, p.X); Hash(ref h, p.Z); Hash(ref h, p.RadiusX); Hash(ref h, p.RadiusZ);
                Hash(ref h, p.WaterHeight); Hash(ref h, p.Depth); Hash(ref h, p.Phase); Hash(ref h, p.Bend); Hash(ref h, p.Detail);
            }
            Hash(ref h, Landmarks.Count); Hash(ref h, Props.Count);
            foreach (var items in new[] { Landmarks, Props })
                foreach (var p in items)
                {
                    Hash(ref h, (int)p.Kind); Hash(ref h, p.X); Hash(ref h, p.Y); Hash(ref h, p.Z);
                    Hash(ref h, p.Yaw); Hash(ref h, p.Scale); Hash(ref h, p.Clearance);
                }
            return h;
        }

        private static void Hash(ref ulong hash, float value)
        {
            hash ^= unchecked((uint)(int)Math.Round(value * 1000.0, MidpointRounding.AwayFromZero));
            hash = unchecked(hash * 0x100000001B3UL);
        }
    }
}


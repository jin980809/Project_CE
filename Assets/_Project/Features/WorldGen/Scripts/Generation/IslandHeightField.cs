using System;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 생성된 섬의 높이 격자. 월드 좌표 (0,0)이 섬 영역 가운데, 해수면 y = 0입니다.
    /// 높이·해안 거리·섬 번호를 같이 들고 있어서 배치 규칙과 Terrain 빌더가 모두 이것만 읽습니다.
    /// </summary>
    public sealed class IslandHeightField
    {
        public readonly int Resolution;
        public readonly float Size;
        public readonly float Cell;
        /// <summary>월드 y, m.</summary>
        public readonly float[] Heights;
        /// <summary>해안까지 거리, m. 땅은 +, 물은 -.</summary>
        public readonly float[] Coast;
        /// <summary>0 = 물, 1 = 가장 큰 섬, 2 이상 = 다른 섬.</summary>
        public readonly int[] Region;
        public float MinY { get; internal set; }
        public float MaxY { get; internal set; }

        public IslandHeightField(int resolution, float size)
        {
            Resolution = resolution;
            Size = size;
            Cell = size / (resolution - 1);
            Heights = new float[resolution * resolution];
            Coast = new float[resolution * resolution];
            Region = new int[resolution * resolution];
        }

        public float Origin => -Size * 0.5f;

        public int Index(int x, int z) => z * Resolution + x;

        public Vector3 CellToWorld(int x, int z) => new Vector3(Origin + x * Cell, Heights[Index(x, z)], Origin + z * Cell);

        public bool Contains(float x, float z)
        {
            float h = Size * 0.5f;
            return x >= -h && x <= h && z >= -h && z <= h;
        }

        public float SampleHeight(float x, float z) => Bilinear(Heights, x, z);

        public float SampleCoast(float x, float z) => Bilinear(Coast, x, z);

        public int SampleRegion(float x, float z)
        {
            int ix = Mathf.Clamp((int)Math.Round((x - Origin) / Cell), 0, Resolution - 1);
            int iz = Mathf.Clamp((int)Math.Round((z - Origin) / Cell), 0, Resolution - 1);
            return Region[Index(ix, iz)];
        }

        public Vector3 SampleNormal(float x, float z)
        {
            float d = Cell;
            float hx = SampleHeight(x + d, z) - SampleHeight(x - d, z);
            float hz = SampleHeight(x, z + d) - SampleHeight(x, z - d);
            return new Vector3(-hx, 2f * d, -hz).normalized;
        }

        /// <summary>경사, 도(0 = 평지).</summary>
        public float SampleSlope(float x, float z)
        {
            Vector3 n = SampleNormal(x, z);
            return (float)(Math.Acos(Mathf.Clamp(n.y, -1f, 1f)) * (180.0 / Math.PI));
        }

        private float Bilinear(float[] data, float x, float z)
        {
            float fx = Mathf.Clamp((x - Origin) / Cell, 0f, Resolution - 1.001f);
            float fz = Mathf.Clamp((z - Origin) / Cell, 0f, Resolution - 1.001f);
            int x0 = (int)fx, z0 = (int)fz;
            float tx = fx - x0, tz = fz - z0;
            int i = Index(x0, z0);
            float a = data[i] + (data[i + 1] - data[i]) * tx;
            float b = data[i + Resolution] + (data[i + Resolution + 1] - data[i + Resolution]) * tx;
            return a + (b - a) * tz;
        }
    }
}

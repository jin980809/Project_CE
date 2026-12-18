using System.Collections.Generic;
using System.Threading.Tasks;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 섬을 세우기 전에 섬 데이터만 보고 끝낼 수 있는 계산 묶음: 섬 데이터, 검증 결과, 지형 높이·지면 색·풀 배열.
    /// Unity 오브젝트를 만들지 않으므로 대기실에서 다른 스레드로 미리 만들어 둘 수 있다(<see cref="IslandMapCache"/>).
    /// 미리 만든 것이 없으면 섬 씬이 같은 <see cref="Compute"/>를 그 자리에서 부른다. 어느 쪽이든 결과는 같다.
    ///
    /// 섬을 세우면서 섬 데이터(바위 목록 등)를 고치므로, 고치기 전에(데이터를 만든 직후) 계산해야 한다.
    /// </summary>
    internal sealed class IslandPrebuilt
    {
        public IslandMap Map { get; private set; }

        /// <summary>필수 구조물 검증에서 나온 문제(<see cref="IslandValidator.Check"/>). 없으면 빈 목록.</summary>
        public List<string> Problems { get; private set; }

        /// <summary>TerrainData.SetHeights 형식 [z, x], 0~1.</summary>
        public float[,] Heights { get; private set; }

        public int AlphaResolution { get; private set; }

        /// <summary>TerrainData.SetAlphamaps 형식. 지면 레이어가 없으면 null.</summary>
        public float[,,] Alphas { get; private set; }

        public int DetailResolution { get; private set; }

        /// <summary>
        /// 풀 규칙마다 [z * 해상도 + x] 칸의 양(0~255). 한 칸도 없으면 그 규칙은 null.
        /// int[,]로 41장을 들고 있으면 170MB쯤이라 byte로 줄여 둔다. 넣을 때 int[,]로 바꾼다.
        /// </summary>
        public byte[][] Details { get; private set; }

        /// <summary>섬 데이터 하나로 나머지를 모두 계산한다. 아무 스레드에서나 불러도 된다(Unity 오브젝트를 읽지 않음).</summary>
        public static IslandPrebuilt Compute(IslandMap map, int alphaResolution, bool paintAlphas, int detailResolution)
        {
            var result = new IslandPrebuilt
            {
                Map = map,
                AlphaResolution = alphaResolution,
                DetailResolution = detailResolution,
            };
            // 셋 다 섬 데이터를 읽기만 하므로 동시에 돌린다. (풀은 안에서 다시 줄 단위로 나눠 돈다)
            var validate = Task.Run(() => result.Problems = IslandValidator.Check(map));
            var alphas = Task.Run(() =>
            {
                result.Heights = HeightsOf(map);
                if (paintAlphas) result.Alphas = IslandSurfacePainter.Paint(map, alphaResolution);
            });
            result.Details = DetailsOf(map, detailResolution);
            Task.WaitAll(validate, alphas);
            return result;
        }

        /// <summary>검증만 한다(씬에 배치된 섬을 쓸 때는 지형 배열이 필요 없다). 아무 스레드에서나 불러도 된다.</summary>
        public static IslandPrebuilt ValidateOnly(IslandMap map) =>
            new IslandPrebuilt { Map = map, Problems = IslandValidator.Check(map) };

        /// <summary>지형 배열까지 들어 있는지. <see cref="ValidateOnly"/>로 만든 것이면 false.</summary>
        public bool HasTerrain => Heights != null;

        private static float[,] HeightsOf(IslandMap map)
        {
            var f = map.Field;
            int n = f.Resolution;
            float range = f.MaxY - f.MinY;
            var heights = new float[n, n];
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                    heights[z, x] = (f.Heights[f.Index(x, z)] - f.MinY) / range;
            return heights;
        }

        private static byte[][] DetailsOf(IslandMap map, int res)
        {
            int count = map.Rules.Details?.Length ?? 0;
            var layers = new byte[count][];
            var buffer = new int[res, res];
            for (int i = 0; i < count; i++)
            {
                if (IslandDetailPainter.Fill(map, i, buffer) <= 0) continue;
                var layer = new byte[res * res];
                for (int z = 0; z < res; z++)
                {
                    int row = z * res;
                    for (int x = 0; x < res; x++) layer[row + x] = (byte)buffer[z, x];
                }
                layers[i] = layer;
            }
            return layers;
        }
    }
}

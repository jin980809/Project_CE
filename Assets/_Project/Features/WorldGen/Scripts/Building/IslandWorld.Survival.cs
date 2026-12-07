using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 생존 기능이 섬에 묻는 것: 근처에 뜰 수 있는 물이 있는지(IWaterMap), 미니맵에 그릴 섬 그림(IIslandMap).
    /// 생성 코드(IslandWorld.cs)와 나눠 두려고 partial로 분리했습니다.
    /// 연못(필수 구조물 민물 수원) 근처는 민물, 그 밖의 물은 바다(짠물)입니다.
    /// </summary>
    public sealed partial class IslandWorld : IWaterMap, IIslandMap
    {
        // 물을 뜰 수 있는 수면 아래 깊이(m). 젖은 모래 정도로는 뜨지 못한다.
        private const float ScoopDepth = 0.05f;
        private static readonly Vector2[] WaterProbes =
            { Vector2.zero, Vector2.right, Vector2.left, Vector2.up, Vector2.down, new Vector2(.7f, .7f), new Vector2(-.7f, .7f), new Vector2(.7f, -.7f), new Vector2(-.7f, -.7f) };

        private Texture2D _mapTexture;
        private IslandMap _mapTextureSource;

        /// <summary>해수면은 y = 0. 둘레 몇 군데를 찍어 물가에서도 뜰 수 있게 합니다.</summary>
        public WaterKind WaterNear(Vector3 position, float reach)
        {
            if (Map == null) return WaterKind.None;
            if (FreshWaterNear(position, reach)) return WaterKind.Fresh;
            var f = Map.Field;
            foreach (var probe in WaterProbes)
            {
                float x = position.x + probe.x * reach, z = position.z + probe.y * reach;
                if (f.Contains(x, z) && f.SampleHeight(x, z) < -ScoopDepth) return WaterKind.Sea;
            }
            return WaterKind.None;
        }

        public bool TryGetWaterColumn(Vector3 position, out float surfaceY, out float depth)
        {
            surfaceY = 0f;
            depth = 0f;
            if (Map == null || !Map.Field.Contains(position.x, position.z)) return false;
            depth = surfaceY - Map.Field.SampleHeight(position.x, position.z);
            return depth > 0f;
        }

        /// <summary>섬 지도 그림. 섬을 새로 만들면 다음에 읽을 때 다시 그립니다.</summary>
        public Texture2D MapTexture
        {
            get
            {
                if (Map == null) return null;
                if (_mapTexture == null || _mapTextureSource != Map)
                {
                    ReleaseMapTexture();
                    _mapTexture = IslandMapPainter.Paint(Map);
                    _mapTextureSource = Map;
                }
                return _mapTexture;
            }
        }

        /// <summary>지도 그림이 덮는 월드 XZ 영역. 높이 격자는 월드 (0,0)이 가운데입니다.</summary>
        public Rect MapArea => Map != null ? new Rect(Map.Field.Origin, Map.Field.Origin, Map.Field.Size, Map.Field.Size) : default;

        private void OnDisable() => ReleaseMapTexture();

        private void ReleaseMapTexture()
        {
            if (_mapTexture != null) Remove(_mapTexture);
            _mapTexture = null;
            _mapTextureSource = null;
        }
    }
}

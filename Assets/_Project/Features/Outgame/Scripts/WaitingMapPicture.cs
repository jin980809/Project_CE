using System.Threading.Tasks;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Outgame
{
    /// <summary>내가 밝힌 곳만 남긴 섬 지도 그림을 만든다. 대기실 화면·섬 카드(WaitingRoomMap)와 선착장 액자(<see cref="OutgameDock"/>)가 같이 쓴다.</summary>
    public static class WaitingMapPicture
    {
        /// <summary>그릴 수 있는 지도인지. 생성기 버전이 다르면 같은 seed라도 다른 섬이 그려지므로 빈 지도로 둔다.</summary>
        public static bool CanPaint(WaitingMap map) =>
            map != null && map.State == WaitingMap.Kind.Visited && map.GenVersion == WorldLaunch.GenVersion
            && IslandMapPreview.Painter != null && MapRevealSnapshot.Parse(map.Revealed) != null;

        /// <param name="pictureOnly">true: 아직 열지 않은 섬이라 출발 준비(무거운 지형 계산) 없이 그림만 그린다.</param>
        /// <returns>한 변이 Size인 그림. 밝힌 기록이 이 섬과 맞지 않으면 Pixels가 null.</returns>
        public static async Task<(Color32[] Pixels, int Size)> PaintAsync(WaitingMap map, bool pictureOnly = false)
        {
            var revealed = MapRevealSnapshot.Parse(map.Revealed);
            var painter = IslandMapPreview.Painter;
            var picture = await (pictureOnly ? painter.PaintOnlyAsync(map.Seed) : painter.PaintAsync(map.Seed));
            var pixels = revealed.Fits(picture.Area) ? await Task.Run(() => Compose(picture, revealed)) : null;
            return (pixels, picture.Size);
        }

        // 밝힌 정도를 투명도로 넣어, 안 밝힌 곳은 뒤의 빈 지도가 보이게 한다.
        private static Color32[] Compose(IslandMapPicture picture, MapRevealSnapshot revealed)
        {
            var size = picture.Size;
            var step = picture.Area.width / size;
            var pixels = new Color32[size * size];
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var color = picture.Pixels[y * size + x];
                    color.a = (byte)(revealed.Sample((x + .5f) * step, (y + .5f) * step) * 255f);
                    pixels[y * size + x] = color;
                }
            }

            return pixels;
        }

        /// <summary>쓰고 나면 부른 쪽이 지운다(Destroy).</summary>
        public static Texture2D ToTexture(Color32[] pixels, int size)
        {
            // 화면에는 절반 크기쯤으로 보이므로 밉맵을 만들어 자글거리지 않게 한다.
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = "WaitingRoomMap",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }
    }
}

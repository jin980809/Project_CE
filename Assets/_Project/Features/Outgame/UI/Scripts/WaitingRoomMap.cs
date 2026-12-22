using System;
using System.Threading.Tasks;
using ProjectCE.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 대기실 미니맵과 방 생성 화면의 섬 카드 지도. 빈 지도 그림 위에 내가 밝힌 곳만 겹쳐 그린다. 처음 가는 섬이면 자물쇠를 보여 준다.
    /// </summary>
    public sealed class WaitingRoomMap : MonoBehaviour
    {
        [Tooltip("밝힌 곳을 그릴 정사각형 칸(빈 지도 위)")]
        [SerializeField] private RawImage _revealed;
        [SerializeField] private GameObject _lock;
        [SerializeField] private Text _status;
        [Tooltip("섬 카드용. 아직 열지 않은 섬이라 출발 준비(무거운 지형 계산) 없이 그림만 그린다")]
        [SerializeField] private bool _card;

        private string LoadingText => _card ? "불러오는 중…" : "지도를 불러오는 중…";

        private WaitingMap _shown;
        private Texture2D _texture;

        public void Show(WaitingMap map)
        {
            // 대기실 상태가 바뀔 때마다 불리므로 지도가 바뀌었을 때만 다시 그린다.
            if (ReferenceEquals(map, _shown))
            {
                return;
            }

            _shown = map;
            ClearPicture();
            var state = map?.State ?? WaitingMap.Kind.Unknown;
            if (_lock != null)
            {
                _lock.SetActive(state == WaitingMap.Kind.New);
            }

            SetStatus(state == WaitingMap.Kind.Loading ? LoadingText : "");
            if (state == WaitingMap.Kind.Visited)
            {
                Draw(map);
            }
        }

        private async void Draw(WaitingMap map)
        {
            var revealed = MapRevealSnapshot.Parse(map.Revealed);
            var painter = IslandMapPreview.Painter;
            // 생성기 버전이 다르면 같은 seed라도 다른 섬이 그려지므로 빈 지도로 둔다.
            if (revealed == null || painter == null || _revealed == null || map.GenVersion != WorldLaunch.GenVersion)
            {
                return;
            }

            SetStatus(LoadingText);
            try
            {
                var picture = await (_card ? painter.PaintOnlyAsync(map.Seed) : painter.PaintAsync(map.Seed));
                var pixels = revealed.Fits(picture.Area) ? await Task.Run(() => Compose(picture, revealed)) : null;
                if (this == null || !ReferenceEquals(map, _shown))
                {
                    return; // 기다리는 동안 방을 나갔거나 다른 지도로 바뀜
                }

                SetStatus("");
                if (pixels != null)
                {
                    SetPicture(pixels, picture.Size);
                }
            }
            catch (Exception e)
            {
                // 지도는 꾸밈이라 실패해도 대기실은 그대로 쓴다.
                Debug.LogException(e);
                if (this != null && ReferenceEquals(map, _shown))
                {
                    SetStatus("");
                }
            }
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

        private void SetPicture(Color32[] pixels, int size)
        {
            // 화면에는 절반 크기쯤으로 보이므로 밉맵을 만들어 자글거리지 않게 한다.
            _texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = "WaitingRoomMap",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
            };
            _texture.SetPixels32(pixels);
            _texture.Apply(true, true);
            _revealed.texture = _texture;
            _revealed.enabled = true;
        }

        private void ClearPicture()
        {
            if (_revealed != null)
            {
                _revealed.enabled = false;
                _revealed.texture = null;
            }

            if (_texture != null)
            {
                Destroy(_texture);
                _texture = null;
            }
        }

        private void SetStatus(string text)
        {
            if (_status != null)
            {
                _status.text = text;
            }
        }

        private void OnDestroy() => ClearPicture();
    }
}

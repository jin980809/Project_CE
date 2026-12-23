using System;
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
            if (_revealed == null || !WaitingMapPicture.CanPaint(map))
            {
                return;
            }

            SetStatus(LoadingText);
            try
            {
                var (pixels, size) = await WaitingMapPicture.PaintAsync(map, _card);
                if (this == null || !ReferenceEquals(map, _shown))
                {
                    return; // 기다리는 동안 방을 나갔거나 다른 지도로 바뀜
                }

                SetStatus("");
                if (pixels != null)
                {
                    SetPicture(pixels, size);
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

        private void SetPicture(Color32[] pixels, int size)
        {
            _texture = WaitingMapPicture.ToTexture(pixels, size);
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

using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 알림 줄(실패 문구, 섬에서 돌아온 이유). 문구 길이에 맞춰 판자 폭을 바꾸고, 짧으면 짧은 판자 그림을 쓴다(12-31 피드백).
    /// 타이틀에서는 오른쪽 메뉴를 덮지 않게, 긴 문구일 때 왼쪽으로 옮긴다.
    /// </summary>
    public sealed class NoticeBar : MonoBehaviour
    {
        [SerializeField] private Image _plank;
        [SerializeField] private Text _text;
        [SerializeField] private Sprite _shortPlank;
        [SerializeField] private Sprite _longPlank;

        // 글자 양옆 자리(왼쪽 여백 44 + 오른쪽 닫기 버튼 쪽 154)와, 줄이 바뀌지 않게 두는 여유.
        private const float SidePadding = 198f;
        private const float Slack = 12f;

        private const float MinWidth = 440f;
        private const float MaxWidth = 1215f;

        // 이보다 짧으면 짧은 판자 그림.
        private const float ShortWidth = 620f;

        // 타이틀 메뉴 버튼의 왼쪽 끝은 x 316(화면 가운데 기준). 그 앞에서 끝낸다.
        private const float MenuLeft = 290f;

        /// <summary>문구를 넣고 크기를 맞춘다. besideMenu면 오른쪽에 타이틀 메뉴가 있다.</summary>
        public void Show(string message, bool besideMenu)
        {
            _text.text = message;

            // 글자 자동 줄이기가 켜져 있으면 줄인 크기로 잴 수 있어 재는 동안만 끈다.
            _text.resizeTextForBestFit = false;
            float width = Mathf.Clamp(_text.preferredWidth + SidePadding + Slack, MinWidth, MaxWidth);
            _text.resizeTextForBestFit = true;

            var rect = (RectTransform)transform;
            float height = rect.sizeDelta.y;
            rect.sizeDelta = new Vector2(width, height);
            float x = besideMenu ? Mathf.Min(0f, MenuLeft - width / 2f) : 0f;
            rect.anchoredPosition = new Vector2(x, rect.anchoredPosition.y);

            var sprite = width < ShortWidth ? _shortPlank : _longPlank;
            if (_plank == null || sprite == null)
            {
                return;
            }

            // 판자 끝(테두리)이 창보다 커서 찌그러지지 않게 줄이는 비율. 씬 빌더의 Skin과 같은 식.
            var border = sprite.border;
            _plank.sprite = sprite;
            _plank.pixelsPerUnitMultiplier = Mathf.Max(1f, (border.y + border.w) / (height * .9f), (border.x + border.z) / (width * .65f));
        }
    }
}

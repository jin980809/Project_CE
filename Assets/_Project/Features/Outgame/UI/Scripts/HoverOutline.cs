using ProjectCE.Shared.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 누를 수 있는 버튼에 마우스를 올리면 주황색 테두리를 보인다(와이어프레임 7p "선택 가능 버튼은 마우스오버 하면 주황색 테두리").
    /// 누를 수 없는(interactable = false) 버튼은 테두리를 보이지 않는다. 누르면 버튼 소리도 낸다(모든 버튼에 붙어 있어서).
    /// </summary>
    [RequireComponent(typeof(Selectable))]
    public sealed class HoverOutline : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler
    {
        [SerializeField] private Color _color = new Color(1f, .55f, .1f, 1f);
        [SerializeField] private float _width = 4f;

        private Selectable _selectable;
        private Outline _outline;

        private void Awake()
        {
            _selectable = GetComponent<Selectable>();
            // 버튼에 원래 있는 테두리(빌더의 AddFrame)와 따로, 마우스 테두리용을 하나 더 붙인다.
            _outline = gameObject.AddComponent<Outline>();

            _outline.effectColor = _color;
            _outline.effectDistance = new Vector2(_width, -_width);
            // 글자만 있는 버튼(거의 투명한 상자)은 테두리도 거의 안 보이게 상자 투명도를 따른다.
            _outline.useGraphicAlpha = true;
            _outline.enabled = false;
        }

        public void OnPointerEnter(PointerEventData eventData) => _outline.enabled = _selectable.IsInteractable();

        public void OnPointerExit(PointerEventData eventData) => _outline.enabled = false;

        // 떼는 순간에는 버튼 동작이 먼저 돌아 화면이 꺼지거나 버튼이 잠길 수 있어서 누르는 순간에 낸다.
        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && _selectable.IsInteractable()) UiSound.Click();
        }

        // 화면이 바뀌어 꺼졌다 켜지면 테두리가 남지 않게 한다.
        private void OnDisable()
        {
            if (_outline != null)
            {
                _outline.enabled = false;
            }
        }
    }
}

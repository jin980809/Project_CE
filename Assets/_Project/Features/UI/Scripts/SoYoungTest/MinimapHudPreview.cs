using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features
{
    public class MinimapHudPreview : MonoBehaviour
    {
        [Header("회전할 미니맵 커서 (비워두면 이 스크립트가 붙은 오브젝트가 회전함")]
        public RectTransform cursorRect;

        [Header("마우스 회전 감도 (숫자가 클수록 빨리 돎)")]
        public float angleOffset = -90f;

        private void Awake()
        {
            if (cursorRect == null)
            {
                cursorRect = GetComponent<RectTransform>();
            }
        }

        private void Update()
        {
            if (Mouse.current == null || cursorRect == null)
            {
                return;
            }

            Vector2 screenCenter = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            Vector2 mousePos = Mouse.current.position.ReadValue();
            Vector2 direction = mousePos - screenCenter;

            if (direction.sqrMagnitude < 0.01f)
            {
                return;
            }

            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg + angleOffset;
            cursorRect.localEulerAngles = new Vector3(0f, 0f, angle);
        }

    }
}

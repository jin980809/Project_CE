using UnityEngine;

namespace ProjectCE.Features
{
    public class TimeDialPreview : MonoBehaviour
    {
        [Header("회전 속도 (초당 회전 각도, 숫자가 클수록 빠름)")]
        public float rotateSpeed = 15f;
        private RectTransform dialRect;

        private void Awake()
        {
            dialRect = GetComponent<RectTransform>();
        }

        private void Update()
        {
           if (dialRect == null)
            {
                return;
            }

            dialRect.Rotate(0f, 0f, rotateSpeed * Time.deltaTime);

        }

    }
}

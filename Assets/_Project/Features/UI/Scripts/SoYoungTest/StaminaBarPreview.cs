using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;

namespace ProjectCE.Features
{
    public class StaminaBarPreview : MonoBehaviour
    {
        [Header("연결할 스태미나 게이지 이미지 (Image Type이 Filled여야 함)")]
        [SerializeField] private Image staminaFillImage;

        [Header("스태미나 수치 조절 (0 ~ 1 비율 기준, 1 = 100%)")]
        [Range(0.05f, 1f)]
        [SerializeField] private float drainPerPress = 0.15f;

        [Range(0.05f, 1f)]
        [SerializeField] private float recoverSpeed = 0.2f; // 초당 자연 회복 속도

        [Range(0f, 3f)]
        [SerializeField] private float recoverDelay = 0.8f; // 소모 후 회복 시작까지 대기 시간(초)

        [Header("게이지 이동 부드러움 (숫자가 클수록 빨리 따라가고, 낮을수록 느긋하게 스르륵 움직임)")]
        [Range(1f, 20f)]
        [SerializeField] private float smoothSpeed = 8f;

        private float targetStamina = 1f;
        private float displayStamina = 1f;
        private float lastDrainTime;

        private void Update()
        {
            if (Keyboard.current == null || staminaFillImage == null) return;

            // 1. 스페이스바를 누를 때마다 목표 스태미나 감소 (연타하면 계속 누적됨)
            if (Keyboard.current.spaceKey.wasPressedThisFrame)
            {
                targetStamina -= drainPerPress;
                lastDrainTime = Time.time;
            }
            // 2. 마지막 입력 후 대기 시간이 지나면 목표 스태미나 회복
            else if (Time.time - lastDrainTime >= recoverDelay)
            {
                targetStamina += recoverSpeed * Time.deltaTime;
            }

            // 3. 목표치 0 ~ 1 범위 고정
            targetStamina = Mathf.Clamp01(targetStamina);

            // 4. [핵심] 화면 게이지가 목표치를 향해 스르륵 부드럽게 이동 (Lerp)
            displayStamina = Mathf.Lerp(displayStamina, targetStamina, smoothSpeed * Time.deltaTime);
            staminaFillImage.fillAmount = displayStamina;
        }
    }
}

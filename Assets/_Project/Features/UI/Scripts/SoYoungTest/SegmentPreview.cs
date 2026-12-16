using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;

namespace ProjectCE.Features
{
    public class SegmentPreview : MonoBehaviour
    {
        [Header("1. 메인 체력/스태미나 슬라이더 (hp_Slider)")]
        [SerializeField] private Slider mainSlider;

        [Header("2. 상태이상 칸들의 LayoutElement 연결 (Image 1, Image 2...)")]
        [SerializeField] private LayoutElement[] statusSegments;

        [Header("바 전체 가로 길이 (hp_Slider의 Width 수치 입력)")]
        [SerializeField] private float totalBarWidth = 300f;

        [Header("좌클릭 1회당 변화량 (0.1 = 10%)")]
        [SerializeField] private float damagePerClick = 0.1f;
        [SerializeField] private float penaltyPerClick = 0.12f;

        [Header("시간 경과 후 자연 회복 설정")]
        [SerializeField] private float recoverDelay = 1.5f;      // 마지막 피격 후 회복 시작 대기 시간(초)
        [SerializeField] private float hpRecoverSpeed = 0.15f;   // 초당 체력 회복 속도
        [SerializeField] private float statusRecoverSpeed = 0.08f; // 초당 상태이상 완화 속도 (0이면 상태이상 유지)

        [Header("낑기듯 밀고 들어오는 부드러운 속도")]
        [SerializeField] private float smoothSpeed = 10f;

        private float targetHp = 1f;
        private float displayHp = 1f;
        private float[] targetRatios;
        private float[] displayRatios;
        private int nextIndex = 0;
        private float lastDamageTime;

        private void Awake()
        {
            if (mainSlider == null) mainSlider = GetComponent<Slider>();

            if (statusSegments != null)
            {
                targetRatios = new float[statusSegments.Length];
                displayRatios = new float[statusSegments.Length];
            }
        }

        private void Update()
        {
            if (Mouse.current == null) return;

            // 1. 마우스 좌클릭: 체력 감소 + 상태이상 칸이 오른쪽에서 낑기듯 자리 차지
            if (Mouse.current.leftButton.wasPressedThisFrame)
            {
                targetHp = Mathf.Clamp01(targetHp - damagePerClick);
                lastDamageTime = Time.time;

                if (statusSegments != null && statusSegments.Length > 0)
                {
                    targetRatios[nextIndex] = Mathf.Clamp(targetRatios[nextIndex] + penaltyPerClick, 0f, 0.45f);
                    nextIndex = (nextIndex + 1) % statusSegments.Length;
                }
            }

            else if (Time.time - lastDamageTime >= recoverDelay)
            {
                targetHp += hpRecoverSpeed * Time.deltaTime;

                if (targetRatios != null)
                {
                    for (int i = 0; i < targetRatios.Length; i++)
                    {
                        targetRatios[i] = Mathf.Max(0f, targetRatios[i] - statusRecoverSpeed * Time.deltaTime);
                    }
                }
            }

            // 2. R키: 전체 초기화
            if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
            {
                targetHp = 1f;
                for (int i = 0; i < targetRatios.Length; i++)
                {
                    targetRatios[i] = 0f;
                }
            }

            // 3. 각 상태이상 칸의 가로 길이(Preferred Width) 계산 및 반영
            float totalPenaltyRatio = 0f;
            if (statusSegments != null)
            {
                for (int i = 0; i < statusSegments.Length; i++)
                {
                    totalPenaltyRatio += targetRatios[i];
                    displayRatios[i] = Mathf.Lerp(displayRatios[i], targetRatios[i], smoothSpeed * Time.deltaTime);

                    if (statusSegments[i] != null)
                    {
                        statusSegments[i].preferredWidth = displayRatios[i] * totalBarWidth;
                    }
                }
            }

            // 4. 상태이상이 차지한 만큼 최대 체력 상한선 제한 (끼어드는 연출)
            float maxAvailableHp = Mathf.Clamp01(1f - totalPenaltyRatio);
            targetHp = Mathf.Min(targetHp, Mathf.Clamp01(1f - totalPenaltyRatio));
            displayHp = Mathf.Lerp(displayHp, targetHp, smoothSpeed * Time.deltaTime);

            if (mainSlider != null)
            {
                mainSlider.value = displayHp;
            }
        }
    }
}

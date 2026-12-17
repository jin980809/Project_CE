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

        [Header("상태이상 영역의 실제 가로 길이(px)")]
        [SerializeField] private float totalBarWidth = 533.322f;

        [Header("좌클릭 1회당 변화량 (0.1 = 10%)")]
        [SerializeField] private float damagePerClick = 0.1f;
        [SerializeField] private float penaltyPerClick = 0.12f;

        [Header("시간 경과 후 자연 회복 설정")]
        [SerializeField] private float recoverDelay = 1.5f;
        [SerializeField] private float hpRecoverSpeed = 0.15f;
        [SerializeField] private float statusRecoverSpeed = 0.08f;

        [Header("부드러운 변화 속도")]
        [SerializeField] private float smoothSpeed = 10f;

        private const float Epsilon = 0.0001f;

        private float targetHp = 1f;
        private float displayHp = 1f;
        private float[] targetRatios;
        private float[] displayRatios;
        private int nextIndex = 0;
        private float lastDamageTime;

        private void Awake()
        {
            if (mainSlider == null) mainSlider = GetComponent<Slider>();

            int count = statusSegments != null ? statusSegments.Length : 0;
            targetRatios = new float[count];
            displayRatios = new float[count];
        }

        private void Update()
        {
            if (Mouse.current == null) return;

            HandleInputAndRecovery();
            UpdateBars();
        }

        private void HandleInputAndRecovery()
        {
            // 좌클릭: 체력 감소 및 상태이상 비율 추가
            if (Mouse.current.leftButton.wasPressedThisFrame)
            {
                targetHp = Mathf.Clamp01(targetHp - damagePerClick);
                lastDamageTime = Time.time;

                if (targetRatios.Length > 0)
                {
                    targetRatios[nextIndex] = Mathf.Clamp(targetRatios[nextIndex] + penaltyPerClick, 0f, 0.45f);
                    nextIndex = (nextIndex + 1) % targetRatios.Length;
                }
            }
            // 대기 시간 경과 후 자연 회복
            else if (Time.time - lastDamageTime >= recoverDelay)
            {
                targetHp = Mathf.Clamp01(targetHp + hpRecoverSpeed * Time.deltaTime);

                for (int i = 0; i < targetRatios.Length; i++)
                {
                    targetRatios[i] = Mathf.Max(0f, targetRatios[i] - statusRecoverSpeed * Time.deltaTime);
                    if (targetRatios[i] < Epsilon)
                    {
                        targetRatios[i] = 0f;
                    }
                }
            }

            // R키: 초기화
            if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
            {
                targetHp = 1f;
                for (int i = 0; i < targetRatios.Length; i++)
                {
                    targetRatios[i] = 0f;
                    displayRatios[i] = 0f;
                }
            }
        }
        private void UpdateBars()
        {
            float totalPenaltyTarget = 0f;
            float totalPenaltyDisplay = 0f;

            for (int i = 0; i < targetRatios.Length; i++)
            {
                totalPenaltyTarget += targetRatios[i];

                displayRatios[i] = Mathf.Lerp(displayRatios[i], targetRatios[i], smoothSpeed * Time.deltaTime);
                if (Mathf.Abs(displayRatios[i] - targetRatios[i]) < Epsilon)
                {
                    displayRatios[i] = targetRatios[i];
                }

                totalPenaltyDisplay += displayRatios[i];
            }

            // 상태이상 점유량만큼 최대 체력 상한선 제한
            float maxHp = Mathf.Clamp01(1f - totalPenaltyTarget);
            targetHp = Mathf.Min(targetHp, maxHp);

            displayHp = Mathf.Lerp(displayHp, targetHp, smoothSpeed * Time.deltaTime);
            if (Mathf.Abs(displayHp - targetHp) < Epsilon)
            {
                displayHp = targetHp;
            }

            // 줄어든 체력 구간(1 - displayHp)을 기준으로 상태이상 칸 너비 분배
            float reducedHpGap = Mathf.Clamp01(1f - displayHp);
            float availableWidth = reducedHpGap * totalBarWidth;

            for (int i = 0; i < statusSegments.Length; i++)
            {
                if (statusSegments[i] != null)
                {
                    if (reducedHpGap <= Epsilon || totalPenaltyDisplay <= Epsilon)
                    {
                        statusSegments[i].preferredWidth = 0f;
                    }
                    else
                    {
                        // 상태이상 비율 합계 중 이 칸이 차지하는 비중만큼 줄어든 구간에 배분
                        float share = totalPenaltyDisplay > Epsilon ? displayRatios[i] / totalPenaltyDisplay : 0f;
                        float width = availableWidth * share;
                        statusSegments[i].preferredWidth = width < Epsilon ? 0f : width;
                    }
                }
            }

            if (mainSlider != null)
            {
                mainSlider.value = displayHp;
            }
        }
    }
}

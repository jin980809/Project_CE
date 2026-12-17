using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;

namespace ProjectCE.Features
{
    public class QuickSlotTest : MonoBehaviour
    {
        [Header("테스트할 슬롯들의 Toggle을 1-10번 순서대로 넣으세요.")]
        public Toggle[] slotToggles;

        private readonly Key[] hotkeys = new Key[]
        {
            Key.Digit1, Key.Digit2,
            Key.Digit3, Key.Digit4, Key.Digit5,
            Key.Digit6, Key.Digit7, Key.Digit8,
            Key.Digit9, Key.Digit0
        };

        private void Awake()
        {
            slotToggles = GetComponentsInChildren<Toggle>();
        }

        private void Start()
        {
            if (slotToggles != null && slotToggles.Length > 0 && slotToggles[0] != null)
            {
                slotToggles[0].isOn = true;
            }
        }

        private void Update()
        {
            if (Keyboard.current == null)
            {
                return;
            }

            for (int i = 0; i < hotkeys.Length; i++)
            {
                if (i < slotToggles.Length && Keyboard.current[hotkeys[i]].wasPressedThisFrame)
                {
                    if (slotToggles[i] != null)
                    {
                        // [수정됨] 현재 상태의 반대로 전환 (켜짐 <-> 꺼짐)
                        slotToggles[i].isOn = !slotToggles[i].isOn;
                    }
                }
            }
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Core
{
    /// <summary>
    /// E 하나가 한 가지 일만 하게 대상을 고르는 곳(12-17 기획 C15). 예전에는 기능마다 E를 따로 받아 작업대 창과 줍기가 함께 일어났다.
    /// 1) 상태가 E를 차지(동료 업음·연료통 듦·사다리·뗏목·누움·창 열림) 2) 손 닿는 쓰러진 동료 → <see cref="PlayerFocus.InteractTaken"/>이라 아무도 고르지 않는다.
    /// 3) 정면 각이 가장 작은 것. 그것과 <see cref="TieAngle"/>도 안이면 종류 순서(<see cref="InteractKind"/>), 같은 종류면 가까운 것.
    /// 기능마다 Update 순서가 달라서 지난 프레임에 모인 후보로 정한다. 누르는 순간 반응하는 기능과 떼는 순간 반응하는 기능이 섞여 있으므로,
    /// 누른 순간의 승자를 뗄 때까지 바꾸지 않는다.
    /// </summary>
    public static class InteractArbiter
    {
        public const float TieAngle = 10f;

        private static List<InteractOffer> _now = new List<InteractOffer>(), _last = new List<InteractOffer>();
        private static InteractOffer _winner;
        private static int _frame = -1;
        private static bool _wasDown;

        /// <summary>이번 프레임 E를 받을 대상. 없으면 null.</summary>
        public static InteractOffer Winner
        {
            get
            {
                Refresh();
                return PlayerFocus.InteractTaken ? null : _winner;
            }
        }

        internal static void Refresh()
        {
            if (_frame == Time.frameCount) return;
            Step(Time.frameCount, Keyboard.current != null && Keyboard.current.eKey.isPressed, PlayerFocus.InteractTaken);
        }

        internal static void Add(InteractOffer offer)
        {
            if (!_now.Contains(offer)) _now.Add(offer);
        }

        internal static void Step(int frame, bool down, bool taken)
        {
            // 한 프레임 넘게 아무도 부르지 않았으면 모아 둔 후보는 옛것이다.
            if (_frame != frame - 1) _now.Clear();
            _frame = frame;
            (_last, _now) = (_now, _last);
            _now.Clear();
            // 누르고 있는 동안과 뗀 프레임에는 누른 순간의 승자를 그대로 둔다.
            bool locked = _wasDown;
            _wasDown = down;
            if (locked) return;
            // 상태가 E를 차지한 채 눌렀으면(연료통 내려놓기 등) 그 누름은 끝까지 아무 대상에도 가지 않는다.
            _winner = taken ? null : Choose(_last);
        }

        internal static InteractOffer Choose(List<InteractOffer> offers)
        {
            float front = float.MaxValue;
            foreach (var offer in offers) front = Mathf.Min(front, offer.Angle);
            InteractOffer best = null;
            foreach (var offer in offers)
            {
                if (offer.Angle > front + TieAngle) continue;
                if (best == null || Before(offer, best)) best = offer;
            }
            return best;
        }

        private static bool Before(InteractOffer a, InteractOffer b)
        {
            if (a.Kind != b.Kind) return a.Kind < b.Kind;
            if (a.First != b.First) return a.First;
            return a.Distance < b.Distance;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void Reset()
        {
            _now.Clear();
            _last.Clear();
            _winner = null;
            _frame = -1;
            _wasDown = false;
        }
    }
}

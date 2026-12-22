using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 한 기능이 E를 받고 싶은 대상 하나. E로 할 일이 있는 동안 매 프레임 <see cref="Show"/>를 부르고,
    /// <see cref="Wins"/>일 때만 E를 쓰고 안내 문구와 테두리를 그린다. 고르는 일은 <see cref="InteractArbiter"/>가 한다.
    /// </summary>
    public sealed class InteractOffer
    {
        public InteractKind Kind { get; }

        /// <summary>같은 종류끼리 겹치면 먼저 고른다(모닥불: 손에 든 것을 넣는 E가 창을 여는 E보다 먼저).</summary>
        public bool First { get; }

        /// <summary>몸이 보는 방향과 대상 방향 사이의 각(도).</summary>
        public float Angle { get; private set; }

        /// <summary>대상까지 수평 거리(m).</summary>
        public float Distance { get; private set; }

        public InteractOffer(InteractKind kind, bool first = false)
        {
            Kind = kind;
            First = first;
        }

        /// <summary>지금 E가 이 대상 몫인지. 업음·사다리·창처럼 상태가 E를 차지하고 있으면 false.</summary>
        public bool Wins => InteractArbiter.Winner == this;

        public void Show(Vector3 target) => Show(InteractFacing.AngleTo(target), InteractFacing.DistanceTo(target));

        public void Show(float angle, float distance)
        {
            // 값을 바꾸기 전에 지난 프레임 후보로 승자를 먼저 정해야 한다.
            InteractArbiter.Refresh();
            Angle = angle;
            Distance = distance;
            InteractArbiter.Add(this);
        }
    }
}

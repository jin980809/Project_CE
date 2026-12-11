using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 도구(도끼·곡괭이·삽) 좌클릭을 짧게·길게로 가른다(12-11, 마인크래프트처럼).
    /// 작업 대상(나무·바위·팔 땅) 앞에서 누르면 <see cref="PlayerFocus.ToolHoldSeconds"/>만큼 기다렸다가
    /// 그때까지 누르고 있으면 작업(<see cref="Step"/>가 true), 그 전에 떼면 공격을 사냥 쪽에 알린다(<see cref="PlayerFocus.RequestToolTap"/>).
    /// 대상이 없으면 아무것도 하지 않아 사냥 쪽이 누른 순간 바로 휘두른다. 채집·삽 기능이 하나씩 들고 매 프레임 부른다.
    /// </summary>
    public sealed class ToolPress
    {
        float _since = -1f;

        /// <summary>대상 앞에서 누른 채 짧게·길게를 기다리는 중.</summary>
        public bool Pending => _since >= 0f;

        /// <summary>
        /// targeted: 지금 들고 있는 도구로 작업할 대상을 가리키는지. pressed: 이번 프레임에 눌렀는지. held: 누르고 있는지.
        /// 작업을 시작할 때가 되면 true(한 번만).
        /// </summary>
        public bool Step(bool targeted, bool pressed, bool held)
        {
            if (Pending)
            {
                if (!held)
                {
                    _since = -1f;
                    PlayerFocus.RequestToolTap();
                    return false;
                }
                // 누르는 사이 대상에서 눈을 돌렸으면 작업하지 않고, 뗄 때 공격한다.
                if (!targeted) return false;
                if (Time.time - _since < PlayerFocus.ToolHoldSeconds) return false;
                _since = -1f;
                return true;
            }
            if (pressed && targeted) _since = Time.time;
            return false;
        }

        /// <summary>기다리던 것을 버린다(도구를 바꿨거나 기능이 꺼질 때).</summary>
        public void Cancel() => _since = -1f;
    }
}

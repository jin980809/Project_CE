using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 선착장에서 모두가 함께 쓰는 것(12-29 사용자): 세운 사다리, 단체 목표 두 개, 기념품점 돈. 방장 PC에 하나만 있고,
    /// 참가자는 <see cref="Ask"/>로 부탁한 뒤 결과(<see cref="For"/>)를 받는다. 주운 재료와 만들어 든 사다리는 각자 것이다.
    /// </summary>
    public sealed class DockTeam
    {
        // 두 사다리가 겹치지 않는 간격(m). 연습 화면(DockPractice.LadderClearance)과 같다.
        private const float Clearance = 1.5f;
        // 사다리로 선착장을 덮지 못하게. 상태 전체를 한 번에 보내므로 메시지도 작게 유지된다.
        private const int MaxLadders = 12;
        // 선착장 지형 밖의 값은 잘못된 것으로 본다.
        private const float Far = 500f;

        private readonly List<DockTeamLadder> _ladders = new List<DockTeamLadder>();
        private readonly Dictionary<int, int> _returned = new Dictionary<int, int>();
        private readonly SouvenirPurse _purse = new SouvenirPurse();
        private bool _made, _top;
        private int _nextId;

        /// <summary>who의 부탁을 들어준다. 모두에게 다시 알려야 하면 true.</summary>
        public bool Ask(int who, DockAsk what, int number, LadderAnchor at)
        {
            switch (what)
            {
                case DockAsk.Made:
                    if (_made) return false;
                    return _made = true;
                case DockAsk.Top:
                    if (_top) return false;
                    return _top = true;
                case DockAsk.Place:
                    if (Fits(at)) _ladders.Add(new DockTeamLadder(++_nextId, at));
                    else GiveBack(who);
                    return true;
                case DockAsk.Reclaim:
                    int index = _ladders.FindIndex(l => l.Id == number);
                    if (index < 0) return false;
                    _ladders.RemoveAt(index);
                    GiveBack(who);
                    return true;
                case DockAsk.Buy:
                    return _purse.Buy(who, number);
                default:
                    return false;
            }
        }

        /// <summary>나간 사람. 산 것은 물러 돈을 돌려놓고, 세운 사다리와 목표는 남긴다.</summary>
        public bool Leave(int who)
        {
            _returned.Remove(who);
            return _purse.Leave(who);
        }

        public DockTeamView For(int who) =>
            new DockTeamView(true, _ladders.ToArray(), _made, _top, _purse.Money, _purse.Of(who).ToArray(), _returned.TryGetValue(who, out int n) ? n : 0);

        private void GiveBack(int who) => _returned[who] = (_returned.TryGetValue(who, out int n) ? n : 0) + 1;

        private bool Fits(LadderAnchor at)
        {
            float rise = at.Top.y - at.Foot.y;
            // 다른 PC가 보낸 값이라 숫자가 아닌 것(NaN)도 여기서 걸러진다.
            if (!Sane(at.Foot) || !Sane(at.Top) || !Sane(at.Landing) || !(at.Front.sqrMagnitude < 4f) || !(rise >= LadderAnchor.MinRise && rise <= LadderAnchor.MaxRise)) return false;
            if (_ladders.Count >= MaxLadders) return false;
            foreach (var ladder in _ladders)
            {
                var gap = ladder.At.Foot - at.Foot;
                if (Mathf.Abs(gap.y) < 1.5f && gap.x * gap.x + gap.z * gap.z < Clearance * Clearance) return false;
            }

            return true;
        }

        private static bool Sane(Vector3 v) => Mathf.Abs(v.x) < Far && Mathf.Abs(v.y) < Far && Mathf.Abs(v.z) < Far;
    }
}

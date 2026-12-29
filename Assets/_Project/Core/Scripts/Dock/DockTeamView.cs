using System;
using System.Collections.Generic;

namespace ProjectCE.Core
{
    /// <summary>한 사람에게 보이는 선착장의 공동 상태. 바뀔 때마다 새로 만들어지므로, 같은 객체면 바뀐 것이 없다.</summary>
    public sealed class DockTeamView
    {
        /// <summary>방장에게서 아직 못 받았을 때.</summary>
        public static readonly DockTeamView Unknown = new DockTeamView(false, Array.Empty<DockTeamLadder>(), false, false, SouvenirShop.StartMoney, Array.Empty<ResourceType>(), 0);

        public readonly bool Known;
        public readonly IReadOnlyList<DockTeamLadder> Ladders;

        /// <summary>단체 목표: 누군가 사다리를 만들었다 / 누군가 절벽 꼭대기에 올랐다.</summary>
        public readonly bool Made, Top;

        /// <summary>기념품점에서 함께 쓰는 남은 돈.</summary>
        public readonly int Money;

        /// <summary>내가 산 것.</summary>
        public readonly IReadOnlyList<ResourceType> Bought;

        /// <summary>
        /// 지금까지 내 손에 돌아온 사다리 수(챙긴 것 + 세우지 못해 돌려받은 것). 늘어난 만큼 손에 든다.
        /// 둘이 같은 사다리를 동시에 챙겨도 방장이 한 사람만 늘려서 하나가 둘이 되지 않는다.
        /// </summary>
        public readonly int Returned;

        public DockTeamView(bool known, IReadOnlyList<DockTeamLadder> ladders, bool made, bool top, int money, IReadOnlyList<ResourceType> bought, int returned)
        {
            Known = known;
            Ladders = ladders;
            Made = made;
            Top = top;
            Money = money;
            Bought = bought;
            Returned = returned;
        }
    }
}

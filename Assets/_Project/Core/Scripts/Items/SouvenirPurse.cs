using System;
using System.Collections.Generic;

namespace ProjectCE.Core
{
    /// <summary>
    /// 방장이 들고 있는 기념품점 장부: 모두가 함께 쓰는 돈과, 누가 무엇을 샀는지. 산 물건은 산 사람 것이다.
    /// 돈은 인원과 상관없이 방마다 <see cref="SouvenirShop.StartMoney"/> 하나다.
    /// </summary>
    public sealed class SouvenirPurse
    {
        private readonly Dictionary<int, List<ResourceType>> _bought = new Dictionary<int, List<ResourceType>>();

        public int Money { get; private set; } = SouvenirShop.StartMoney;

        public IReadOnlyList<ResourceType> Of(int who) => _bought.TryGetValue(who, out var list) ? list : (IReadOnlyList<ResourceType>)Array.Empty<ResourceType>();

        /// <summary>그 사람이 ware번째 물건을 산다. 살 수 없으면 false.</summary>
        public bool Buy(int who, int ware)
        {
            if (ware < 0 || ware >= SouvenirShop.Wares.Count) return false;
            var pick = SouvenirShop.Wares[ware];
            if (SouvenirShop.WhyNot(pick, Money, Of(who)) != null) return false;
            Money -= pick.Price;
            if (!_bought.TryGetValue(who, out var list)) _bought[who] = list = new List<ResourceType>();
            list.Add(pick.Item);
            return true;
        }

        /// <summary>출발 전에 나간 사람이 산 것을 물러 돈을 돌려놓는다. 바뀐 것이 있으면 true.</summary>
        public bool Leave(int who)
        {
            if (!_bought.TryGetValue(who, out var list)) return false;
            _bought.Remove(who);
            foreach (var item in list)
                foreach (var ware in SouvenirShop.Wares)
                    if (ware.Item == item) Money += ware.Price;
            return true;
        }
    }
}

using System;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 상한 음식(GDD 5-4). 날고기·작은 날고기·날생선은 밤이 지나 아침이 되면(<see cref="WorldMorning"/>) 같은 개수의 상한 음식이 된다.
    /// 구운 것·탄 것·열매·바나나·코코넛·물은 상하지 않고, 모닥불과 냄비에 올려 둔 것도 그대로다.
    ///
    /// 누가 바꾸나: 가방은 가진 사람 PC, 바닥과 보관 상자는 혼자면 그 자리에서·멀티면 방장이 바꿔 모두에게 알린다.
    /// 섬에서 나가 있는 사람의 가방은 돌아올 때 저장된 날짜를 보고 바꾼다(PlayerSaveSection).
    /// </summary>
    public static class Spoilage
    {
        public static bool Spoils(ResourceType type) =>
            type == ResourceType.Meat || type == ResourceType.SmallMeat || type == ResourceType.Fish;

        /// <summary>아침이 되면 바뀌는 것. 상하지 않으면 그대로.</summary>
        public static ResourceType After(ResourceType type) => Spoils(type) ? ResourceType.SpoiledFood : type;

        /// <summary>내 가방에서 이만큼 상했다(안내용).</summary>
        public static event Action<int> InMyBag;

        public static void TellMine(int count)
        {
            if (count > 0) InMyBag?.Invoke(count);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => InMyBag = null;
    }
}

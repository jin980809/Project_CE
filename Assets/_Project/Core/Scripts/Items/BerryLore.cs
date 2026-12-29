using System;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 독 열매를 알아봤는지(GDD 9장): 섬에서 누가 먹고 중독되기 전까지는 이름이 그냥 "열매"로 보이고, 한 명이 중독되면 모두에게 독 열매로 바뀐다.
    /// 값은 <see cref="GimmickStates"/>에 두어 저장·늦은 입장·아침 되감기가 함께 맞춰진다.
    /// </summary>
    public static class BerryLore
    {
        private const string Key = "berry.poisonKnown";

        /// <summary>참가자: 방장에게 "내가 독 열매에 중독됐다"고 알린다. 로컬 멀티가 넣는다.</summary>
        public static Action Ask;

        public static bool Known => GimmickStates.Get(Key) != 0;

        /// <summary>이 PC의 사람이 독 열매를 먹고 중독됐다.</summary>
        public static void Learn()
        {
            if (Known) return;
            if (GimmickStates.Authority) GimmickStates.Set(Key, 1);
            else Ask?.Invoke();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Ask = null;
    }
}

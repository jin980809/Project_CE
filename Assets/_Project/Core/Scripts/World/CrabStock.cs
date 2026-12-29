using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 해안의 게 자리마다 언제 잡혔는지(GDD 6-3: 잡힌 게는 인게임 2일이 지나면 다시 채워진다). 게는 PC마다 따로 움직이지만
    /// 잡힌 자리는 <see cref="GimmickStates"/>에 두어 모두에게 같고, 저장·늦은 입장·아침 되감기도 함께 맞춰진다.
    /// </summary>
    public static class CrabStock
    {
        public const int MaxSlots = 10;
        private const string CountKey = "crab.count", SlotKey = "crab.taken";
        // 방장에게 알린 답(값)이 돌아오기 전에 같은 자리에 다시 나오지 않게 잠깐 기억하는 시간(초).
        private const float PendingSeconds = 5f;
        private static readonly Dictionary<int, float> Pending = new Dictionary<int, float>();

        /// <summary>참가자: 방장에게 "이 자리 게를 잡았다"고 알린다. 로컬 멀티가 넣는다.</summary>
        public static Action<int> Ask;

        /// <summary>섬 전체 게 수(방장이 인원에 맞춰 정함).</summary>
        public static int Count
        {
            get => GimmickStates.Get(CountKey);
            set => GimmickStates.Set(CountKey, Mathf.Clamp(value, 0, MaxSlots));
        }

        /// <summary>이 자리에 지금 게가 있어야 하는지.</summary>
        public static bool Available(int slot)
        {
            if (Pending.TryGetValue(slot, out float until) && Time.realtimeSinceStartup < until) return false;
            // 저장 값은 잡힌 날 + 1(0은 안 잡힘).
            int taken = GimmickStates.Get(SlotKey + slot);
            return taken == 0 || WorldClock.Day >= taken - 1 + (Tables.Config.CrabRespawnDays ?? 2);
        }

        /// <summary>이 PC의 사람이 이 자리 게를 잡았다(방장은 참가자가 알렸을 때도 부른다).</summary>
        public static void Take(int slot)
        {
            if (slot < 0 || slot >= MaxSlots || !Available(slot)) return;
            if (GimmickStates.Authority)
            {
                GimmickStates.Set(SlotKey + slot, WorldClock.Day + 1);
                return;
            }
            Pending[slot] = Time.realtimeSinceStartup + PendingSeconds;
            Ask?.Invoke(slot);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Pending.Clear();
            Ask = null;
        }
    }
}

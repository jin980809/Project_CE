using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 연료통 기믹(GDD 4-1)의 상태 값: 박치기 바위를 들이받은 횟수, 둥지가 떨어졌는지, 늑대 우두머리를 잡았는지 같은 것.
    /// 동물은 방장 PC에서만 움직이므로 기믹 결과(확률 포함)는 방장(혼자면 나)이 <see cref="Set"/>으로 정하고,
    /// 로컬 멀티(LocalMulti)가 <see cref="Send"/>로 모두에게 보내 각 PC가 <see cref="Apply"/>한다. 저장도 이 값을 그대로 담는다.
    /// 기능끼리 직접 참조하지 않으려고 Core에 둔다. 키는 "기믹.값" 모양 문자열이고, 없는 키는 0이다.
    /// </summary>
    public static class GimmickStates
    {
        private static readonly Dictionary<string, int> Values = new Dictionary<string, int>();

        /// <summary>값이 바뀌었다(키, 새 값, 지금 일어난 일인지). 저장본·늦게 들어온 사람·아침 되감기로 맞출 때는 live가 false라 연출 없이 결과만 맞춘다.</summary>
        public static event Action<string, int, bool> Changed;

        /// <summary>이 PC가 기믹 결과를 정하는지. 로컬 멀티가 넣는다(참가자면 false). 없으면 혼자 플레이로 보고 true.</summary>
        public static Func<bool> IsAuthority;

        /// <summary>방장: 정한 값을 참가자 모두에게 보낸다. 로컬 멀티가 넣는다.</summary>
        public static Action<string, int> Send;

        public static bool Authority => IsAuthority == null || IsAuthority();

        public static IReadOnlyDictionary<string, int> All => Values;

        public static int Get(string key) => Values.TryGetValue(key, out int value) ? value : 0;

        /// <summary>방장(혼자면 나): 값을 정하고 모두에게 알린다. 참가자가 부르면 아무것도 하지 않는다.</summary>
        public static void Set(string key, int value)
        {
            if (!Authority || Get(key) == value) return;
            Store(key, value, true);
            Send?.Invoke(key, value);
        }

        /// <summary>참가자: 방장이 정한 값을 받는다.</summary>
        public static void Apply(string key, int value, bool live)
        {
            if (Get(key) == value) return;
            Store(key, value, live);
        }

        /// <summary>
        /// 저장본·아침 되감기: 값을 통째로 바꾼다. 저장본에 없는 키는 0으로 돌린다(되감기 전에 떨어진 둥지가 다시 걸림 등).
        /// 방장이면 참가자에게도 다시 보낸다.
        /// </summary>
        public static void Replace(IReadOnlyDictionary<string, int> saved)
        {
            var keys = new List<string>(Values.Keys);
            if (saved != null) keys.AddRange(saved.Keys);
            foreach (var key in keys)
            {
                int value = saved != null && saved.TryGetValue(key, out int v) ? v : 0;
                if (Get(key) == value) continue;
                Store(key, value, false);
                if (Authority) Send?.Invoke(key, value);
            }
        }

        /// <summary>새 섬을 만들기 시작할 때 지난 섬의 값을 지운다(알리지 않음).</summary>
        public static void Clear() => Values.Clear();

        private static void Store(string key, int value, bool live)
        {
            if (value == 0) Values.Remove(key);
            else Values[key] = value;
            Changed?.Invoke(key, value, live);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Values.Clear();
            Changed = null;
            IsAuthority = null;
            Send = null;
        }
    }
}

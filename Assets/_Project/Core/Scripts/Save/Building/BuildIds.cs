using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 저장용 건축물 번호. 섬 하나 안에서 겹치지 않는 1 이상의 수.
    /// 저장 파일에서 "이 벽은 저 바닥 위에 있다"(on)를 적을 때 쓴다. 저장 칸(기능)이 달라도 같은 번호 공간을 쓰므로
    /// 나중에 장식(다른 기능)이 벽(Construction)을 가리킬 수 있다.
    ///
    /// 멀티 번호(NetId)와 다르다: NetId는 접속마다 새로 붙지만, 이 번호는 저장본에 남아 되살릴 때 그대로 다시 붙는다.
    /// 번호는 저장할 때 처음 붙는다(<see cref="Of"/>). 되살릴 때는 저장된 번호를 <see cref="Set"/>으로 다시 붙인다.
    /// </summary>
    public static class BuildIds
    {
        private static readonly Dictionary<object, long> IdOf = new Dictionary<object, long>();
        private static readonly Dictionary<long, object> ById = new Dictionary<long, object>();
        private static long _next = 1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnLoad() => Clear();

        /// <summary>테스트·씬 정리용.</summary>
        public static void Clear()
        {
            IdOf.Clear();
            ById.Clear();
            _next = 1;
        }

        /// <summary>그 건축물의 번호. 없으면 새로 붙인다.</summary>
        public static long Of(object thing)
        {
            if (thing == null) return 0;
            if (IdOf.TryGetValue(thing, out long id)) return id;
            Prune();
            id = _next++;
            IdOf[thing] = id;
            ById[id] = thing;
            return id;
        }

        /// <summary>되살린 건축물에 저장된 번호를 다시 붙인다. 같은 번호를 가진 옛 건축물(치우는 중)은 밀려난다.</summary>
        public static void Set(object thing, long id)
        {
            if (thing == null || id <= 0) return;
            if (ById.TryGetValue(id, out var old) && !ReferenceEquals(old, thing)) IdOf.Remove(old);
            if (IdOf.TryGetValue(thing, out long previous)) ById.Remove(previous);
            IdOf[thing] = id;
            ById[id] = thing;
            if (id >= _next) _next = id + 1;
        }

        /// <summary>번호로 건축물 찾기. 없거나 이미 부서졌으면 null.</summary>
        public static T Find<T>(long id) where T : class
        {
            if (id <= 0 || !ById.TryGetValue(id, out var thing)) return null;
            if (thing is Object unityObject && unityObject == null) return null;
            return thing as T;
        }

        // 부서진 건축물의 번호를 지운다(번호표가 끝없이 늘지 않게). 새 번호를 붙일 때만 본다.
        private static void Prune()
        {
            List<object> dead = null;
            foreach (var thing in IdOf.Keys)
                if (thing is Object unityObject && unityObject == null)
                    (dead ??= new List<object>()).Add(thing);
            if (dead == null) return;
            foreach (var thing in dead)
            {
                ById.Remove(IdOf[thing]);
                IdOf.Remove(thing);
            }
        }
    }
}

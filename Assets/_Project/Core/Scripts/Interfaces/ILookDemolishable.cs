using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 충돌체가 없어 조준선에 맞지 않는 회수 대상(모닥불). 건설 쪽이 LookBounds로 조준했는지 본다.
    /// 모닥불에 충돌체를 붙이면 짐승 길·화살·놓기 검사가 모두 달라지므로 이렇게 따로 찾는다.
    /// </summary>
    public interface ILookDemolishable : IDemolishable
    {
        /// <summary>조준선이 지나가면 노린 것으로 볼 상자(월드 기준).</summary>
        Bounds LookBounds { get; }
    }

    /// <summary>지금 섬에 있는 ILookDemolishable. 켜질 때 넣고 꺼질 때 뺀다.</summary>
    public static class LookDemolishables
    {
        private static readonly List<ILookDemolishable> Placed = new List<ILookDemolishable>();

        public static IReadOnlyList<ILookDemolishable> All => Placed;

        public static void Add(ILookDemolishable target)
        {
            if (!Placed.Contains(target)) Placed.Add(target);
        }

        public static void Remove(ILookDemolishable target) => Placed.Remove(target);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Placed.Clear();
    }
}

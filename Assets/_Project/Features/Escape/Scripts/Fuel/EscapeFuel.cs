using System;
using UnityEngine;

namespace ProjectCE.Features.Escape
{
    /// <summary>
    /// 비행기에 넣은 연료 합계와 연료통 부탁의 창구(G-01 연료통, 기장 급유).
    /// 내 생존자(<see cref="FuelCarrier"/>)는 Request로 부탁만 한다. 혼자면 바로 적용하고, 멀티면 <see cref="Net"/>이 방장에게 보내
    /// 방장이 판정한 결과를 모든 PC가 Apply로 적용한다. 그래서 이 기능은 네트워크를 모른다.
    /// 저장은 아직 하지 않는다(12-09 결정: 섬을 다시 열면 0L부터).
    /// </summary>
    public static class EscapeFuel
    {
        /// <summary>비행기에 넣은 연료(L).</summary>
        public static float Liters { get; private set; }

        public static float Goal => EscapeTuning.Current.Goal;
        public static float Max => EscapeTuning.Current.Max;
        public static bool Ready => Liters >= Goal - .001f;
        public static bool Full => Liters >= Max - .001f;

        /// <summary>내 자리 번호. 혼자면 0, 멀티면 LocalMulti가 정한다.</summary>
        public static int LocalSlot { get; set; }

        /// <summary>멀티일 때만 있음(LocalMulti가 넣음).</summary>
        public static IEscapeFuelNet Net { get; set; }

        /// <summary>누가 기장에게 연료를 부었다(넣은 양, 새 합계, 부은 사람 자리). 모든 PC에서 불린다.</summary>
        public static event Action<float, float, int> Poured;

        public static FuelCan Find(int index)
        {
            foreach (var can in FuelCan.All)
                if (can != null && can.Index == index) return can;
            return null;
        }

        /// <summary>내가 들고 있는 통(없으면 null).</summary>
        public static FuelCan CarriedByMe()
        {
            foreach (var can in FuelCan.All)
                if (can != null && can.State == FuelCanState.Carried && can.CarrierSlot == LocalSlot) return can;
            return null;
        }

        /// <summary>새 섬을 열었을 때.</summary>
        internal static void ResetIsland() => Liters = 0f;

        // ---- 부탁 (내 생존자) ----

        public static void RequestPickUp(FuelCan can)
        {
            if (can == null || can.State != FuelCanState.Resting) return;
            if (Net != null) Net.RequestPickUp(can.Index);
            else ApplyPickUp(can.Index, LocalSlot);
        }

        public static void RequestPutDown(FuelCan can, Vector3 ground, float yaw)
        {
            if (can == null || can.State != FuelCanState.Carried) return;
            if (Net != null) Net.RequestPutDown(can.Index, ground, yaw);
            else ApplyRest(can.Index, ground, yaw);
        }

        public static void RequestPour(FuelCan can)
        {
            if (can == null || can.State != FuelCanState.Carried || Full) return;
            if (Net != null) Net.RequestPour(can.Index);
            else ApplyPour(can.Index, LitersAfterPour(can), LocalSlot);
        }

        /// <summary>이 통을 부으면 될 합계(최대를 넘지 않음). 방장 판정에서도 쓴다.</summary>
        public static float LitersAfterPour(FuelCan can) => Mathf.Min(Max, Liters + (can != null ? can.Liters : 0f));

        // ---- 적용 (혼자면 바로, 멀티면 방장 판정 뒤 모든 PC) ----

        public static void ApplyPickUp(int index, int slot) => Find(index)?.SetCarried(slot);

        public static void ApplyRest(int index, Vector3 ground, float yaw) => Find(index)?.SetResting(ground, yaw);

        public static void ApplyPour(int index, float liters, int slot)
        {
            var can = Find(index);
            if (can != null) can.SetUsed();
            float added = Mathf.Max(0f, liters - Liters);
            Liters = liters;
            Poured?.Invoke(added, liters, slot);
        }

        /// <summary>늦게 들어온 사람: 이미 쓰인 통을 기장 대사 없이 없앤다.</summary>
        public static void ApplyUsedSilently(int index) => Find(index)?.SetUsed();

        /// <summary>늦게 들어온 사람이 방장의 합계를 받을 때.</summary>
        public static void ApplyLiters(float liters) => Liters = liters;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Liters = 0f;
            LocalSlot = 0;
            Net = null;
            Poured = null;
        }
    }
}

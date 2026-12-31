using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Farming
{
    /// <summary>
    /// 밭·들작물·먹이통 하나의 상태. 방장이 정하고 바뀔 때마다 통째로 모두에게 보낸다.
    /// 자란 정도는 매번 보내지 않고, 마지막으로 셈한 값과 시각(섬 날수)만 두어 PC마다 같은 식으로 구한다.
    /// </summary>
    public struct FarmState
    {
        public long Id;
        public FarmKind Kind;
        public Vector3 Position;
        public float Yaw;
        /// <summary>밭·들작물에 심긴 작물. 비었으면 null.</summary>
        public ResourceType? Item;
        /// <summary>Since까지 자란 정도(0~1).</summary>
        public float Grown;
        /// <summary>Grown을 마지막으로 셈한 때와 땅이 마르는 때(Livestock.WorldDays).</summary>
        public float Since, WetUntil;
        /// <summary>정제수를 주어 빨리 자라는 중.</summary>
        public bool Pure;
        /// <summary>먹이통에 든 먹이 수.</summary>
        public int Count;

        public bool Wet(float now) => now < WetUntil;

        /// <summary>지금까지 자란 정도(0~1). 땅이 마른 동안은 멈춘다.</summary>
        public float GrownAt(float now)
        {
            if (!Item.HasValue) return 0;
            if (Kind == FarmKind.WildCrop) return 1;
            float wet = Mathf.Max(0, Mathf.Min(now, WetUntil) - Since);
            float grown = Grown + wet / Crops.GrowDays(Item.Value) * (Pure ? Crops.PureWaterRate : 1);
            // 하루 자라는 당근은 물이 마르는 때와 다 자라는 때가 같아서, 소수 오차로 99.9%에 멈추지 않게 한다.
            return grown > .998f ? 1 : grown;
        }

        /// <summary>물·작물이 바뀌기 전에 지금까지 자란 만큼을 적어 둔다.</summary>
        public void Settle(float now)
        {
            Grown = GrownAt(now);
            Since = now;
        }
    }
}

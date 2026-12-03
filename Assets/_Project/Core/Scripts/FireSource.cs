using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 연료를 먹고 빛을 내는 불 하나(모닥불·횃불). 연료 계산과 "어디에 빛이 있나"를 한곳에 모읍니다.
    /// - 연료(초)는 켜져 있는 동안 줄고, 다 떨어지면 꺼집니다. 본진 모닥불처럼 KeepsEmber면 작은 불씨로 남습니다(기획서 5-3).
    /// - 연료가 WarnSeconds 아래로 내려가면 Strength가 줄어 불꽃·빛이 점점 작아집니다(꺼지기 전 경고 연출).
    /// - 모든 불은 All에 등록되어, 가방 창(장작 넣기)이나 나중의 밤 생물(빛 안에서는 안 생김)이 기능을 몰라도 찾을 수 있습니다.
    /// 화면에 그리는 것(불꽃 크기·Light)은 불을 가진 쪽이 Strength·Radius를 읽어 합니다.
    /// </summary>
    public sealed class FireSource
    {
        private static readonly List<FireSource> Fires = new List<FireSource>();

        public static IReadOnlyList<FireSource> All => Fires;

        /// <summary>장작(나무) 1개가 타는 시간(초). 기획서 예시 "나무조각 1개 = 2분".</summary>
        public const float WoodSeconds = 120;

        public string Name { get; }
        public Vector3 Position { get; set; }
        public float Fuel { get; private set; }
        public float MaxFuel { get; }
        /// <summary>연료가 넉넉할 때의 빛 반경(m).</summary>
        public float LightRadius { get; set; }
        /// <summary>연료가 이 아래로 내려가면 불이 약해지기 시작한다(초).</summary>
        public float WarnSeconds { get; }
        /// <summary>장작을 넣을 수 있는지(모닥불). 횃불은 넣지 않는다.</summary>
        public bool Feedable { get; }
        /// <summary>연료가 떨어져도 작은 불씨로 남는지(본진 모닥불).</summary>
        public bool KeepsEmber { get; }
        /// <summary>꺼지면 안 타고, 켜면 연료를 먹는다(횃불을 넣어 두면 꺼짐).</summary>
        public bool Enabled { get; set; } = true;

        public bool Burning => Enabled && Fuel > 0;
        public bool Lit => Burning || (Enabled && KeepsEmber);

        /// <summary>불의 세기 0~1. 불꽃 크기와 빛 세기에 씁니다. 불씨는 .2, 꺼지면 0.</summary>
        public float Strength
        {
            get
            {
                if (!Enabled) return 0;
                if (Fuel <= 0) return KeepsEmber ? EmberStrength : 0;
                return Mathf.Lerp(.3f, 1, Mathf.Clamp01(Fuel / WarnSeconds));
            }
        }

        private const float EmberStrength = .2f;

        /// <summary>지금 빛이 닿는 반경(m). 불이 약해지면 같이 줄어든다.</summary>
        public float Radius => LightRadius * Strength;

        public FireSource(string name, float fuel, float maxFuel, float lightRadius, float warnSeconds, bool feedable, bool keepsEmber)
        {
            Name = name;
            MaxFuel = maxFuel;
            Fuel = Mathf.Min(fuel, maxFuel);
            LightRadius = lightRadius;
            WarnSeconds = Mathf.Max(1, warnSeconds);
            Feedable = feedable;
            KeepsEmber = keepsEmber;
        }

        public void Register()
        {
            if (!Fires.Contains(this)) Fires.Add(this);
        }

        public void Unregister() => Fires.Remove(this);

        /// <summary>연료를 태운다. 다 탄 순간 true(꺼짐 알림용).</summary>
        public bool Tick(float dt)
        {
            if (!Burning) return false;
            Fuel = Mathf.Max(0, Fuel - dt);
            return Fuel <= 0;
        }

        public void SetFuel(float seconds) => Fuel = Mathf.Clamp(seconds, 0, MaxFuel);

        /// <summary>장작을 넣을 수 있는 개수(가득 차면 0).</summary>
        public int WoodSpace => Feedable ? Mathf.FloorToInt((MaxFuel - Fuel) / WoodSeconds + .001f) : 0;

        /// <summary>장작 count개를 넣는다. 실제로 넣은 개수를 돌려준다.</summary>
        public int AddWood(int count)
        {
            int put = Mathf.Min(count, WoodSpace);
            if (put > 0) Fuel = Mathf.Min(MaxFuel, Fuel + put * WoodSeconds);
            return put;
        }

        /// <summary>position에서 reach 안의 가장 가까운, 장작을 넣을 수 있는 불.</summary>
        public static FireSource NearestFeedable(Vector3 position, float reach)
        {
            FireSource best = null;
            float bestGap = reach * reach;
            foreach (var fire in Fires)
            {
                if (!fire.Feedable) continue;
                var gap = fire.Position - position;
                if (Mathf.Abs(gap.y) > 2) continue;
                gap.y = 0;
                if (gap.sqrMagnitude > bestGap) continue;
                bestGap = gap.sqrMagnitude;
                best = fire;
            }
            return best;
        }

        /// <summary>position이 켜진 불의 빛 반경 안에 있는지(밤 생물이 생기지 않는 곳, 기획서 5-3).</summary>
        public static bool InLight(Vector3 position)
        {
            foreach (var fire in Fires)
            {
                if (!fire.Lit) continue;
                var gap = fire.Position - position;
                gap.y = 0;
                float r = fire.Radius;
                if (gap.sqrMagnitude <= r * r) return true;
            }
            return false;
        }

        /// <summary>"1분 40초" 같은 남은 연료 표시.</summary>
        public static string Duration(float seconds)
        {
            int s = Mathf.CeilToInt(seconds);
            return s >= 60 ? s / 60 + "분" + (s % 60 > 0 ? " " + s % 60 + "초" : "") : s + "초";
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry() => Fires.Clear();
    }
}

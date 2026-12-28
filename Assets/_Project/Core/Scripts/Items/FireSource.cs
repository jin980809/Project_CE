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
        /// <summary>상한 음식 1개가 타는 시간(초, GDD 5-4).</summary>
        public const float SpoiledSeconds = 30;

        /// <summary>땔감 1개가 타는 시간(초). 땔감이 아니면 0.</summary>
        public static float SecondsOf(ResourceType type) =>
            type == ResourceType.Wood ? WoodSeconds : type == ResourceType.SpoiledFood ? SpoiledSeconds : 0;

        public static bool IsFuel(ResourceType type) => SecondsOf(type) > 0;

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

        /// <summary>쉼터 밖에서 폭풍우를 맞는 중(FireWeather). 곧 꺼지고, 그동안 장작을 넣을 수 없다.</summary>
        public bool Battered { get; set; }
        /// <summary>비바람에 약해진 정도(1이면 그대로). 불꽃과 빛만 줄고 연료는 그대로다.</summary>
        public float Dimming { get; set; } = 1f;

        public bool Burning => Enabled && Fuel > 0;
        public bool Lit => Burning || (Enabled && KeepsEmber);

        /// <summary>불의 세기 0~1. 불꽃 크기와 빛 세기에 씁니다. 불씨는 .2, 꺼지면 0.</summary>
        public float Strength
        {
            get
            {
                if (!Enabled) return 0;
                if (Fuel <= 0) return KeepsEmber ? EmberStrength : 0;
                return Mathf.Lerp(.3f, 1, Mathf.Clamp01(Fuel / WarnSeconds)) * Dimming;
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

        // 폭풍우에 꺼지는 빠르기. 남은 연료에 비례하는 몫과 일정한 몫이 있어, 가득 찬 불(20분)은 20초쯤, 갓 피운 불(3분)은 13초쯤에 꺼진다.
        private const float BatterSeconds = 4f, BatterFuel = 2f;

        /// <summary>
        /// 폭풍우에 불이 꺼져 간다. 다 꺼진 순간 true. 연료만으로 정해지므로, 연료를 방장이 맞춰 주는 멀티에서도 PC마다 어긋나지 않는다.
        /// </summary>
        public bool Batter(float dt) => Tick(dt * (Fuel / BatterSeconds + BatterFuel));

        public void SetFuel(float seconds) => Fuel = Mathf.Clamp(seconds, 0, MaxFuel);

        /// <summary>장작을 넣을 수 있는 개수(가득 차거나 폭풍우를 맞는 중이면 0).</summary>
        public int WoodSpace => SpaceFor(ResourceType.Wood);

        /// <summary>이 땔감을 넣을 수 있는 개수. 땔감이 아니면 0.</summary>
        public int SpaceFor(ResourceType type)
        {
            float each = SecondsOf(type);
            return each > 0 && Feedable && !Battered ? Mathf.FloorToInt((MaxFuel - Fuel) / each + .001f) : 0;
        }

        /// <summary>넣을 자리가 없는 까닭.</summary>
        public string FullText => Battered ? "폭풍우 때문에 불이 안 붙어요. 쉼터(지붕과 벽 3면) 안에서만 피울 수 있어요" : "장작이 가득해요";

        /// <summary>장작 count개를 넣는다. 실제로 넣은 개수를 돌려준다.</summary>
        public int AddWood(int count) => Add(ResourceType.Wood, count);

        /// <summary>땔감(장작·상한 음식) count개를 넣는다. 실제로 넣은 개수를 돌려준다.</summary>
        public int Add(ResourceType type, int count)
        {
            int put = Mathf.Min(count, SpaceFor(type));
            if (put > 0) Fuel = Mathf.Min(MaxFuel, Fuel + put * SecondsOf(type));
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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry() => Fires.Clear();
    }
}

using ProjectCE.Core;
using ProjectCE.Features.Inventory;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 손에 드는 횃불(기획서 6장 장비 "들고 다니는 작은 빛", 12/3 결정: 1개 = 5분, 다 타면 사라짐).
    // - 퀵슬롯에서 횃불 칸을 들면 불을 붙인다(12-08, F 키 삭제). 다른 칸으로 바꿨다 다시 들면 타다 만 횃불을 이어서 쓴다(남은 시간 유지).
    //   가방의 횃불 1개는 다 탔을 때 줄어든다(IslandField).
    // - 들고 좌클릭하면 땅에 세운다(12-14, PlacedTorch). 남은 시간은 세우고 뽑아도 이어진다.
    // - 타는 동안 불꽃과 빛이 처음부터 끝까지 서서히 작아져, 남은 시간을 숫자 없이 눈으로 알 수 있다.
    // - 빛은 Core의 FireSource로 등록되어, 나중에 밤 생물이 "빛 안"을 확인할 때 모닥불과 같이 쓴다.
    public sealed class SurvivorTorch : System.IDisposable
    {
        // 시트 GlobalConfig TorchBurnTime·TorchLightRadius(x100).
        public static float BurnSeconds => (ProjectCE.Core.Tables.Config.TorchBurnTime ?? 30000) / 100f;
        public static float LightRadius => (ProjectCE.Core.Tables.Config.TorchLightRadius ?? 600) / 100f;
        // 12-18 사용자: 든 횃불·세운 횃불 모두 시간이 지나도 꺼지지 않는다. 연료를 늘 가득 채워 불꽃·빛도 줄지 않는다. 되돌리려면 false.
        public static readonly bool Endless = true;

        readonly Transform root, owner;
        readonly TorchVisual visual;
        readonly FireSource fire;
        readonly FireWeather weather = new FireWeather();
        Animator animator;

        public bool Held { get; private set; }
        // 들고 있고 불도 붙어 있는지. 쉼터 밖에서 폭풍우를 맞으면 들고 있어도 꺼진다(남은 시간은 그대로).
        public bool Lit => Held && fire.Enabled;
        // 폭풍우를 맞아 꺼져 가는 중인지.
        public bool Guttering => Lit && weather.Battered;
        // 타다 만 횃불이 남아 있으면 그 남은 시간(초). 0이면 새 횃불이 필요하다.
        public float Left => fire.Fuel;

        public SurvivorTorch(Transform parent, Material paint)
        {
            owner = parent;
            // 손의 자식으로 두지 않는다(가져온 뼈대가 100배 크기라서). 매 프레임 손 위치로 옮긴다.
            visual = new TorchVisual(parent, paint);
            root = visual.Root;
            fire = NewFire(0);
            fire.Enabled = false;
            fire.Register();
            root.gameObject.SetActive(false);
        }

        /// <summary>횃불의 불(5분, 장작을 넣지 않음). 든 것과 세운 것이 같은 값을 쓴다.</summary>
        internal static FireSource NewFire(float fuel) => new FireSource("횃불", fuel, BurnSeconds, LightRadius, BurnSeconds, false, false);

        // 든다. fresh면 새 횃불(5분)에 불을 붙이고, 아니면 타다 만 것을 다시 켠다.
        public void Light(bool fresh)
        {
            if (fresh) fire.SetFuel(BurnSeconds);
            fire.Enabled = !weather.TorchOut;
            Held = true;
            root.gameObject.SetActive(true);
        }

        // 넣는다(불이 꺼지고 남은 시간은 그대로).
        public void Stow()
        {
            fire.Enabled = false;
            Held = false;
            root.gameObject.SetActive(false);
        }

        // 타다 만 횃불도 잃는다(기절했거나 땅에 세움).
        public void Lose()
        {
            Stow();
            fire.SetFuel(0);
        }

        // 세워 둔 횃불을 뽑아 남은 시간을 이어 쓴다.
        public void SetLeft(float seconds) => fire.SetFuel(seconds);

        // 손 위치로 옮기고 태운다. 이번 프레임에 다 타서 꺼졌으면 true.
        public bool Tick(float dt, Vector3 hand, Vector3 forward)
        {
            if (!Held) return false;
            weather.Tick(dt, owner.position, PlacedTorch.RoofFrom, PlacedTorch.WallFrom, owner);
            fire.Enabled = !weather.TorchOut;
            fire.Dimming = weather.TorchStrength;
            if (Endless) fire.SetFuel(BurnSeconds);
            else if (fire.Tick(dt * weather.BurnRate))
            {
                Stow();
                return true;
            }
            if (animator == null) animator = owner.GetComponentInChildren<Animator>();
            // 손가락 뼈로 잰 주먹을 따라가 횃불 애니메이션에서도 손에 쥔 채로 움직인다(타는 쪽이 검지 쪽).
            // 손에서 위로 세우고 조금 앞으로 기울인다.
            root.SetPositionAndRotation(HandGrip.TryGet(animator, true, out var grip, out _) ? grip : hand,
                Quaternion.LookRotation(forward, Vector3.up) * Quaternion.Euler(12, 0, 0));
            fire.Position = root.position;
            visual.Animate(dt, fire);
            return false;
        }

        public void Dispose()
        {
            fire.Unregister();
            visual.Dispose();
        }
    }
}

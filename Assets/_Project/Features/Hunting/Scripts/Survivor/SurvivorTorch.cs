using ProjectCE.Core;
using ProjectCE.Features.Inventory;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 손에 드는 횃불(기획서 6장 장비 "들고 다니는 작은 빛", 12/3 결정: 1개 = 5분, 다 타면 사라짐).
    // - 퀵슬롯에서 횃불 칸을 들면 불을 붙인다(12-08, F 키 삭제).
    // - 남은 시간은 횃불마다 가방 칸의 내구도(초)에 있다(12-28 사용자). 들고 있거나 세워 둔 동안만 줄고, 다 닳으면 사라진다.
    //   내 손의 횃불은 IslandField가 내구도를 깎고 SetLeft로 맞춰 준다. 동료 손의 횃불(SurvivorGear)은 남은 시간을 몰라 Burn으로 어림한다.
    // - 들고 좌클릭하면 땅에 세운다(12-14, PlacedTorch). 남은 시간은 세우고 뽑아도 이어진다.
    // - 타는 동안 불꽃과 빛이 처음부터 끝까지 서서히 작아져, 남은 시간을 숫자 없이 눈으로 알 수 있다.
    // - 빛은 Core의 FireSource로 등록되어, 나중에 밤 생물이 "빛 안"을 확인할 때 모닥불과 같이 쓴다.
    public sealed class SurvivorTorch : System.IDisposable
    {
        // 시트 GlobalConfig TorchBurnTime·TorchLightRadius(x100).
        public static float BurnSeconds => (ProjectCE.Core.Tables.Config.TorchBurnTime ?? 30000) / 100f;
        public static float LightRadius => (ProjectCE.Core.Tables.Config.TorchLightRadius ?? 600) / 100f;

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
        // 손에 든 횃불의 남은 시간(초).
        public float Left => fire.Fuel;
        // 지금 타는 빠르기. 꺼져 있으면 0.
        public float BurnRate => Lit ? weather.TorchBurnRate : 0f;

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

        // 남은 시간이 left(초)인 횃불을 든다.
        public void Light(float left)
        {
            fire.SetFuel(left);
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

        // 손의 횃불이 없어졌다(다 탐·물에 젖음·땅에 세움·기절).
        public void Lose()
        {
            Stow();
            fire.SetFuel(0);
        }

        // 손에 든 횃불의 남은 시간을 가방 칸의 내구도에 맞춘다(다른 횃불로 바꿔 들었을 때도).
        public void SetLeft(float seconds) => fire.SetFuel(seconds);

        // 스스로 태운다. 다 타서 꺼졌으면 true.
        public bool Burn(float dt)
        {
            if (!Held || !fire.Tick(dt * weather.TorchBurnRate)) return false;
            Stow();
            return true;
        }

        // 손 위치로 옮긴다. 남은 시간은 줄이지 않는다.
        public void Tick(float dt, Vector3 hand, Vector3 forward)
        {
            if (!Held) return;
            weather.Tick(dt, owner.position, PlacedTorch.RoofFrom, PlacedTorch.WallFrom, owner);
            fire.Enabled = !weather.TorchOut;
            fire.Dimming = weather.TorchStrength;
            if (animator == null) animator = owner.GetComponentInChildren<Animator>();
            // 손가락 뼈로 잰 주먹을 따라가 횃불 애니메이션에서도 손에 쥔 채로 움직인다(타는 쪽이 검지 쪽).
            // 손에서 위로 세우고 조금 앞으로 기울인다.
            root.SetPositionAndRotation(HandGrip.TryGet(animator, true, out var grip, out _) ? grip : hand,
                Quaternion.LookRotation(forward, Vector3.up) * Quaternion.Euler(12, 0, 0));
            fire.Position = root.position;
            visual.Animate(dt, fire);
        }

        public void Dispose()
        {
            fire.Unregister();
            visual.Dispose();
        }
    }
}

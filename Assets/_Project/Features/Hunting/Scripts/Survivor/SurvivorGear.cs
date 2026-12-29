using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 로컬 멀티에서 다른 사람 아바타의 손에 든 것(활·돌 창·횃불·낚시대)을 그린다(12-08).
    /// 내 생존자는 IslandField가 Archer·SurvivorBlade·SurvivorTorch로 그리는데, 다른 사람 아바타에는 그게 없어서
    /// 활을 겨누거나 창을 들어도 맨손으로 보였다. 같은 부품을 아바타 모델에 붙이고, 받은 <see cref="State"/>대로 움직인다.
    /// - 활: 등에 메기·꺼내기·겨누기(당기기는 Archer가 겨누는 시간으로 스스로 계산), 쏘면 Released로 시위가 풀린다.
    /// - 창: 겨누면 어깨 위로 젖혀 들고, 던지면(Hurled) 팔을 휘두른 뒤 손에서 사라진다. 땅에서 찌르면 내지르기.
    /// - 횃불: 오른손에 들고 불빛(FireSource)도 켠다.
    /// - 허리에 맨 토끼·쥐: 물리 없이 고정된 모양으로 매단다(다른 사람 화면에서는 흔들림이 안 보여도 된다고 봄).
    /// 클립은 아바타의 SurvivorMotion이 튼다. 순서: BeforeMotion → SurvivorMotion.Tick → AfterMotion.
    /// 네트워크는 모른다(보내고 받는 것은 LocalMulti의 NetworkSurvivor).
    /// </summary>
    public sealed class SurvivorGear : System.IDisposable
    {
        /// <summary>손에 든 것(활은 State의 BowOut으로 따로 본다).</summary>
        public enum Hand : byte { None, Spear, Torch, Rod }

        /// <summary>다른 사람에게 보내는 손·활·창 상태.</summary>
        public struct State
        {
            public Hand Held;
            public bool BowShown, BowOut, Aiming, SpearAiming, SpearCaught;
            // 낚시대: 찌가 물 위(SpearTarget 자리), 입질 중, 거두는 줄에 물고기.
            public bool RodLine, RodBite, RodHooked;
            // 겨누는 방향(도). 받는 쪽은 부드럽게 따라간다.
            public float AimPitch, AimYaw;
            // 창으로 겨누는 물속 지점. 낚시대를 들었으면 찌 자리.
            public Vector3 SpearTarget;
            // 근접 무기로 휘두른 횟수. 바뀌면 한 번 휘두른다(돌칼은 짝수·홀수로 두 베기를 가른다).
            public int Swings;
            // 공격·작업하며 상체를 시선 쪽으로 기울인 각도(숙임, 오른쪽, 도).
            public Vector2 Lean;
            // 손에 든 아이템(없으면 null). 무기마다 다른 공격 동작을 고른다.
            public ResourceType? Weapon;
            // 허리에 맨 토끼·쥐 수.
            public int Hares, Rats;
        }

        // 받은 겨누는 방향을 따라가는 빠르기, 클립에서 재지 못했을 때 창이 손을 떠나는 순간(초).
        const float LookSharpness = 12, LeanSharpness = 14;

        const float HareScale = 1.4f, RatScale = 1.4f;
        // 허리 자리(골반 기준, 오른쪽 x·위 y·앞 z). Belt·IslandField의 자리와 같은 값.
        static readonly Vector3[] HarePlaces =
        {
            new Vector3(.12f, .05f, -.20f), new Vector3(-.12f, .05f, -.20f),
            new Vector3(.24f, .05f, .02f), new Vector3(-.24f, .05f, .02f),
        };
        static readonly Vector3[] RatPlaces =
        {
            new Vector3(.27f, .05f, -.08f), new Vector3(-.27f, .05f, -.08f),
            new Vector3(.25f, .05f, .12f), new Vector3(-.25f, .05f, .12f),
        };

        readonly Transform hips;
        readonly Quaternion facing;
        readonly List<Transform> hares = new List<Transform>(), rats = new List<Transform>();

        readonly Transform body;
        readonly Material paint;
        readonly Archer archer;
        readonly SurvivorPack pack;
        readonly SurvivorBlade spear;
        readonly SurvivorTorch torch;
        readonly SurvivorRod rod;
        readonly KindlingProps kindling;
        Quaternion look;
        bool lookSet;
        Vector2 lean;
        int swings = int.MinValue;
        // 창을 젖혀 든 정도(0~1)와 던지는 동작 진행도(0→1, 아니면 음수). 던지는 동작은 Hurled로 시작한다.
        float spearRaise, hurl = -1;
        // 근접 공격 동작과 진행도(0→1, 아니면 음수).
        SurvivorMotion.AttackMove attackMove;
        float attack = -1;

        /// <summary>body: 아바타(자식에 생존자 모델이 있어야 한다). 뼈를 못 찾으면 예외.</summary>
        public SurvivorGear(Transform body)
        {
            this.body = body;
            paint = new Material(Resources.Load<Shader>("Hunting/Shaders/IslandPaint"));
            archer = new Archer(body, paint);
            pack = SurvivorPack.Of(body);
            archer.StowNow();
            archer.Visible = false;
            spear = new SurvivorBlade(body, paint);
            torch = new SurvivorTorch(body, paint);
            rod = new SurvivorRod(body, paint);
            kindling = new KindlingProps(body, paint);
            hips = SurvivorBody.RequiredBone(body, "Hips");
            facing = Quaternion.Inverse(hips.rotation) * body.rotation;
        }

        /// <summary>클립을 틀기 전에: 활 상태를 진행하고 지난 프레임에 얹은 자세를 되돌린다.</summary>
        public void BeforeMotion(float dt, SurvivorMotion motion, State state, bool walking, float run, bool swimming)
        {
            archer.Visible = state.BowShown && !(pack != null && pack.Hidden && archer.Stowed);
            bool aim = state.Aiming && state.BowOut && !swimming;
            if (!aim && !archer.Switching && archer.Stowed == state.BowOut) archer.Toggle();
            archer.Tick(dt, aim, walking, run);
            archer.SetSwimming(swimming ? 1 : 0);
            archer.Reset();
            // 휘두른 횟수가 바뀌면 한 번 휘두른다. 처음 받은 값은 지난 일이라 휘두르지 않는다.
            if (state.Swings != swings)
            {
                attackMove = swings != int.MinValue && !swimming && state.Weapon.HasValue
                    ? SurvivorMotion.MoveFor(state.Weapon.Value, state.Swings) : SurvivorMotion.AttackMove.None;
                attack = attackMove != SurvivorMotion.AttackMove.None ? 0 : -1;
                swings = state.Swings;
            }
            else if (attack >= 0 && (swimming || (attack += dt / SurvivorMotion.AttackSeconds(attackMove)) > 1)) attack = -1;
            if (motion != null)
            {
                motion.Attack(swings, attackMove, attack);
                motion.TorchArm = state.Held == Hand.Torch ? 1 : 0;
                motion.Steady = aim || archer.Aim > 0 || spearRaise > 0;
            }
        }

        /// <summary>클립을 튼 뒤에: 팔에 활 자세를 얹고, 창·횃불을 손에 옮긴다.</summary>
        public void AfterMotion(float dt, SurvivorMotion motion, State state, bool swimming)
        {
            var want = Quaternion.Euler(state.AimPitch, state.AimYaw, 0);
            look = lookSet ? Quaternion.Slerp(look, want, 1 - Mathf.Exp(-LookSharpness * dt)) : want;
            lookSet = true;
            // 창 던지기(12-10): 겨누는 동안 창을 어깨 위로 젖혀 들고, 던지면 팔을 휘두른다(내 생존자와 같은 Archer.Javelin).
            if (hurl >= 0 && (hurl += dt / IslandField.SpearThrowSeconds) > 1) hurl = -1;
            bool spearUp = state.Held == Hand.Spear && state.SpearAiming && !swimming;
            spearRaise = Mathf.MoveTowards(spearRaise, spearUp || hurl >= 0 ? 1 : 0, dt / IslandField.SpearRaiseSeconds);
            archer.Javelin(spearRaise, hurl, look);
            archer.Attack(motion);
            lean = Vector2.Lerp(lean, swimming ? Vector2.zero : state.Lean, 1 - Mathf.Exp(-LeanSharpness * dt));
            if (state.Lean == Vector2.zero && lean.sqrMagnitude < .01f) lean = Vector2.zero;
            archer.Lean(lean);
            archer.Pose(look, archer.Shoulders + look * Vector3.forward * 30);
            kindling.Tick(motion);

            bool torchHeld = state.Held == Hand.Torch && !swimming;
            if (torchHeld && !torch.Held) torch.Light(SurvivorTorch.BurnSeconds);
            else if (!torchHeld && torch.Held) torch.Stow();
            // 다 타도 그 사람이 계속 들고 있으면 새 횃불로 본다(남은 시간은 든 사람 PC가 센다).
            torch.Tick(dt, archer.RightFist, body.forward);
            if (torch.Burn(dt) && torchHeld) torch.Light(SurvivorTorch.BurnSeconds);

            TickSpear(dt, motion, state, swimming);

            var shown = motion != null ? motion.Shown : SurvivorMotion.Activity.None;
            bool rodClip = shown == SurvivorMotion.Activity.RodCast || shown == SurvivorMotion.Activity.RodSit;
            rod.Tick(dt, state.Held == Hand.Rod && !swimming, archer.RightFist, archer.RightGripAxis, rodClip, body.forward,
                state.RodLine ? state.SpearTarget : (Vector3?)null, state.RodBite, state.RodHooked);

            Hang(hares, state.Hares, "FieldRabbit", HareScale, HarePlaces, true);
            Hang(rats, state.Rats, "FieldRat", RatScale, RatPlaces, false);
        }

        // count마리를 허리 자리에 매단다. 토끼는 귀를 묶어 머리가 위, 쥐는 꼬리를 묶어 머리가 아래.
        void Hang(List<Transform> list, int count, string model, float scale, Vector3[] places, bool headUp)
        {
            count = Mathf.Clamp(count, 0, places.Length);
            while (list.Count < count)
            {
                var prefab = Resources.Load<GameObject>("Hunting/Models/" + model);
                if (prefab == null) return;
                var animal = Object.Instantiate(prefab, body, false).transform;
                animal.name = "Belt " + model;
                animal.localScale = Vector3.one * scale;
                foreach (var r in animal.GetComponentsInChildren<Renderer>()) r.sharedMaterial = paint;
                foreach (var c in animal.GetComponentsInChildren<Collider>()) c.enabled = false;
                foreach (var a in animal.GetComponentsInChildren<Animator>()) a.enabled = false;
                list.Add(animal);
            }
            var pelvis = hips.rotation * facing;
            for (int i = 0; i < list.Count; i++)
            {
                var animal = list[i];
                bool show = i < count;
                if (animal.gameObject.activeSelf != show) animal.gameObject.SetActive(show);
                if (!show) continue;
                var hook = hips.position + pelvis * places[i];
                var outward = pelvis * new Vector3(places[i].x, 0, places[i].z);
                if (outward.sqrMagnitude < 1e-4f) outward = pelvis * Vector3.back;
                var along = headUp ? Vector3.up : Vector3.down;
                animal.rotation = Quaternion.LookRotation(along, outward.normalized);
                // 묶은 곳(머리 또는 꼬리 끝)이 허리 고리에 오도록 몸길이만큼 아래로.
                animal.position = hook - Vector3.up * (headUp ? .22f : .12f) * scale;
            }
        }

        void TickSpear(float dt, SurvivorMotion motion, State state, bool swimming)
        {
            // 던진 창이 손을 떠난 뒤에는 손에 그리지 않는다(날아가는 창은 IslandField.ThrowRemote).
            if (state.Held != Hand.Spear || swimming || hurl >= Archer.JavelinReleaseAt)
            {
                spear.Hide();
                return;
            }
            var hand = archer.SpearGrip;
            if (spearRaise > 0)
            {
                // 평소 들기(촉을 위로 세움)에서 겨누는 쪽으로 돌린다(IslandField.TickSpear와 같음).
                var flat = body.forward;
                flat.y = 0;
                flat = flat.sqrMagnitude > 1e-6f ? flat.normalized : Vector3.forward;
                var carry = Quaternion.AngleAxis(-60, Vector3.Cross(Vector3.up, flat)) * flat;
                float raise = Mathf.SmoothStep(0, 1, spearRaise);
                var grip = Vector3.Lerp(hand, archer.RightGrip, raise);
                var toward = state.SpearTarget - grip;
                if (toward.sqrMagnitude < 1) toward = look * Vector3.forward;
                spear.Aim(grip, Vector3.Slerp(carry, toward.normalized, raise));
                return;
            }
            spear.Tick(true, hand, body.forward, motion != null && motion.AttackShown == SurvivorMotion.AttackMove.Stab ? motion.AttackWeight : 0, archer.LeanTurn);
        }

        /// <summary>그 사람이 창을 던졌다: 팔을 휘두르는 모양을 시작한다(날아가는 창은 IslandField.ThrowRemote).</summary>
        public void Hurled()
        {
            hurl = 0;
            spearRaise = 1;
        }
        /// <summary>그 사람이 화살을 쐈다: 시위를 놓는다(날아가는 화살은 IslandField.ShootRemote).</summary>
        public void Released() => archer.Release();

        public void Dispose()
        {
            archer.Dispose();
            spear.Dispose();
            torch.Dispose();
            rod.Dispose();
            kindling.Dispose();
            foreach (var t in hares) if (t) Object.Destroy(t.gameObject);
            foreach (var t in rats) if (t) Object.Destroy(t.gameObject);
            if (paint) Object.Destroy(paint);
        }
    }
}

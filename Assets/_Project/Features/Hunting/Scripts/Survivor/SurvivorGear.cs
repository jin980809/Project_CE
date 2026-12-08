using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 로컬 멀티에서 다른 사람 아바타의 손에 든 것(활·돌 창·횃불·낚시대)을 그린다(12-08).
    /// 내 생존자는 IslandField가 Archer·SurvivorBlade·SurvivorTorch로 그리는데, 다른 사람 아바타에는 그게 없어서
    /// 활을 겨누거나 창을 들어도 맨손으로 보였다. 같은 부품을 아바타 모델에 붙이고, 받은 <see cref="State"/>대로 움직인다.
    /// - 활: 등에 메기·꺼내기·겨누기(당기기는 Archer가 겨누는 시간으로 스스로 계산), 쏘면 Released로 시위가 풀린다.
    /// - 창: 낚시 클립(겨누기·던지기·거두기) 동안 두 손에, 던진 뒤에는 겨눈 물속에 꽂힌 모양. 땅에서 찌르면 내지르기.
    /// - 횃불: 오른손에 들고 불빛(FireSource)도 켠다.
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
            // 창으로 휘두른 횟수. 바뀌면 한 번 찌른다.
            public int Swings;
        }

        // 받은 겨누는 방향을 따라가는 빠르기, 클립에서 재지 못했을 때 창이 손을 떠나는 순간(초).
        const float LookSharpness = 12, DefaultStrike = .45f;

        readonly Transform body;
        readonly Material paint;
        readonly Archer archer;
        readonly SurvivorBlade spear;
        readonly SurvivorTorch torch;
        readonly SurvivorRod rod;
        Quaternion look;
        bool lookSet;
        int swings = int.MinValue;
        float swing = -1, thrown = -1;

        /// <summary>body: 아바타(자식에 생존자 모델이 있어야 한다). 뼈를 못 찾으면 예외.</summary>
        public SurvivorGear(Transform body)
        {
            this.body = body;
            paint = new Material(Resources.Load<Shader>("Hunting/Shaders/IslandPaint"));
            archer = new Archer(body, paint);
            archer.StowNow();
            archer.Visible = false;
            spear = new SurvivorBlade(body, paint);
            torch = new SurvivorTorch(body, paint);
            rod = new SurvivorRod(body, paint);
        }

        /// <summary>클립을 틀기 전에: 활 상태를 진행하고 지난 프레임에 얹은 자세를 되돌린다.</summary>
        public void BeforeMotion(float dt, SurvivorMotion motion, State state, bool walking, float run, bool swimming)
        {
            archer.Visible = state.BowShown;
            bool aim = state.Aiming && state.BowOut && !swimming;
            if (!aim && !archer.Switching && archer.Stowed == state.BowOut) archer.Toggle();
            archer.Tick(dt, aim, walking, run);
            archer.SetSwimming(swimming ? 1 : 0);
            archer.Reset();
            if (motion != null)
            {
                motion.TorchArm = state.Held == Hand.Torch ? 1 : 0;
                motion.Steady = aim || archer.Aim > 0;
            }
        }

        /// <summary>클립을 튼 뒤에: 팔에 활 자세를 얹고, 창·횃불을 손에 옮긴다.</summary>
        public void AfterMotion(float dt, SurvivorMotion motion, State state, bool swimming)
        {
            var want = Quaternion.Euler(state.AimPitch, state.AimYaw, 0);
            look = lookSet ? Quaternion.Slerp(look, want, 1 - Mathf.Exp(-LookSharpness * dt)) : want;
            lookSet = true;
            archer.Pose(look, archer.Shoulders + look * Vector3.forward * 30);

            bool torchHeld = state.Held == Hand.Torch && !swimming;
            if (torchHeld && !torch.Held) torch.Light(true);
            else if (!torchHeld && torch.Held) torch.Stow();
            // 다 타도 그 사람이 계속 들고 있으면 새 횃불로 본다(남은 시간은 든 사람 PC가 센다).
            if (torch.Tick(dt, archer.RightFist, body.forward) && torchHeld) torch.Light(true);

            TickSpear(dt, motion, state, swimming);

            var shown = motion != null ? motion.Shown : SurvivorMotion.Activity.None;
            bool rodClip = shown == SurvivorMotion.Activity.RodCast || shown == SurvivorMotion.Activity.RodSit;
            rod.Tick(dt, state.Held == Hand.Rod && !swimming, archer.RightFist, archer.RightGripAxis, rodClip, body.forward,
                state.RodLine ? state.SpearTarget : (Vector3?)null, state.RodBite, state.RodHooked);
        }

        void TickSpear(float dt, SurvivorMotion motion, State state, bool swimming)
        {
            if (state.Swings != swings)
            {
                // 처음 받은 값은 지난 일이라 찌르지 않는다.
                if (swings != int.MinValue) swing = 0;
                swings = state.Swings;
            }
            if (swing >= 0 && (swing += dt) > IslandField.SwingSeconds) swing = -1;
            if (state.Held != Hand.Spear || swimming)
            {
                spear.Hide();
                thrown = -1;
                return;
            }
            var shown = motion != null ? motion.Shown : SurvivorMotion.Activity.None;
            bool collecting = shown == SurvivorMotion.Activity.SpearCatch || shown == SurvivorMotion.Activity.SpearMiss;
            if (shown == SurvivorMotion.Activity.SpearThrow) thrown = thrown < 0 ? 0 : thrown + dt;
            else thrown = -1;
            var hand = archer.RightFist;
            float strike = motion != null && motion.SpearStrike.HasValue ? motion.SpearStrike.Value : DefaultStrike;
            if (thrown >= strike)
                spear.Plant(state.SpearTarget + Vector3.down * .15f, body.position + Vector3.up * 1.6f);
            else if (collecting || shown == SurvivorMotion.Activity.SpearAim || shown == SurvivorMotion.Activity.SpearThrow)
            {
                var forward = body.forward;
                forward.y = 0;
                var toward = collecting ? forward.normalized + Vector3.up * .3f : state.SpearTarget - hand;
                spear.Hold(hand, archer.LeftFist, toward, state.SpearCaught && collecting);
            }
            else
                spear.Tick(true, hand, body.forward, swing >= 0 ? swing / IslandField.SwingSeconds : -1, state.SpearAiming ? state.SpearTarget : (Vector3?)null);
        }

        /// <summary>그 사람이 화살을 쐈다: 시위를 놓는다(날아가는 화살은 IslandField.ShootRemote).</summary>
        public void Released() => archer.Release();

        public void Dispose()
        {
            archer.Dispose();
            spear.Dispose();
            torch.Dispose();
            rod.Dispose();
            if (paint) Object.Destroy(paint);
        }
    }
}

using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 나무 낚시대 낚시(12-08). 낚시대를 들고 물가에서 좌클릭하면 몸 앞 물에 찌를 던지고, 찌가 흔들릴 때(입질) 좌클릭하면 물고기를 낚는다.
    // - 서서 던지면 서서 낚는 클립, Z로 앉아 있을 때 던지면 앉아서 낚는 클립(앉은 자세를 거쳐 들어가고, 거두면 다시 앉은 자세).
    // - 던지고 BiteMin~BiteMax초 뒤 가까운 물고기 한 마리가 찌로 헤엄쳐 와서(12-11) 입이 찌에 닿으면 그때 찌가 흔들린다(입질).
    //   BiteWindow초 안에 당기면 그 물고기가 걸려 올라오고 날생선 1마리, 늦으면 미끼만 먹고 달아나(놀라 흩어짐) 다시 기다린다.
    //   둘레에 물고기가 없으면 올 때까지 기다린다. 참가자 PC는 물고기를 움직이지 못하므로 방장이 찌 쪽으로 보내는 물고기가 찌에 닿기를 기다린다.
    //   입질 전에 당기면 빈 낚시를 거두고 오던 물고기는 달아난다. 우클릭·이동 키·일어나기·다른 것 들기로도 거둔다.
    // - 기다리는 동안 근처 물고기(FishSchool)가 찌 쪽으로 자주 지나간다.
    // 창 낚시(돌 창)는 보이는 물고기를 겨눠 찌르고, 낚시대는 물고기가 안 보여도 되지만 기다려야 한다.
    public sealed partial class IslandField
    {
        enum RodState { Idle, Casting, Waiting, Biting, Reeling }

        // 찌를 던지는 거리(m, 먼 곳부터 물인 곳을 찾음), 물이 이 거리(m) 안에 있어야 던질 수 있다.
        static readonly float[] CastDistances = { 6f, 5f, 4f, 3f, 2.2f };
        const float RodWaterReach = 7f;
        // 던진 뒤 물고기가 찌로 오기 시작할 때까지(초), 입질 동안 당길 수 있는 시간(초), 던질 때 드는 기력(모두 임시값).
        const float BiteMin = 3f, BiteMax = 8f, BiteWindow = 1.1f, CastStamina = 3f;
        // 찌로 보낼 물고기를 찾는 둘레(m), 못 찾았을 때 다시 찾는 간격(초), 물고기 입이 찌에서 이만큼(m) 안이면 입질,
        // 보낸 물고기가 이 시간(초) 안에 못 오면(막힘) 다시 고른다. 참가자 PC는 방장이 움직이는 물고기가 지나가기를 기다리므로 조금 넓게 본다.
        const float BaitSearch = 10f, BaitRetry = 1f, BiteReach = .25f, RemoteBiteReach = .45f, BaitPatience = 15f;
        // 클립에서 재지 못했을 때 찌가 손을 떠나는 때(초), 찌가 날아가는 시간(초), 거두는 클립을 기다리는 최대 시간(초).
        const float DefaultCastAt = 1.2f, CastFlight = .6f, ReelLimit = 6f, ReelVisual = 1.6f;

        SurvivorRod rodView;
        RodState rodState;
        float rodClock, biteClock, baitClock;
        bool rodSitting, rodHooked;
        ResourceType rodFish = ResourceType.Salmon;
        Vector3 bobberAt;

        bool RodHeld => heldItem != null && heldItem.TryGetHeld(out var type) && type == ResourceType.FishingRod;

        /// <summary>찌를 던져 두고 있는 중(던지기·기다리기·입질). 이동·회전을 막는다.</summary>
        bool RodLineOut => rodState == RodState.Casting || rodState == RodState.Waiting || rodState == RodState.Biting;

        // 찌가 물 위에 떠 있는지(던지는 중에는 다 날아간 뒤부터).
        bool BobberOnWater => rodState == RodState.Waiting || rodState == RodState.Biting
            || rodState == RodState.Casting && rodClock >= CastAt + CastFlight;

        float CastAt => playerMotion != null && playerMotion.TryCastTime(RodActivity, out float at) ? at : DefaultCastAt;

        SurvivorMotion.Activity RodActivity => rodSitting ? SurvivorMotion.Activity.RodSit : SurvivorMotion.Activity.RodCast;

        /// <summary>MotionActivity에서: 낚시 중이면 그 클립. 거두는 중(Reeling)에는 서기·앉기로 돌아가 끝 클립이 돈다.</summary>
        SurvivorMotion.Activity? RodMotion()
        {
            if (!RodLineOut) return null;
            if (playerMotion != null && playerMotion.Has(RodActivity)) return RodActivity;
            return rodSitting ? SurvivorMotion.Activity.Sit : SurvivorMotion.Activity.None;
        }

        void UpdateRodFishing(float dt)
        {
            bool held = RodHeld && !swimming && !Health.Fainted;
            if (rodState != RodState.Idle && (!held || waterMap == null))
            {
                StopRod();
                return;
            }
            if (!held) return;
            bool free = Application.isFocused && !Picking && !butchering && !treating && !MovementLocked && !Stunned && !spotActive && !Climbing;
            bool click = free && !PlayerFocus.CursorWanted && !PlayerFocus.LeftClickTaken && HuntInput.FirePressed;
            rodClock += dt;
            switch (rodState)
            {
                case RodState.Idle:
                    if (click) Cast();
                    return;
                case RodState.Reeling:
                    // 끝 클립(줄 감기)이 다 돌면 끝난다. 클립이 없으면 잠깐 기다렸다 끝낸다.
                    var shown = playerMotion != null ? playerMotion.Shown : SurvivorMotion.Activity.None;
                    bool reelClip = shown == SurvivorMotion.Activity.RodCast || shown == SurvivorMotion.Activity.RodSit;
                    if (rodClock > ReelLimit || !reelClip && rodClock > ReelVisual) rodState = RodState.Idle;
                    return;
            }
            // 던져 둔 동안: 일어나거나 앉거나, 움직이거나, 우클릭하면 거둔다.
            if (Resting != rodSitting || HuntInput.AimPressed || HuntInput.MovePressed && !PlayerFocus.CursorNeeded || !free)
            {
                Reel(false, null);
                return;
            }
            if (rodState == RodState.Casting)
            {
                if (rodClock >= CastAt + CastFlight)
                {
                    rodState = RodState.Waiting;
                    biteClock = Random.Range(BiteMin, BiteMax);
                    baitClock = 0;
                }
                else if (click)
                {
                    Reel(false, "아직 찌가 물에 닿지 않았어요");
                }
                return;
            }
            if (rodState == RodState.Waiting)
            {
                if (click)
                {
                    Reel(false, "너무 일찍 당겼어요");
                    return;
                }
                if ((biteClock -= dt) > 0) return;
                // 기다린 뒤: 가까운 물고기 한 마리를 찌로 보내고(방장·혼자), 그 입이 찌에 닿으면 그때 찌가 흔들린다(입질).
                if (fishSchool.Biting(bobberAt, RemoteWildlife ? RemoteBiteReach : BiteReach))
                {
                    rodState = RodState.Biting;
                    biteClock = BiteWindow;
                    return;
                }
                baitClock += dt;
                if (baitClock > BaitPatience)
                {
                    fishSchool.ReleaseBait();
                    baitClock = 0;
                }
                if (!RemoteWildlife && !fishSchool.TryBait(bobberAt, BaitSearch)) biteClock = BaitRetry;
                return;
            }
            // 입질 중
            if (click)
            {
                Reel(true, null);
                return;
            }
            if ((biteClock -= dt) > 0) return;
            camp.Notify("물고기가 미끼만 건드리고 달아났어요");
            fishSchool.Scare(bobberAt, BaitScare);
            rodState = RodState.Waiting;
            biteClock = Random.Range(BiteMin, BiteMax);
            baitClock = 0;
        }

        // 놓친 물고기·빈 낚시를 거둘 때 찌 둘레에서 놀라 달아나는 둘레(m).
        const float BaitScare = 1.2f;

        // 몸 앞 물 위(가장 먼 곳부터)에 찌를 던진다.
        void Cast()
        {
            if (fishSchool == null || waterMap.WaterNear(_player.position, RodWaterReach) == WaterKind.None)
            {
                camp.Notify("물가에서 물 쪽을 보고 던져야 해요");
                return;
            }
            if (Stamina.Exhausted)
            {
                camp.Notify("지쳐서 던질 수 없어요");
                return;
            }
            var ahead = Flat(_player.forward);
            bool found = false, pond = false;
            foreach (float d in CastDistances)
            {
                var at = _player.position + ahead * d;
                pond |= waterMap.InStillWater(new Vector3(at.x, _player.position.y, at.z));
                if (!fishSchool.SwimPoint(at, _player.position.y, out _) || !fishSchool.TrySurface(at, _player.position.y, out float surface)) continue;
                bobberAt = new Vector3(at.x, surface, at.z);
                found = true;
                break;
            }
            if (!found)
            {
                camp.Notify(pond ? "연못에는 물고기가 없어요. 바다나 강에서 낚으세요" : "앞에 물이 없어요. 물 쪽을 보고 던지세요");
                return;
            }
            if (aiming) SetAiming(false);
            Stamina.Spend(CastStamina);
            rodSitting = Resting;
            rodHooked = false;
            rodState = RodState.Casting;
            rodClock = 0;
        }

        // 줄을 감아 거둔다. caught면 물고기가 걸려 올라오고 가방에 들어간다.
        void Reel(bool caught, string message)
        {
            bool lineOut = BobberOnWater;
            rodHooked = caught;
            rodState = RodState.Reeling;
            rodClock = 0;
            if (caught)
            {
                // 찌를 물고 있던 물고기(찌에 가장 가까운 것)가 걸려 올라온다.
                caughtFishId = 0;
                if (fishSchool != null && !fishSchool.TryCatch(bobberAt, 1f, out rodFish)) rodFish = fishSchool.AnySpecies(bobberAt);
                fishSchool?.ReleaseBait();
                LandFish(bobberAt, true, rodFish);
                return;
            }
            // 빈 낚시를 거두면 찌로 오던 물고기는 놀라 달아난다.
            if (lineOut) fishSchool?.Scare(bobberAt, BaitScare);
            fishSchool?.ReleaseBait();
            if (message != null) camp.Notify(message);
        }

        void StopRod()
        {
            if (rodState != RodState.Idle) fishSchool?.ReleaseBait();
            rodState = RodState.Idle;
            rodHooked = false;
        }

        /// <summary>찌 쪽으로 물고기가 모여들게 하는 곳(기다리는 동안).</summary>
        Vector3? RodLure => BobberOnWater ? bobberAt : (Vector3?)null;

        // LateUpdate에서: 대·줄·찌를 손과 클립에 맞춰 놓는다.
        void TickRod(float dt)
        {
            if (rodView == null) return;
            bool show = ShownTool == ResourceType.FishingRod && !swimming && !Climbing && !Health.Fainted;
            var shown = playerMotion != null ? playerMotion.Shown : SurvivorMotion.Activity.None;
            bool clipHands = shown == SurvivorMotion.Activity.RodCast || shown == SurvivorMotion.Activity.RodSit;
            Vector3? bobber = null;
            bool hooked = false;
            if (BobberOnWater) bobber = bobberAt;
            else if (rodState == RodState.Casting && rodClock >= CastAt)
            {
                // 대 끝에서 찌 자리까지 포물선으로 날아간다.
                float t = Mathf.Clamp01((rodClock - CastAt) / CastFlight);
                bobber = Vector3.Lerp(rodView.Tip, bobberAt, t) + Vector3.up * (Mathf.Sin(Mathf.PI * t) * 1.2f);
            }
            else if (rodState == RodState.Reeling)
            {
                // 거두는 클립에서 대를 홱 들어 올리는 동안(클립에서 잰 구간) 찌(걸린 물고기)가 물에서 대 끝으로 끌려온다.
                // 들기 전에는 물 위에 그대로 있고, 다 든 뒤에는 대 끝에 매달려 있다.
                var lift = playerMotion != null && playerMotion.TryReelTimes(RodActivity, out var measured) ? measured : new Vector2(0, ReelVisual);
                float t = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(lift.x, Mathf.Max(lift.y, lift.x + .05f), rodClock));
                bobber = t >= 1 ? (Vector3?)null : Vector3.Lerp(bobberAt, rodView.Tip + Vector3.down * .5f, t);
                hooked = rodHooked;
            }
            rodView.Tick(dt, show, archer.RightFist, archer.RightGripAxis, clipHands, _player.forward, bobber, rodState == RodState.Biting, hooked, rodFish);
        }

        string RodHint()
        {
            switch (rodState)
            {
                case RodState.Casting: return "찌를 던지는 중   [우클릭] 거두기";
                case RodState.Waiting: return "입질을 기다리는 중... 찌가 흔들리면 [좌클릭]   [우클릭] 거두기";
                case RodState.Biting: return "[좌클릭] 지금 당기기!";
                case RodState.Reeling: return rodHooked ? "물고기를 낚았어요!" : "줄을 감는 중";
            }
            bool nearWater = waterMap != null && !swimming && waterMap.WaterNear(_player.position, RodWaterReach) != WaterKind.None;
            if (!nearWater) return "물가에서 [좌클릭] 낚시대 던지기";
            return Resting ? "[좌클릭] 앉아서 낚시대 던지기" : "[좌클릭] 낚시대 던지기   (Z로 앉아서도 낚을 수 있어요)";
        }

        // 화면 아래 안내: 낚시 중이면 낚시 안내만, 아니면 물 마시기 같은 다른 안내 뒤에 덧붙인다.
        string WithRodHint(string line)
        {
            string rod = RodHint();
            if (rodState != RodState.Idle || line == null) return rod;
            return line + "   " + rod;
        }

        // ---- 다른 사람에게 보낼 값(GearState)

        bool RodBiting => rodState == RodState.Biting;
        bool RodReeling => rodState == RodState.Reeling;
    }
}

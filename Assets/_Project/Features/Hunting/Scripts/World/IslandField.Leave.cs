using ProjectCE.Core;
using ProjectCE.Features.Inventory;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 동작에서 벗어나기와, 걸으면서 하는 상체 동작(12-23 사용자: 모션 때문에 오래 묶이지 않게).
    // - 한 번 동작·작업 자리로 걸어가기: 이동 키를 새로 누르면 끊는다. 손이 닿기 전이면 효과도 없고 아이템도 줄지 않는다.
    // - 작업의 끝 클립(손질·제작·낚시 등): 이동 키를 누르고 있으면 건너뛰고 바로 걷는다.
    // - 먹기·마시기: 좌클릭을 누르고 있는 동안 걸으면서 하고, 삼키기 전에 떼면 그만둔다.
    public sealed partial class IslandField
    {
        System.Action oneShotEffect;
        Vector3? oneShotFace;

        // 방금 건 한 번 동작이 아직 화면에 안 나온 짧은 동안. 그사이 걸어 나가지 않게 한다.
        const float OneShotStartGrace = .3f;
        bool OneShotStarting => oneShot != SurvivorMotion.Activity.None && !oneShotShown && oneShotWait < OneShotStartGrace;

        // 효과는 한 번만. 효과 안에서 다른 동작을 걸 수 있어 먼저 비운다.
        void GiveOneShotEffect()
        {
            var effect = oneShotEffect;
            oneShotEffect = null;
            effect?.Invoke();
        }

        void LeaveMotion(Vector3 input)
        {
            if (playerMotion == null || PlayerFocus.CursorNeeded || PlayerFocus.MenuOpen || Stunned) return;
            if (HuntInput.MovePressed)
            {
                if (spotActive && !spotNeedsLock) CancelSpot();
                // 줍기는 짧아서, 토하기는 벌이라서, 일어나기는 누워 있어서 끊지 않는다.
                if (oneShot != SurvivorMotion.Activity.None && oneShot != SurvivorMotion.Activity.Gather && oneShot != SurvivorMotion.Activity.Vomit
                    && oneShot != SurvivorMotion.Activity.GetUp)
                {
                    oneShot = nextOneShot = SurvivorMotion.Activity.None;
                    oneShotEffect = null;
                    oneShotFace = null;
                }
            }
            if (input.sqrMagnitude < .01f || !playerMotion.Cut(MotionActivity())) return;
            if (rodState == RodState.Reeling) StopRod();
        }

        // 제자리에서 하는 동작(열매 따기·모닥불 창)은 하면서 그쪽으로 몸을 돌린다.
        void FaceOneShot(float dt)
        {
            if (oneShot != SurvivorMotion.Activity.None && oneShotFace.HasValue) TurnToward(oneShotFace.Value, dt);
        }

        void TurnToward(Vector3 way, float dt)
        {
            way.y = 0;
            if (way.sqrMagnitude < 1e-4f) return;
            _player.rotation = Quaternion.RotateTowards(_player.rotation, Quaternion.LookRotation(way), dt * SpotTurn);
        }

        // ---- 모닥불 창과 조리 화면: 열어 둔 동안 불을 보고 쪼그려 앉아 있어, 칸에 넣는 순간 바로 손을 뻗는다.

        const float StationKneelSeconds = .35f;
        float stationKneel;

        void FaceStation(float dt)
        {
            var station = cookingWindow != null && cookingWindow.IsOpen ? cookingWindow.Station : ProcessStationWindow.OpenStation;
            Camp fire = null;
            if (station != null)
                foreach (var c in camps)
                    if (c.Station == station) fire = c;
            Vector3? look = fire != null ? fire.Fire : (HoldingStew || dishWindow != null && dishWindow.IsOpen) && Gap(stewSpot) < DishStay * DishStay ? stewSpot : (Vector3?)null;
            bool kneel = look.HasValue && HuntInput.Move == Vector2.zero && !swimming && !Airborne && !Climbing && !Resting && !Stunned
                && !Picking && !butchering && !treating && !aiming && !MovementLocked && !spotActive && ridingRaft == null;
            if (kneel) TurnToward(look.Value - _player.position, dt);
            stationKneel = Mathf.MoveTowards(stationKneel, kneel ? 1 : 0, dt / StationKneelSeconds);
        }

        // ---- 상체 동작

        SurvivorMotion.Activity upperAct;
        float upperTime;
        ResourceType upperFood;
        bool swallowed;
        // 먹는 시간 가운데 이만큼 지나면 삼킨다(이때 효과). 그 뒤에는 손을 떼도 마저 한다.
        const float SwallowShare = .8f;

        /// <summary>먹거나 마시는 중. 걸을 수는 있지만 달리거나 다른 일을 하지는 못한다.</summary>
        bool Eating => upperAct == SurvivorMotion.Activity.Eat || upperAct == SurvivorMotion.Activity.DrinkBottle;

        /// <summary>좌클릭을 눌러 먹기(마시기) 시작한다. 가방에서는 삼키는 순간 빠진다.</summary>
        internal void StartEating(ResourceType food)
        {
            if (Eating) return;
            upperFood = food;
            swallowed = false;
            StartUpperAct(Food.IsDrink(food) ? SurvivorMotion.Activity.DrinkBottle : SurvivorMotion.Activity.Eat);
        }

        void StartUpperAct(SurvivorMotion.Activity activity)
        {
            upperAct = activity;
            upperTime = 0;
        }

        void TickUpperAct(float dt)
        {
            TickStew();
            if (upperAct == SurvivorMotion.Activity.None) return;
            bool stop = Health.Fainted || Stunned || aiming || Picking || butchering || treating || MovementLocked
                || spotActive || oneShot != SurvivorMotion.Activity.None;
            if (stewing) stop |= swimming;
            else if (Eating) stop |= !swallowed && (!HuntInput.FireHeld || !Holding(upperFood) || PlayerFocus.CursorWanted);
            // 횃불을 세우거나 다른 것을 들거나 물에 들어가면 불 붙이는 손도 내린다.
            else stop |= torch == null || !torch.Held || Climbing;
            if (stop)
            {
                FinishStew();
                upperAct = SurvivorMotion.Activity.None;
                return;
            }
            upperTime += dt;
            float seconds = SurvivorMotion.UpperSeconds(upperAct);
            if (Eating && !swallowed && upperTime >= seconds * SwallowShare)
            {
                swallowed = true;
                if (stewing) FinishStew();
                else Swallow(upperFood);
            }
            if (upperTime >= seconds) upperAct = SurvivorMotion.Activity.None;
        }

        string EatingLine() => stewing ? (stew.HasValue ? stew.Value.Name + " 먹는 중" : null) : ResourceTypeNames.Korean(upperFood)
            + (upperAct == SurvivorMotion.Activity.DrinkBottle ? " 마시는 중" : " 먹는 중") + "   ·   떼면 그만두기";

        // ---- 불 피우기 소품

        KindlingProps kindlingProps;

        void TickKindlingProps()
        {
            if (playerMotion == null) return;
            kindlingProps ??= new KindlingProps(_player, paint);
            kindlingProps.Tick(playerMotion);
        }
    }
}

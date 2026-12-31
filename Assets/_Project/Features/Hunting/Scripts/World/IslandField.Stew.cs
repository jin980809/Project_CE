using ProjectCE.Core;
using ProjectCE.Features.Inventory;
using ProjectCE.Features.Survival;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 모닥불 요리(GDD 5-2)를 하고 먹는 몸 동작. 냄비·프라이팬을 들고 불 앞에서 E를 누르면 조리 화면(CookingWindow)이 뜨고, 그동안 불 앞에 앉아 있는다.
    // 불 옆에 놓인 요리 앞에서 E를 누르면 먹기 창(DishWindow)이 열리고, 거기서 「먹기」를 누를 때마다 한 그릇을 먹는다(12-29 사용자).
    // 음식 먹기와 같은 상체 동작을 쓰되, 가방에 든 것이 아니라 이미 뜬 그릇이라 좌클릭을 누르고 있지 않아도 되고 도중에 그만둘 수 없다.
    public sealed partial class IslandField
    {
        StewBowl? stew;
        // 떠먹는 요리 자리. 먹는 동안 그쪽을 보고 앉는다.
        Vector3 stewSpot;
        bool stewing;

        // 뜬 그릇을 들고 있는 동안은 손에 든 도구 대신 그릇이 보인다(다른 사람에게도).
        bool HoldingStew => stewing && Eating;
        ResourceType stewVessel = ResourceType.Bowl;

        // 떠먹을 때 드는 그릇: 손에 든 빈 그릇·껍데기, 없으면 가방에 있는 것. 떠먹어도 닳거나 없어지지 않는다.
        ResourceType StewVessel()
        {
            foreach (var vessel in WaterVessels.Vessels)
                if (Holding(vessel)) return vessel;
            if (supplies != null)
                foreach (var vessel in WaterVessels.Vessels)
                    if (supplies.Get(vessel) > 0) return vessel;
            return ResourceType.Bowl;
        }

        void HookStew() => Meal.Served += OnStewServed;

        void UnhookStew() => Meal.Served -= OnStewServed;

        // ---- 먹기 창(DishWindow)

        DishWindow dishWindow;

        /// <summary>뜬 그릇을 아직 삼키지 않았는지.</summary>
        internal bool EatingDish => stew.HasValue;

        /// <summary>지금 그릇을 먹은 만큼(0~1). 먹고 있지 않으면 1.</summary>
        internal float BiteProgress => !stew.HasValue ? 1f : !HoldingStew ? 0f
            : Mathf.Clamp01(upperTime / (SurvivorMotion.UpperSeconds(upperAct) * SwallowShare));

        /// <summary>창을 열어 둔 채 있을 수 있는지. 다쳐 쓰러지거나 요리에서 밀려나면 닫는다.</summary>
        internal bool CanStayAtDish => !Health.Fainted && !Stunned && !swimming && Gap(stewSpot) < DishStay * DishStay;

        /// <summary>한 그릇 떠서 먹는다. 먹을 것이 없으면 알린다.</summary>
        internal void EatDish(IServedDish dish)
        {
            if (!dish.TakeBowl()) camp.Notify("지금은 먹을 요리가 없어요");
        }

        /// <summary>창을 연 동안 뗏목에 실린 요리가 움직이면 보는 곳도 따라간다.</summary>
        internal void WatchDish(IServedDish dish) => stewSpot = dish.Spot;

        void OpenDish(IServedDish dish)
        {
            if (dish.Meal == null) return;
            WatchDish(dish);
            if (dishWindow == null) dishWindow = DishWindow.Create(this);
            dishWindow.Open(dish);
        }

        internal string WhyNotStew() =>
            Health.Fainted ? "쓰러져 있어요"
            : stew.HasValue || Eating || Picking || butchering || treating || aiming || MovementLocked || Stunned ? "다른 동작 중이에요"
            : Vitals.Full ? "배가 불러요" : null;

        // ---- 조리 화면(CookingWindow)

        CookingWindow cookingWindow;
        // 조리를 시작했을 때까지 맞은 횟수. 늘면 조리를 그만둔다.
        int cookHits;

        // 냄비·프라이팬을 들고 모닥불 앞에서 E: 조리 화면을 연다. 여기서 E를 썼으면 true.
        // 구워진 고기가 있어도 요리가 먼저다. 고기는 다른 것을 들거나 모닥불 창에서 꺼낸다.
        bool UsePotAt(Camp fire)
        {
            if (heldItem == null || supplies == null || !(HeldType is ResourceType held) || !fire.CanCook(held)) return false;
            if (!HuntInput.InteractTapped || ActionBusy) return true;
            if (!fire.Cooking)
            {
                camp.Notify("불을 먼저 살려 주세요");
                return true;
            }
            if (cookingWindow == null && !_player.TryGetComponent(out cookingWindow)) cookingWindow = _player.gameObject.AddComponent<CookingWindow>();
            cookHits = Health.Hits;
            cookingWindow.Open(fire.Station, held, new CookingWindow.Host
            {
                CanStay = () => !fire.Retired && !Health.Fainted && !Stunned && !swimming && Health.Hits == cookHits && fire.Near(_player.position)
                    // 재료를 고르는 동안은 걸으려 하면 닫는다. 조리 중에 잘못 누른 이동 키로는 그만두지 않는다.
                    && (cookingWindow.Cooking || !HuntInput.MovePressed),
                PickSide = () => FreeSide(fire),
                Eat = side => OpenDish(new FireDish(fire, side)),
            });
            return true;
        }

        // 요리를 놓을 쪽. 내가 볼 때 불 오른쪽, 왼쪽부터 보고 비어 있고 평평하고 막히지 않은 곳을 고른다. 그런 곳이 없으면 빈 쪽 아무 데나, 다 찼으면 -1.
        static readonly int[] SideOrder = { 0, 4, 7, 5, 1, 3, 6, 2 };

        int FreeSide(Camp fire)
        {
            var way = fire.Fire - _player.position;
            int right = Mathf.RoundToInt((Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg + 90f) * MealSpots.Sides / 360f), any = -1;
            foreach (int turn in SideOrder)
            {
                int side = (right + turn + MealSpots.Sides * 2) % MealSpots.Sides;
                if (fire.MealAt(side) != null) continue;
                var spot = fire.MealSpot(side, out bool level);
                if (level && !ObstacleAt(spot)) return side;
                if (any < 0) any = side;
            }
            return any;
        }

        // ---- 놓인 요리: 불 옆 자리와, 들어서 옮겨 놓은 것(FieldDish)

        const float DishReach = 1.4f;
        // 먹기 창을 열어 둘 수 있는 거리. 조리를 마치고 불 앞에 앉은 채로 바로 열어도 닿아야 한다.
        const float DishStay = 3f;
        readonly InteractOffer potOffer = new InteractOffer(InteractKind.Facility, first: true);
        IServedDish nearDish;
        DishCarrier dishCarrier;

        // 앞에 놓인 요리가 있으면 E를 짧게 눌러 먹기 창을 열고, 길게 눌러 두 손으로 든다(12-31 사용자). E를 썼으면 true.
        bool UseMeal()
        {
            nearDish = null;
            if (heldItem == null) return false;
            if (dishCarrier == null) dishCarrier = DishCarrier.Attach(this, _player.gameObject);
            nearDish = NearestDish();
            if (nearDish == null) return false;
            // 불 앞에서 냄비를 들었으면 새로 요리하려는 것이므로 짧은 E는 불이 먼저다. 막 만든 요리를 바로 옮길 수 있게 길게 누르기는 그때도 받는다.
            bool cooking = HeldType is ResourceType held && ResourceTypeNames.IsPot(held) && NearCamp is Camp fire && fire.CanCook(held);
            var offer = cooking ? campOffer : potOffer;
            if (!cooking) potOffer.Show(nearDish.Spot);
            bool mine = offer.Wins && !ActionBusy;
            if (mine && HuntInput.InteractHoldStarted && !Airborne)
            {
                dishCarrier.Begin(nearDish);
                return true;
            }
            if (cooking || !mine || !HuntInput.InteractTapped) return false;
            OpenDish(nearDish);
            return true;
        }

        IServedDish NearestDish()
        {
            Camp fireAt = null;
            FieldDish moved = null;
            int sideAt = 0;
            float best = DishReach * DishReach;
            foreach (var fire in camps)
            {
                if (fire.Retired || !fire.Station.Meals.Any) continue;
                for (int side = 0; side < MealSpots.Sides; side++)
                    if (fire.MealAt(side) != null && CanReachDish(fire.MealSpot(side), ref best))
                    {
                        fireAt = fire;
                        sideAt = side;
                    }
            }
            foreach (var dish in FieldDish.All)
                if (!dish.Carried && CanReachDish(dish.Spot, ref best)) moved = dish;
            return moved != null ? moved : fireAt != null ? new FireDish(fireAt, sideAt) : null;
        }

        // 손이 닿고 바라보고 있고 지금까지 본 것보다 가까우면 best를 줄인다.
        bool CanReachDish(Vector3 spot, ref float best)
        {
            float gap = Gap(spot);
            if (gap >= best || Mathf.Abs(spot.y - _player.position.y) > 1.5f || !Facing(spot, Mathf.Sqrt(gap) - .2f)) return false;
            best = gap;
            return true;
        }

        void OnStewServed(StewBowl bowl)
        {
            // 멀티에서 방장의 답이 오는 사이 쓰러졌으면 먹지 못한다.
            if (Health.Fainted) return;
            FinishStew();
            stew = bowl;
        }

        // 뜨는 손동작이 끝나면 먹기 시작한다.
        void TickStew()
        {
            if (stewing && !Eating) stewing = false;
            if (!stew.HasValue || stewing) return;
            if (Health.Fainted || Stunned || swimming)
            {
                FinishStew();
                return;
            }
            if (oneShot != SurvivorMotion.Activity.None || spotActive) return;
            swallowed = false;
            stewVessel = StewVessel();
            stewing = true;
            StartUpperAct(SurvivorMotion.Activity.Eat);
        }

        // 뜬 그릇을 삼킨다. 동작이 끊겨도 그릇은 이미 요리에서 떠냈으므로 먹은 것으로 친다.
        void FinishStew()
        {
            if (!stew.HasValue) return;
            var bowl = stew.Value;
            stew = null;
            swallowed = true;
            if (Health.Fainted) return;
            Vitals.Consume(bowl.Hunger, bowl.Thirst);
            Health.Mend(bowl.Heal);
            hungerStage = Vitals.HungerNoticeStage;
            string text = bowl.Name + " 한 그릇을 먹었어요 (체력 천천히 +" + Mathf.RoundToInt(bowl.Heal) + ", 포만감 +" + Mathf.RoundToInt(bowl.Hunger)
                + ", 수분 +" + Mathf.RoundToInt(bowl.Thirst) + ")";
            if (bowl.PoisonBerry && Effects.TryApply(SurvivorStatusEffects.Effect.Venom, Food.VenomChance(ResourceType.PoisonBerry)))
            {
                text += "  ·  중독됐어요… 쉬면 빨리 나아요";
                BerryLore.Learn();
            }
            camp.Notify(text);
        }
    }
}

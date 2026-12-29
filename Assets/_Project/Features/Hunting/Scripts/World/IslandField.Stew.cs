using ProjectCE.Core;
using ProjectCE.Features.Inventory;
using ProjectCE.Features.Survival;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 모닥불 냄비(GDD 5-2)를 쓰는 몸 동작. 다 된 냄비는 불 옆에 내려놓고, 떠먹기는 그 냄비 앞에 앉아 그릇을 들고 먹는다.
    // 음식 먹기와 같은 상체 동작을 쓰되, 가방에 든 것이 아니라 이미 뜬 그릇이라 좌클릭을 누르고 있지 않아도 되고 도중에 그만둘 수 없다.
    public sealed partial class IslandField
    {
        StewBowl? stew;
        // 떠먹는 냄비 자리. 먹는 동안 그쪽을 보고 앉는다.
        Vector3 stewSpot;
        bool stewing;

        // 뜬 그릇을 들고 있는 동안은 손에 든 도구 대신 그릇이 보인다(다른 사람에게도).
        bool HoldingStew => stewing && Eating;
        ResourceType stewVessel = ResourceType.Bowl;

        // 떠먹을 때 드는 그릇: 손에 든 빈 그릇·껍데기, 없으면 가방에 있는 것. 떠먹어도 닳거나 없어지지 않는다.
        ResourceType StewVessel()
        {
            if (Holding(ResourceType.CoconutShell)) return ResourceType.CoconutShell;
            if (Holding(ResourceType.Bowl) || supplies == null || supplies.Get(ResourceType.Bowl) > 0) return ResourceType.Bowl;
            return supplies.Get(ResourceType.CoconutShell) > 0 ? ResourceType.CoconutShell : ResourceType.Bowl;
        }

        void HookStew()
        {
            CookingPot.Served += OnStewServed;
            CookingPot.SetAsideAsked += OnSetAsideAsked;
        }

        void UnhookStew()
        {
            CookingPot.Served -= OnStewServed;
            CookingPot.SetAsideAsked -= OnSetAsideAsked;
        }

        string WhyNotStew() =>
            Health.Fainted ? "쓰러져 있어요"
            : stew.HasValue || Eating || Picking || butchering || treating || aiming || MovementLocked || Stunned ? "다른 동작 중이에요"
            : Vitals.Full ? "배가 불러요" : null;

        // 모닥불 앞에서 E로 냄비 걸기·내려놓기. 여기서 E를 썼으면 true. 할 일이 없으면 E는 모닥불 창이다.
        bool UsePotAt(Camp fire)
        {
            if (heldItem == null || fire.TakeOutAction() != null) return false;
            var held = HeldType;
            var act = fire.StewFor(held);
            if (act == Camp.StewAct.None) return false;
            if (!HuntInput.InteractTapped || ActionBusy) return true;
            if (act == Camp.StewAct.Install) ActAtFire(fire, SurvivorMotion.Activity.CookPut, () => fire.HangPot(held));
            else ActAtFire(fire, SurvivorMotion.Activity.CookTake, () => fire.SetPotAside(PotSide(fire)));
            return true;
        }

        void OnSetAsideAsked(ProcessStation station)
        {
            foreach (var fire in camps)
            {
                if (fire.Station != station) continue;
                fire.SetPotAside(PotSide(fire));
                fire.Station.ReportUse(ProcessStation.Use.Take);
                return;
            }
        }

        // 냄비를 내려놓을 쪽. 내가 볼 때 불 오른쪽, 왼쪽부터 보고 평평하고 막히지 않은 곳을 고른다. 없으면 오른쪽.
        static readonly int[] SideOrder = { 0, 4, 7, 5, 1, 3, 6, 2 };

        int PotSide(Camp fire)
        {
            var way = fire.Fire - _player.position;
            int right = Mathf.RoundToInt((Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg + 90f) * CookingPot.Sides / 360f);
            foreach (int turn in SideOrder)
            {
                int side = (right + turn + CookingPot.Sides * 2) % CookingPot.Sides;
                var spot = fire.PotSpot(side, out bool level);
                if (level && !ObstacleAt(spot)) return side;
            }
            return (right + CookingPot.Sides * 2) % CookingPot.Sides;
        }

        // ---- 불 옆에 내려놓은 냄비

        const float PotReach = 1.4f;
        readonly InteractOffer potOffer = new InteractOffer(InteractKind.Facility, first: true);
        Camp potHere;

        // 앞에 내려놓은 냄비가 있으면 E로 떠먹거나 챙긴다. E를 썼으면 true.
        bool UseAsidePot()
        {
            potHere = null;
            if (heldItem == null) return false;
            float best = PotReach * PotReach;
            foreach (var fire in camps)
            {
                if (!fire.PotAside) continue;
                var spot = fire.PotSpot(fire.Station.Pot.Side);
                float gap = Gap(spot);
                if (gap >= best || Mathf.Abs(spot.y - _player.position.y) > 1.5f || !Facing(spot, Mathf.Sqrt(gap) - .2f)) continue;
                best = gap;
                potHere = fire;
            }
            if (potHere == null) return false;
            var pot = potHere;
            var at = pot.PotSpot(pot.Station.Pot.Side);
            potOffer.Show(at);
            if (!potOffer.Wins || !HuntInput.InteractTapped || ActionBusy) return false;
            if (!pot.Station.Pot.HasContents)
            {
                ActAtPot(at, pot, pot.PickUpPot);
                return true;
            }
            string no = WhyNotStew();
            if (no != null) camp.Notify(no);
            else ActAtPot(at, pot, () =>
            {
                stewSpot = at;
                if (!pot.TakeBowl()) camp.Notify("지금은 냄비에서 뜰 요리가 없어요");
            });
            return true;
        }

        // 냄비 앞에 앉아 손을 뻗는다. effect는 손이 닿는 순간 부른다.
        void ActAtPot(Vector3 at, Camp fire, System.Action effect)
        {
            const SurvivorMotion.Activity activity = SurvivorMotion.Activity.CookTake;
            if (playerMotion == null || !playerMotion.Has(activity))
            {
                effect();
                return;
            }
            var way = at - _player.position;
            way.y = 0;
            var dir = way.sqrMagnitude > 1e-4f ? way.normalized : _player.forward;
            ActAt(at - dir * .1f, dir, activity, () => PlayOnce(activity, () =>
            {
                // 걸어가 앉는 사이 불이 치워졌을 수 있다(냄비도 같이 없어진다).
                if (!fire.Retired) effect();
            }));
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

        // 뜬 그릇을 삼킨다. 동작이 끊겨도 그릇은 이미 냄비에서 나왔으므로 먹은 것으로 친다.
        void FinishStew()
        {
            if (!stew.HasValue) return;
            var bowl = stew.Value;
            stew = null;
            swallowed = true;
            if (Health.Fainted) return;
            Vitals.Consume(bowl.Hunger, bowl.Thirst);
            Health.Heal(StewRules.Heal);
            hungerStage = Vitals.HungerNoticeStage;
            string text = bowl.Name + " 한 그릇을 먹었어요 (체력 +" + Mathf.RoundToInt(StewRules.Heal) + ", 포만감 +" + Mathf.RoundToInt(bowl.Hunger)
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

using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 모닥불에 거는 냄비와 올려놓는 프라이팬(GDD 5-2 냄비 요리). 냄비를 들고 E로 걸고, 물·재료는 모닥불 창에서 골라 한 번에 넣는다.
    // 다 되면 첫 E가 냄비를 불 옆에 내려놓고(12-28 사용자: 요리가 있어도 모닥불 창이 바로 열리게), 내려놓은 냄비에서 따로 떠먹는다(IslandField.Stew).
    // 상태와 규칙은 Core의 CookingPot, 창은 ProcessStationWindow.Pot, 모습은 CampPotView.
    public sealed partial class Camp
    {
        public enum StewAct { None, Install, SetAside }

        /// <summary>지금 E로 냄비에 할 일. held는 손에 든 것(맨손이면 null).</summary>
        public StewAct StewFor(ResourceType? held)
        {
            var pot = Station.Pot;
            if (Store == null || Retired) return StewAct.None;
            // 굽던 것이 있으면 냄비를 걸 자리가 없다(창에서 꺼낸 뒤에).
            if (!pot.Installed) return held.HasValue && ResourceTypeNames.IsPot(held.Value) && !pot.Aside && Station.AllFree() ? StewAct.Install : StewAct.None;
            // 장작을 들었으면 불부터 살린다.
            return pot.Now == CookingPot.Phase.Done && !(held.HasValue && fire.SpaceFor(held.Value) > 0) ? StewAct.SetAside : StewAct.None;
        }

        string StewHint(ResourceType? held)
        {
            switch (StewFor(held))
            {
                case StewAct.Install: return "[E] " + CookingPot.Word(held.Value, " 걸기", " 올리기");
                case StewAct.SetAside: return "[E] " + Station.Pot.Name + " 옆에 내려놓기";
                default: return null;
            }
        }

        // 냄비 상태 한마디(연료 뒤에 붙임). 냄비가 없으면 빈 글자.
        string StewStatus()
        {
            var pot = Station.Pot;
            if (!pot.Installed) return "";
            // 섬에서 독 열매가 밝혀지기 전에는 알려 주지 않는다(BerryLore).
            string venom = pot.HasPoisonBerry && BerryLore.Known ? "   독 열매가 들어 있다" : "";
            switch (pot.Now)
            {
                case CookingPot.Phase.Filling:
                    return "   " + (pot.Pan ? pot.HasContents ? "요리법대로 재료와 소금을 넣으면 익어요" : "프라이팬이 비었어요 · 열어서 재료를 넣어요"
                        : !pot.HasContents ? "냄비가 비었어요 · 열어서 물과 재료를 넣어요" : pot.Item(CookingPot.WaterSlot).HasValue ? "냄비에 재료를 넣으면 끓어요" : "냄비에 물을 부으면 끓어요") + venom;
                case CookingPot.Phase.Cooking:
                    return "   " + pot.Name + (!fire.Burning ? " · 불이 꺼져 멈췄어요" : pot.Pan ? " 굽는 중" : " 끓는 중") + venom;
                case CookingPot.Phase.Done: return "   " + pot.Name + " 다 됐어요" + venom;
                default: return "";
            }
        }

        /// <summary>손이 불에 닿았다: 든 냄비를 건다. 걸어가는 사이 다른 사람이 걸었으면 하지 않고 false.</summary>
        public bool HangPot(ResourceType? held)
        {
            if (StewFor(held) != StewAct.Install || !Store.TrySpend(new[] { new ResourceCost(held.Value, 1) }, null)) return false;
            // 멀티: 가방에서 먼저 빼고 방장에게 맡긴다. 못 걸면 방장이 돌려준다(석쇠와 같은 길).
            if (ProcessStation.Net != null) ProcessStation.Net.RequestPot(Station, CookingPot.Act.Install, (int)held.Value);
            else Station.Pot.Install(held.Value);
            Notify(CookingPot.Word(held.Value, "를 걸었어요", "을 올렸어요"));
            return true;
        }

        /// <summary>다 된 냄비를 side 쪽 땅에 내려놓는다.</summary>
        public void SetPotAside(int side)
        {
            if (ProcessStation.Net != null) ProcessStation.Net.RequestPot(Station, CookingPot.Act.SetAside, side);
            else Station.Pot.SetAside(side);
        }

        // ---- 내려놓은 냄비

        // 불 가운데에서 냄비까지(m). 돌 테두리 바로 바깥이다. 불 높이와 이만큼 넘게 다르면 땅이 아니라 불과 같은 높이에 둔다(지은 바닥 위).
        const float PotAway = .68f, PotStep = .25f;

        /// <summary>땅 높이를 재는 법(섬이 알려 준다).</summary>
        public System.Func<Vector3, Vector3?> Ground { get; set; }

        public Vector3 PotSpot(int side) => PotSpot(side, out _);

        /// <summary>side 쪽 냄비 자리. level은 거기 땅이 불과 비슷한 높이인지.</summary>
        public Vector3 PotSpot(int side, out bool level)
        {
            var at = fire.Position + Quaternion.Euler(0, side * 360f / CookingPot.Sides, 0) * Vector3.forward * PotAway;
            var land = Ground?.Invoke(at);
            level = land.HasValue && Mathf.Abs(land.Value.y - fire.Position.y) <= PotStep;
            return level ? land.Value : at;
        }

        // 요리 그릇도 땅에 붙인다. 땅 높이가 냄비와 많이 다르면 냄비와 같은 높이에 둔다(지은 바닥 위).
        Vector3 DishSpot(Vector3 pot)
        {
            var at = CampPotView.DishSpot(fire.Position, pot);
            var land = Ground?.Invoke(at);
            return land.HasValue && Mathf.Abs(land.Value.y - pot.y) <= PotStep ? land.Value : at;
        }

        public bool PotAside => !Retired && Station.Pot.Aside;

        /// <summary>내려놓은 냄비에서 지금 E로 할 일.</summary>
        public string AsideHint()
        {
            var pot = Station.Pot;
            if (!pot.HasContents) return "[E] 빈 " + pot.Word() + " 챙기기";
            pot.PerBowl(out float hunger, out float thirst);
            return "[E] " + pot.Name + (pot.Pan ? " 먹기 · " : " 떠먹기 · ") + pot.Left + "그릇 남음   " + (pot.HasPoisonBerry && BerryLore.Known ? "독 열매가 들어 있다"
                : "체력 +" + Mathf.RoundToInt(pot.Heal) + " 포만감 +" + Mathf.RoundToInt(hunger) + " 수분 +" + Mathf.RoundToInt(thirst));
        }

        /// <summary>한 그릇 뜬다. 멀티에서는 방장에게 부탁한다. 뜬 그릇은 <see cref="CookingPot.Served"/>로 온다. 남은 것이 없으면 false.</summary>
        public bool TakeBowl()
        {
            var pot = Station.Pot;
            if (!pot.Aside || pot.Now != CookingPot.Phase.Done) return false;
            if (ProcessStation.Net != null) ProcessStation.Net.RequestPot(Station, CookingPot.Act.Eat, 0);
            else if (pot.TakeBowl(out var bowl)) CookingPot.Serve(bowl);
            return true;
        }

        /// <summary>내려놓은 빈 냄비를 가방에 챙긴다.</summary>
        public void PickUpPot()
        {
            var pot = Station.Pot;
            if (Store == null || !pot.Aside || pot.HasContents) return;
            if (Store.SpaceFor(pot.Kind) < 1)
            {
                Notify("가방이 가득 찼어요");
                return;
            }
            var kind = pot.Kind;
            if (ProcessStation.Net != null) ProcessStation.Net.RequestPot(Station, CookingPot.Act.Remove, 0);
            else if (pot.Remove()) PutInBag(kind, 1);
            Notify("+" + ResourceTypeNames.Korean(kind) + " 1");
        }
    }
}

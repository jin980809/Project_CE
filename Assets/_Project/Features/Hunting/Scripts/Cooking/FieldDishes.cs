using System;
using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 옮기는 요리(<see cref="FieldDish"/>)의 창구. 연료통(EscapeFuel)과 같은 방식: 내 생존자는 Request로 부탁만 하고,
    /// 혼자면 바로, 멀티면 방장이 판정한 결과를 모든 PC가 <see cref="Apply"/>로 적용한다.
    /// </summary>
    public static class FieldDishes
    {
        /// <summary>내 자리 번호. 혼자면 0, 멀티면 LocalMulti가 정한다.</summary>
        public static int LocalSlot { get; set; }

        /// <summary>멀티일 때만 있음(LocalMulti가 넣음).</summary>
        public static IFieldDishNet Net { get; set; }

        /// <summary>방장: 저장본으로 요리를 통째로 바꿨다.</summary>
        public static event Action Restored;

        // 방장(혼자면 나)만 번호를 붙인다. 0은 "없음".
        static long nextId;

        public static FieldDish Find(long id)
        {
            foreach (var dish in FieldDish.All)
                if (dish.Id == id) return dish;
            return null;
        }

        public static FieldDish CarriedBy(int slot)
        {
            foreach (var dish in FieldDish.All)
                if (dish.CarrierSlot == slot) return dish;
            return null;
        }

        /// <summary>내가 들고 있는 요리. 없으면 null.</summary>
        public static FieldDish Mine => CarriedBy(LocalSlot);

        // ---- 부탁 (내 생존자)

        internal static void RequestLift(FieldDish dish)
        {
            if (Net != null) Net.RequestLift(dish.Id);
            else TryLift(dish, LocalSlot);
        }

        internal static void RequestLift(ProcessStation station, int side)
        {
            if (Net != null) Net.RequestLift(station, side);
            else TryLift(station, side, LocalSlot);
        }

        internal static void RequestPutDown(FieldDish dish, Vector3 ground, float yaw)
        {
            if (Net == null)
            {
                dish.SetResting(ground, yaw);
                return;
            }
            // 뗏목은 PC마다 자리가 조금 달라, 뗏목 위면 뗏목 기준 자리로 보낸다.
            var deck = MovingDecks.Under(ground);
            if (deck != null && deck.DeckId != 0)
                Net.RequestPutDown(dish.Id, deck.Deck.InverseTransformPoint(ground), yaw - deck.Deck.eulerAngles.y, deck.DeckId);
            else Net.RequestPutDown(dish.Id, ground, yaw, 0);
        }

        // ---- 판정 (혼자면 나, 멀티면 방장)

        /// <summary>놓인 요리를 slot이 든다. 이미 누가 들었거나 그 사람이 다른 요리를 들고 있으면 false.</summary>
        public static bool TryLift(FieldDish dish, int slot)
        {
            if (dish == null || dish.Carried || dish.Contents == null || CarriedBy(slot) != null) return false;
            dish.SetCarried(slot);
            return true;
        }

        /// <summary>모닥불 옆 요리를 slot이 든다. 그 자리는 비고, 옮기는 요리가 새로 생긴다. 못 들면 null.</summary>
        public static FieldDish TryLift(ProcessStation station, int side, int slot)
        {
            if (station == null || station.Meals == null || CarriedBy(slot) != null) return null;
            var meal = station.Meals.Remove(side);
            if (meal == null) return null;
            var dish = FieldDish.Create(++nextId, meal);
            dish.SetCarried(slot);
            return dish;
        }

        /// <summary>한 그릇 뜬다. 마지막 그릇이면 요리가 없어진다.</summary>
        public static bool TakeBowl(FieldDish dish, out StewBowl bowl)
        {
            bowl = default;
            if (dish == null || dish.Carried || dish.Contents == null || !dish.Contents.TakeBowl(out bowl)) return false;
            if (dish.Contents.Left > 0) dish.Fill(dish.Contents);
            else Remove(dish);
            return true;
        }

        // ---- 적용

        /// <summary>방장이 알려 준 상태로 맞춘다. 없던 요리면 만든다. slot이 -1이면 놓여 있고, deckId가 0이 아니면 ground·yaw는 그 뗏목 기준이다.</summary>
        public static void Apply(long id, Meal meal, int slot, Vector3 ground, float yaw, long deckId)
        {
            var dish = Find(id);
            if (meal == null)
            {
                if (dish != null) Remove(dish);
                return;
            }
            if (dish == null) dish = FieldDish.Create(id, meal);
            else dish.Fill(meal);
            if (slot >= 0) dish.SetCarried(slot);
            else if (deckId != 0) dish.SetOnDeck(deckId, ground, yaw);
            else dish.SetResting(ground, yaw);
        }

        /// <summary>저장본에서 되살린다.</summary>
        internal static void Restore(Meal meal, Vector3 ground, float yaw) => FieldDish.Create(++nextId, meal).SetResting(ground, yaw);

        internal static void RaiseRestored() => Restored?.Invoke();

        public static void Clear()
        {
            foreach (var dish in new List<FieldDish>(FieldDish.All)) Remove(dish);
        }

        // Destroy는 프레임 끝에 일어나므로 목록에서는 바로 뺀다.
        static void Remove(FieldDish dish)
        {
            FieldDish.All.Remove(dish);
            Object.Destroy(dish.gameObject);
        }

        // ---- 놓을 자리

        // 이보다 깊은 물에서는 서 있을 수 없다(IslandField의 헤엄 시작 깊이). 요리는 이만큼(m) 잠겨서 뜬다.
        const float FloatDepth = 1.25f, FloatDraft = .04f;

        /// <summary>at 아래 땅이나 지은 바닥·상 윗면. 깊은 물이면 물 위에 뜬 높이. 못 찾으면 fallback.</summary>
        public static Vector3 GroundUnder(Vector3 at, Vector3 fallback, IWaterMap water, Transform ignore = null)
        {
            var ground = fallback;
            float best = float.MaxValue;
            foreach (var hit in Physics.RaycastAll(at + Vector3.up * 1.5f, Vector3.down, 4f, ~(1 << WorldLayers.Carried), QueryTriggerInteraction.Ignore))
            {
                if (hit.distance >= best || ignore != null && hit.transform.IsChildOf(ignore)) continue;
                best = hit.distance;
                ground = hit.point;
            }
            if (water == null || !water.TryGetPondColumn(ground, out float surface, out float depth) && !water.TryGetWaterColumn(ground, out surface, out depth)) return ground;
            if (depth >= FloatDepth) ground.y = Mathf.Max(ground.y, surface - FloatDraft);
            return ground;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            FieldDish.All.Clear();
            LocalSlot = 0;
            Net = null;
            Restored = null;
            nextId = 0;
        }
    }
}

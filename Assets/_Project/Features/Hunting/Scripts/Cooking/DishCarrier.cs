using ProjectCE.Core;
using ProjectCE.Shared.UI;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 내 생존자가 요리를 두 손으로 들고 옮기는 조작(12-31 사용자: 연료통과 똑같이). 요리 앞에서 E를 길게 누르면 IslandField.Stew가 <see cref="Begin"/>을 부른다.
    /// 들고 있을 때 E: 앞에 내려놓는다. 헤엄치는 깊이에 들어서거나 기절하거나 잠들거나 멧돼지 돌진에 맞으면 남은 그릇 그대로 그 자리에 떨어진다.
    /// 들고 있는 동안은 PlayerFocus.DishHeld를 켠다(연료통과 같은 것이 막히고 같은 만큼 느려진다).
    /// </summary>
    // 연료통(FuelCarrier, -100)처럼 E를 다른 기능보다 먼저 받는다.
    [DefaultExecutionOrder(-99)]
    public sealed class DishCarrier : MonoBehaviour
    {
        // 줍는 동작에서 손이 닿는 시점(동작 길이 대비)과 앞에 내려놓는 거리(m). 연료통과 같은 값.
        const float PickupMoment = .45f, PutDownDistance = .65f;
        // 놓치는 부탁은 방장 답이 올 때까지 되풀이하지 않는다.
        const float DropRetry = .5f;

        IslandField field;
        Animator animator;
        IServedDish lifting;
        FieldDish carried;
        float liftAt, nextDrop, nextFind;

        internal static DishCarrier Attach(IslandField field, GameObject player)
        {
            var carrier = player.AddComponent<DishCarrier>();
            carrier.field = field;
            // 손에 맞추는 것은 몸·팔 자세를 다듬는 모든 LateUpdate 뒤에 해야 한다.
            player.AddComponent<DishHoldLate>().Carrier = carrier;
            return carrier;
        }

        internal void Begin(IServedDish dish)
        {
            lifting = dish;
            var worker = GetComponent<IGatherWorker>();
            liftAt = Time.time + (worker != null ? worker.PlayPickup(dish.Spot) : 0) * PickupMoment;
            PlayerFocus.DishHeld = true;
        }

        void OnDisable()
        {
            lifting = null;
            carried = null;
            PlayerFocus.DishHeld = false;
        }

        void Update()
        {
            carried = FieldDishes.Mine;
            PlayerFocus.DishHeld = carried != null || lifting != null;
            bool falling = PlayerFocus.Swimming || field.IsFainted || field.Dozing || PlayerFocus.FuelCanHeld;
            if (lifting != null)
            {
                if (!falling && Time.time < liftAt) return;
                // 줍는 사이 누가 가져가거나 다 먹었으면 그냥 끝난다.
                if (!falling && lifting.Meal != null)
                {
                    GetComponent<IHeldItem>()?.PutAway();
                    lifting.Lift();
                }
                lifting = null;
                return;
            }
            if (carried == null) return;
            if (falling)
            {
                DropNow();
                return;
            }
            if (!Free || !GameKeys.Pressed(GameAction.Interact)) return;
            PutDown(transform.position + transform.forward * PutDownDistance);
        }

        static bool Free => !PlayerFocus.CursorWanted && !PlayerFocus.Typing && !PlayerFocus.AllyTargeted && !PlayerFocus.AllyHeld;

        /// <summary>든 요리를 발밑에 놓친다. 들고 있지 않으면 아무것도 하지 않는다.</summary>
        internal void DropNow()
        {
            if (FieldDishes.Mine == null || Time.time < nextDrop) return;
            nextDrop = Time.time + DropRetry;
            carried = FieldDishes.Mine;
            PutDown(transform.position);
            GameNotice.Post("요리를 놓쳤어요");
        }

        void PutDown(Vector3 at) =>
            FieldDishes.RequestPutDown(carried, FieldDishes.GroundUnder(at, transform.position, field.WaterMap, transform), transform.eulerAngles.y);

        internal void Hold()
        {
            if (carried == null || carried.CarrierSlot != FieldDishes.LocalSlot) return;
            if (animator == null && Time.time >= nextFind)
            {
                nextFind = Time.time + 1f;
                animator = GetComponentInChildren<Animator>();
            }
            carried.HoldAt(animator, transform);
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || GameUi.Covered || carried == null || !carried.Carried || !Free) return;
            GameUi.WorldKey(carried.Spot + Vector3.up * .3f, label: carried.Contents.Name + " 내려놓기");
        }
    }
}

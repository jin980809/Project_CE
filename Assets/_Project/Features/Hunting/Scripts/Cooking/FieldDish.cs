using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 모닥불 옆에서 들어 옮긴 요리(12-31 사용자: 연료통처럼 두 손으로 들고 옮긴다). 누가 들고 있거나 땅·지은 바닥·뗏목 위에 놓여 있다.
    /// 상태는 <see cref="FieldDishes"/>만 바꾼다. 충돌체가 없어 길이나 뗏목을 막지 않는다.
    /// </summary>
    public sealed class FieldDish : MonoBehaviour, IServedDish
    {
        public static readonly List<FieldDish> All = new List<FieldDish>();

        // 든 자리: 몸 앞으로, 엉덩이뼈 위로(m). 손은 그릇 양옆 가장자리 바로 아래를 받친다.
        const float HoldAhead = .36f, HoldAbove = .1f, StandHips = .95f, RimDrop = .03f;

        public long Id { get; private set; }

        /// <summary>담긴 요리(들고 있어도 있다). 없어졌으면 null.</summary>
        public Meal Contents { get; private set; }

        /// <summary>들고 있는 사람의 자리 번호. 놓여 있으면 -1.</summary>
        public int CarrierSlot { get; private set; } = -1;
        public bool Carried => CarrierSlot >= 0;

        public Vector3 Spot { get; private set; }
        public float Yaw { get; private set; }

        /// <summary>실려 있는 뗏목. 없으면 null.</summary>
        public IMovingDeck Deck => deck is Object alive && alive != null ? deck : null;

        Meal IServedDish.Meal => Carried ? null : Contents;
        bool IServedDish.Gone => Carried;

        IMovingDeck deck;
        // 멀티에서 받은 뗏목 번호. 늦게 들어와 뗏목이 아직 없으면 생길 때까지 찾는다.
        long deckId;
        Vector3 deckLocal;
        float deckYaw;

        DishModel model;
        GameObject body;
        string artId;
        float radius, height;

        internal static FieldDish Create(long id, Meal meal)
        {
            var dish = new GameObject("Dish").AddComponent<FieldDish>();
            dish.transform.localScale = Vector3.one * MealView.Scale;
            dish.Id = id;
            dish.Fill(meal);
            return dish;
        }

        void Awake() => All.Add(this);

        void OnDestroy()
        {
            All.Remove(this);
            Contents = null;
        }

        /// <summary>담긴 것을 바꾼다. 먹은 만큼 줄어 보인다.</summary>
        internal void Fill(Meal meal)
        {
            Contents = meal;
            if (artId != meal.ArtId)
            {
                if (body != null) Destroy(body);
                artId = meal.ArtId;
                body = new GameObject("Model");
                body.transform.SetParent(transform, false);
                model = new DishModel(artId, body.transform);
                Measure();
            }
            model.Show(meal.Left / (float)meal.Bowls);
        }

        // 손을 댈 곳: 그릇의 반지름과 높이. 어느 쪽으로 돌아가 있어도 같게 내 좌표로 잰다.
        void Measure()
        {
            radius = height = 0;
            foreach (var part in body.GetComponentsInChildren<Renderer>(true))
            {
                var b = part.localBounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = transform.InverseTransformPoint(part.transform.TransformPoint(corner));
                    radius = Mathf.Max(radius, Mathf.Abs(p.x));
                    // 고명이 그릇보다 높이 솟을 수 있어 높이는 그릇만 잰다.
                    if (part.name == "Vessel") height = Mathf.Max(height, p.y);
                }
            }
            radius = Mathf.Clamp(radius * MealView.Scale, .08f, .3f);
            height = Mathf.Clamp(height * MealView.Scale, .04f, .2f);
        }

        // ---- 상태 바꾸기 (FieldDishes만 부름)

        internal void SetCarried(int slot)
        {
            CarrierSlot = slot;
            Release();
        }

        internal void SetResting(Vector3 ground, float yaw)
        {
            CarrierSlot = -1;
            Release();
            Place(ground, yaw);
            deck = MovingDecks.Under(ground);
            if (deck == null) return;
            deckLocal = deck.Deck.InverseTransformPoint(ground);
            deckYaw = yaw - deck.Deck.eulerAngles.y;
        }

        /// <summary>뗏목 위에 놓는다. local·yaw는 뗏목 기준.</summary>
        internal void SetOnDeck(long id, Vector3 local, float yaw)
        {
            CarrierSlot = -1;
            Release();
            deckId = id;
            deckLocal = local;
            deckYaw = yaw;
            FollowDeck();
        }

        void Release()
        {
            deck = null;
            deckId = 0;
        }

        void Place(Vector3 ground, float yaw)
        {
            Spot = ground;
            Yaw = yaw;
            transform.SetPositionAndRotation(ground, Quaternion.Euler(0, yaw, 0));
        }

        void LateUpdate()
        {
            if (!Carried) FollowDeck();
        }

        void FollowDeck()
        {
            if (deckId != 0 && Deck == null) deck = MovingDecks.Find(deckId);
            if (Deck is IMovingDeck on) Place(on.Deck.TransformPoint(deckLocal), on.Deck.eulerAngles.y + deckYaw);
        }

        /// <summary>두 손으로 몸 앞에 받쳐 든다. 몸·팔 자세를 다듬는 코드가 모두 끝난 뒤(LateUpdate 맨 뒤) 매 프레임 부른다.</summary>
        public void HoldAt(Animator animator, Transform holder)
        {
            var facing = Quaternion.Euler(0, holder.eulerAngles.y, 0);
            var hips = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
            // 걷는 동안 몸과 같이 살짝 오르내리게 엉덩이뼈 높이를 따른다.
            var waist = holder.position;
            waist.y = hips != null ? hips.position.y : waist.y + StandHips;
            Place(waist + facing * Vector3.forward * HoldAhead + Vector3.up * HoldAbove, holder.eulerAngles.y);
            if (hips == null) return;
            var rim = Spot + Vector3.up * Mathf.Max(0, height - RimDrop);
            var side = facing * Vector3.right;
            ArmReach.Reach(animator, true, rim - side * radius, facing * new Vector3(-.6f, -1, -.3f));
            ArmReach.Reach(animator, false, rim + side * radius, facing * new Vector3(.6f, -1, -.3f));
        }

        // ---- 먹기·들기

        public bool TakeBowl()
        {
            if (Carried || Contents == null) return false;
            if (FieldDishes.Net != null) FieldDishes.Net.RequestBowl(Id);
            else if (FieldDishes.TakeBowl(this, out var bowl)) Meal.Serve(bowl);
            return true;
        }

        public void Lift() => FieldDishes.RequestLift(this);
    }
}

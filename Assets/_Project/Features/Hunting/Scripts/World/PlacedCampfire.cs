using System;
using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Features.Inventory;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 모닥불 세트로 피운 모닥불을 도끼로 회수할 수 있게 한다(12-28 사용자, 불이 켜져 있어도 됨). 본진 모닥불에는 붙이지 않는다.
    /// 세트를 만들 때 든 재료를 돌려주고, 굽던 음식과 물은 바닥에 쏟는다. 넣어 둔 땔감은 이미 타던 것이라 돌려주지 않는다.
    /// 아웃라인이 불꽃까지 두르지 않게 화덕 모양(돌·장작)에 붙인다.
    /// </summary>
    public sealed class PlacedCampfire : MonoBehaviour, ILookDemolishable
    {
        static readonly ResourceCost[] Refund = { new ResourceCost(ResourceType.CampfireKit, 1) };
        static readonly List<PlacedCampfire> Placed = new List<PlacedCampfire>();
        // 쏟는 높이(m).
        const float SpillHeight = .5f;

        IslandField field;
        Camp camp;
        Bounds? bounds;

        public static IReadOnlyList<PlacedCampfire> All => Placed;

        /// <summary>이 PC에서 모닥불을 회수했다. 멀티에서 방장이 모두에게 알리는 데 쓴다.</summary>
        public static event Action<FireSource> Reclaimed;

        /// <summary>동기화 번호(모든 PC에서 같음). 굽는 칸과 같은 번호를 쓴다. 0 = 아직 없음.</summary>
        public long NetId => camp != null ? camp.Station.NetId : 0;

        public string DisplayName => "모닥불";
        public Vector3 Position => camp != null ? camp.Fire : transform.position;

        public Bounds LookBounds
        {
            get
            {
                if (bounds.HasValue) return bounds.Value;
                var box = new Bounds(Position, Vector3.zero);
                foreach (var part in GetComponentsInChildren<Renderer>()) box.Encapsulate(part.bounds);
                bounds = box;
                return box;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetRegistry()
        {
            Placed.Clear();
            Reclaimed = null;
        }

        internal void Setup(IslandField owner, Camp fire)
        {
            field = owner;
            camp = fire;
        }

        void OnEnable()
        {
            Placed.Add(this);
            LookDemolishables.Add(this);
        }

        void OnDisable()
        {
            Placed.Remove(this);
            LookDemolishables.Remove(this);
        }

        // 화덕 가장자리까지 수평 거리.
        public float DistanceTo(Vector3 position)
        {
            var gap = position - Position;
            if (Mathf.Abs(gap.y) >= 2.5f) return float.MaxValue;
            gap.y = 0;
            var size = LookBounds.extents;
            return Mathf.Max(0, gap.magnitude - Mathf.Min(size.x, size.z));
        }

        public void SetHighlight(bool highlighted) => PropTint.Set(gameObject, highlighted);

        public IReadOnlyList<ResourceCost> Demolish()
        {
            if (camp == null || camp.Retired) return Array.Empty<ResourceCost>();
            var fire = camp.Source;
            var from = Position + Vector3.up * SpillHeight;
            int i = 0;
            var contents = camp.TakeContents();
            var refund = new List<ResourceCost>(Refund);
            // 냄비: 끓이기 전에 넣어 둔 것은 쏟고, 끓인 요리는 사라진다. 돌은 일부만 돌려준다(GDD 5-2).
            camp.Station.Pot.Dismantle(contents, refund);
            foreach (var item in contents)
            {
                var way = Quaternion.Euler(0, i++ * 70f, 0) * Vector3.forward;
                GroundItem.Spawn(item.Type, item.Amount, from + way * .2f, way * 1.6f + Vector3.up * 2.4f);
            }
            field.RemoveCampfire(fire);
            Reclaimed?.Invoke(fire);
            return Salvage.Breakdown(refund);
        }
    }
}

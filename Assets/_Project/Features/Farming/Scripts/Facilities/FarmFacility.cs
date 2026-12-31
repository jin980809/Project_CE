using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Farming
{
    /// <summary>먹이통을 다른 시설처럼 도끼로 회수하고 길을 막게 하는 부분. 안에 든 먹이도 함께 돌려준다.</summary>
    [DisallowMultipleComponent]
    public sealed class FarmFacility : MonoBehaviour, IDemolishable
    {
        public FarmThing Thing { get; private set; }
        public string DisplayName => "먹이통";
        public Vector3 Position => transform.position;

        internal void Set(FarmThing thing)
        {
            Thing = thing;
            var box = gameObject.AddComponent<BoxCollider>();
            box.size = FarmModels.TroughSize;
            box.center = Vector3.up * FarmModels.TroughSize.y * .5f;
        }

        /// <summary>가장자리에서 position까지 수평 거리. 층이 다르면 아주 멀다고 본다.</summary>
        public float DistanceTo(Vector3 position)
        {
            var local = transform.InverseTransformPoint(position);
            return Mathf.Abs(local.y) >= 2.5f ? float.MaxValue : EdgeGap(local, FarmModels.TroughSize);
        }

        internal static float EdgeGap(Vector3 local, Vector3 size) =>
            new Vector2(Mathf.Max(0, Mathf.Abs(local.x) - size.x * .5f), Mathf.Max(0, Mathf.Abs(local.z) - size.z * .5f)).magnitude;

        // 회수할 것의 테두리는 건설 쪽이 그린다(OutlineMarker).
        public void SetHighlight(bool highlighted)
        {
        }

        public IReadOnlyList<ResourceCost> Demolish() => FarmField.Demolish(Thing);
    }
}

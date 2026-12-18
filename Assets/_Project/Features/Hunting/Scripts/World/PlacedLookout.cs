using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 세워 둔 정찰 망루를 도끼로 회수할 수 있게 한다(12-15 사용자). 오르내리기·저장·멀티 알림은 같은 오브젝트의 FieldLadder가 맡고,
    /// 여기서는 작업대·상자처럼 건설 쪽이 찾는 IDemolishable만 맡는다. 보통 사다리는 예전처럼 맨손 우클릭으로 회수한다.
    /// </summary>
    public sealed class PlacedLookout : MonoBehaviour, IDemolishable
    {
        // 제작 재료(통나무 8·통나무 묶음 2·줄 4·사다리 1)의 절반. 내림이라 사다리는 돌려받지 않는다.
        static readonly ResourceCost[] Refund =
        {
            new ResourceCost(ResourceType.Wood, 4), new ResourceCost(ResourceType.BoardKit, 1), new ResourceCost(ResourceType.Rope, 2),
        };

        FieldLadder ladder;

        public FieldLadder Ladder => ladder != null ? ladder : ladder = GetComponent<FieldLadder>();
        public string DisplayName => "정찰 망루";
        public Vector3 Position => transform.position;

        // 다리 네 개와 앞 사다리를 둘러싼 네모의 가장자리까지 수평 거리. 망루 위에 올라가 있으면 닿지 않는다(밟고 선 채로 없애지 않게).
        public float DistanceTo(Vector3 position)
        {
            var local = transform.InverseTransformPoint(position);
            if (Mathf.Abs(local.y) >= 2.5f) return float.MaxValue;
            float half = LookoutBuilder.HalfWidth, back = LookoutBuilder.BackEdge;
            float x = Mathf.Max(0f, Mathf.Abs(local.x) - half), z = Mathf.Max(0f, Mathf.Max(local.z, back - local.z));
            return new Vector2(x, z).magnitude;
        }

        public void SetHighlight(bool highlighted) => PropTint.Set(gameObject, highlighted);

        public IReadOnlyList<ResourceCost> Demolish()
        {
            Ladder.Demolish();
            return Refund;
        }
    }
}

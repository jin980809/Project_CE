using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Escape
{
    /// <summary>
    /// 비행기 모델을 수리 단계(<see cref="EscapeFuel.Stage"/>)에 맞춰 바꾼다: 부서짐 → 고치는 중(통 1개) → 고침(통 2개).
    /// 섬 생성이 세 모델을 같은 자리에 놓고 <see cref="EscapeSites"/>에 알려 두며, <see cref="EscapeWorld"/>가 섬 루트에 붙인다.
    /// 단계는 넣은 통 개수에서 매번 계산하므로 늦게 들어온 사람도 같은 모델을 본다.
    /// 부러진 날개 자리(기장이 고치러 가는 곳)도 여기서 알려 준다.
    /// </summary>
    public sealed class EscapePlane : MonoBehaviour
    {
        public static EscapePlane Current { get; private set; }

        private PlaneStage _shown = (PlaneStage)(-1);
        private bool _hasWing;
        private Vector3 _wing;

        /// <summary>부러진 날개 자리(세계 좌표, 높이는 모델 원점). 비행기가 없으면 false.</summary>
        public bool TryGetWing(out Vector3 wing)
        {
            wing = _wing;
            return _hasWing;
        }

        // 꺼진 모델은 렌더러 범위가 비므로, 부서진 모델이 켜져 있는 처음에 한 번 잰다.
        private static bool FindWing(out Vector3 wing)
        {
            wing = default;
            var plane = EscapeSites.PlaneDamaged;
            if (plane == null) return false;
            // 부서진 쪽은 모델 -X(섬 생성이 캠프 쪽을 보게 돌려 둠). 렌더러를 모두 감싼 범위에서 -X 끝을 찾는다.
            var t = plane.transform;
            float minX = 0f;
            bool any = false;
            foreach (var r in plane.GetComponentsInChildren<Renderer>(true))
            {
                var b = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                    float x = t.InverseTransformPoint(corner).x * t.lossyScale.x;
                    if (!any || x < minX) minX = x;
                    any = true;
                }
            }
            if (!any) return false;
            // 날개 끝보다 조금 안쪽(부러진 자리)을 본다.
            var right = t.right;
            right.y = 0f;
            wing = t.position + right.normalized * (minX * .8f);
            return true;
        }

        private void Awake()
        {
            Current = this;
            _hasWing = FindWing(out _wing);
        }

        private void OnDestroy()
        {
            if (Current == this) Current = null;
        }

        private void Update()
        {
            var stage = EscapeFuel.Stage;
            if (stage == _shown) return;
            _shown = stage;
            // 바꿀 모델이 없으면(임시 동체 조각 등) 부서진 모델을 그대로 둔다.
            var repairing = EscapeSites.PlaneRepairing;
            var repaired = EscapeSites.PlaneRepaired;
            GameObject show = stage == PlaneStage.Repaired && repaired != null ? repaired
                : stage >= PlaneStage.Repairing && repairing != null ? repairing
                : EscapeSites.PlaneDamaged;
            Set(EscapeSites.PlaneDamaged, show);
            Set(repairing, show);
            Set(repaired, show);
            Debug.Log("[Escape] 비행기 단계: " + stage + " (연료통 " + EscapeFuel.CansPoured + "개) → 켠 모델: " + (show != null ? show.name : "없음")
                + (repairing == null && stage == PlaneStage.Repairing ? " / 고치는 중 모델이 섬에 없음(프로필 RepairingPlanePrefab 확인)" : ""));
        }

        private static void Set(GameObject model, GameObject show)
        {
            if (model != null && model.activeSelf != (model == show)) model.SetActive(model == show);
        }
    }
}

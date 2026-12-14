using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 섬 생성이 정한 사다리 자리(큰 나무 발판, 절벽 고원, 큰 바위). 켜져 있는 동안 Core의 LadderAnchors에 들어가 있어,
    /// 사다리를 가진 사람이 다가가면 이 자리에 놓을 수 있습니다. 씬에 배치된 섬에도 그대로 남아 Play에서 다시 들어갑니다.
    /// 값은 월드 좌표라 섬을 옮기면 다시 만들어야 합니다(섬은 툴로만 만듦).
    /// </summary>
    public sealed class LadderAnchorMarker : MonoBehaviour
    {
        [SerializeField] private Vector3 _foot;
        [SerializeField] private Vector3 _top;
        [SerializeField] private Vector3 _landing;
        [SerializeField] private Vector3 _front;

        public void Set(Vector3 foot, Vector3 top, Vector3 landing, Vector3 front)
        {
            _foot = foot;
            _top = top;
            _landing = landing;
            front.y = 0f;
            _front = front.sqrMagnitude > 1e-4f ? front.normalized : Vector3.forward;
            if (isActiveAndEnabled) Register();
        }

        private void OnEnable() => Register();

        private void OnDisable() => LadderAnchors.Remove(this);

        private void Register()
        {
            if (_front == Vector3.zero) return;
            LadderAnchors.Add(this, new LadderAnchor { Foot = _foot, Top = _top, Landing = _landing, Front = _front });
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.9f, 0.7f, 0.2f);
            Gizmos.DrawLine(_foot, _top);
            Gizmos.DrawWireSphere(_landing, 0.4f);
        }
    }
}

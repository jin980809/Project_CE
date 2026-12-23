using ProjectCE.Features.Hunting;
using UnityEngine;

namespace ProjectCE.Features.Dock
{
    /// <summary>
    /// 모델에 이미 그려져 있는 사다리(다이빙대)를 섬의 사다리(FieldLadder)처럼 잡고 오를 수 있게 한다.
    /// 이 오브젝트의 자리가 사다리 발, 앞(+Z)이 매달리는 사람 쪽이다.
    /// </summary>
    public sealed class DockLadder : MonoBehaviour
    {
        [Tooltip("발에서 맨 위 가로대까지(m)")]
        [SerializeField, Min(.5f)] private float _length = 2f;
        [Tooltip("꼭대기에서 올라서는 자리")]
        [SerializeField] private Transform _landing;

        private FieldLadder _ladder;

        private void Start()
        {
            if (_landing == null) return;
            _ladder = FieldLadder.Build(transform.position, transform.rotation, _length, 0f, _landing.position);
            // 사다리는 부두 모델에 그려져 있으니 새로 짠 모양은 감춘다.
            foreach (var part in _ladder.GetComponentsInChildren<Renderer>()) part.enabled = false;
        }

        private void OnDestroy()
        {
            if (_ladder != null) _ladder.Demolish();
        }
    }
}

using ProjectCE.Features.Hunting;
using UnityEngine;

namespace ProjectCE.Features.Dock
{
    /// <summary>
    /// 선착장에 처음부터 서 있는 사다리(다이빙대). 섬의 사다리(FieldLadder)를 그대로 세워 모양과 오르는 법이 같다.
    /// 이 오브젝트의 자리가 사다리 발, 앞(+Z)이 매달리는 사람 쪽이다.
    /// </summary>
    public sealed class DockLadder : MonoBehaviour
    {
        [Tooltip("발에서 꼭대기 가장자리까지, 기운 방향으로(m)")]
        [SerializeField, Min(.5f)] private float _length = 2f;
        [Tooltip("기운 각도(°, 0이면 똑바로 섬)")]
        [SerializeField, Range(0f, 30f)] private float _lean;
        [Tooltip("꼭대기에서 올라서는 자리")]
        [SerializeField] private Transform _landing;

        private FieldLadder _ladder;

        private void Start()
        {
            if (_landing == null) return;
            _ladder = FieldLadder.Build(transform.position, transform.rotation, _length, _lean, _landing.position);
        }

        private void OnDestroy()
        {
            if (_ladder != null) _ladder.Demolish();
        }
    }
}

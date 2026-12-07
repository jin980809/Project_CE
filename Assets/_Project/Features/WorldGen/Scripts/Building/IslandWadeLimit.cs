using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 플레이어가 섬 지형 밖으로 나가지 못하게 합니다. 지형 범위를 벗어나면 직전 위치로 되돌립니다.
    /// 깊은 물은 이제 수영(IslandField)이 맡으므로 수심으로는 막지 않습니다. 수심으로 막으면 수영 시작 깊이에 닿기 전에 되돌려진다.
    /// 플레이어 오브젝트에 붙입니다. 섬이 없는 씬에서는 아무것도 하지 않습니다.
    /// </summary>
    public sealed class IslandWadeLimit : MonoBehaviour
    {
        private CharacterController _controller;
        private Vector3 _lastSafe;
        private bool _hasSafe;

        private void Awake() => _controller = GetComponent<CharacterController>();

        private void LateUpdate()
        {
            var world = IslandWorld.Current;
            if (world == null || world.Map == null) return;
            Vector3 p = transform.position;
            if (world.Map.Field.Contains(p.x, p.z))
            {
                _lastSafe = p;
                _hasSafe = true;
                return;
            }
            if (!_hasSafe) return;
            // 생존자 몸(CharacterController)은 IslandField가 Start에서 붙이므로 Awake 때는 없을 수 있다. 되돌릴 때 다시 찾는다.
            if (_controller == null) _controller = GetComponent<CharacterController>();
            if (_controller != null) _controller.enabled = false;
            transform.position = new Vector3(_lastSafe.x, p.y, _lastSafe.z);
            if (_controller != null) _controller.enabled = true;
        }
    }
}

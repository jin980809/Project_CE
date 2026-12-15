using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 생존자 몸(CharacterController)이 Move 중에 실제로 닿은 발밑 면(12-15).
    /// 미끄러짐 판정은 아래로 쏘는 레이·쓸기로는 몸 옆에 붙은 거의 수직인 벽을 못 맞혀서(벽에 선 채 다시 뛸 수 있었음),
    /// 몸이 부딪힌 면을 그대로 받아 쓴다. CharacterController와 같은 오브젝트에 있어야 OnControllerColliderHit를 받는다.
    /// </summary>
    public sealed class BodyContact : MonoBehaviour
    {
        private CharacterController _body;

        /// <summary>마지막 Clear 뒤 몸 아래쪽(아래 반구)으로 닿은 면이 있는지.</summary>
        public bool HasGround { get; private set; }
        /// <summary>그중 가장 위를 향한(가장 설 만한) 면의 법선과 충돌체.</summary>
        public Vector3 GroundNormal { get; private set; } = Vector3.up;
        public Collider GroundCollider { get; private set; }

        public void Clear()
        {
            HasGround = false;
            GroundNormal = Vector3.up;
            GroundCollider = null;
        }

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (_body == null) _body = GetComponent<CharacterController>();
            if (_body == null) return;
            // 아래 반구(발 쪽 둥근 부분)에 닿은 것만 발밑으로 본다. 옆·머리에 닿은 것은 벽·천장이다.
            float bottomCenter = transform.position.y + _body.center.y - _body.height * .5f + _body.radius;
            if (hit.point.y > bottomCenter + .01f) return;
            // 두 면에 같이 닿으면 설 만한 쪽을 쓴다(V자 틈에서 한쪽이 평평하면 서 있게).
            if (HasGround && hit.normal.y <= GroundNormal.y) return;
            HasGround = true;
            GroundNormal = hit.normal;
            GroundCollider = hit.collider;
        }
    }
}

using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 날아가는 화살·던진 창 뒤에 남는 흰 궤적(12-14 사용자 요청). 자루 끝을 따라가고, 박히거나 사라지면 그 자리에서 옅어져 없어진다.
    /// 화살의 자식으로 두지 않는다: 박힌 짐승을 따라 흔들리거나 화살이 지워질 때 궤적까지 뚝 끊기지 않게.
    /// </summary>
    public sealed class ShotTrail : MonoBehaviour
    {
        // 박힌 순간 자리가 크게 튀면(바닥에 눕힌 창 등) 궤적을 잇지 않는다.
        const float MaxJoin = 3f;
        static readonly Color Near = new Color(1f, .97f, .88f, .75f), Far = new Color(1f, .97f, .88f, 0f);
        static Material material;

        Transform body;
        System.Func<bool> flying;
        TrailRenderer trail;

        /// <summary>body(자루 끝이 원점)를 flying이 참인 동안 따라간다. seconds는 꼬리가 남는 시간, width는 굵기(m).</summary>
        public static void Follow(Transform body, System.Func<bool> flying, float seconds, float width)
        {
            // 쏘자마자 박혔으면 남길 궤적이 없다.
            if (body == null || !flying()) return;
            if (material == null)
            {
                var shader = Resources.Load<Shader>("Hunting/Shaders/ShotTrail");
                if (shader == null) return;
                material = new Material(shader) { name = "Shot trail" };
            }
            var go = new GameObject("Shot trail");
            go.transform.position = body.position;
            var made = go.AddComponent<ShotTrail>();
            made.body = body;
            made.flying = flying;
            var t = made.trail = go.AddComponent<TrailRenderer>();
            t.sharedMaterial = material;
            t.time = seconds;
            t.minVertexDistance = .1f;
            t.widthCurve = new AnimationCurve(new Keyframe(0, width), new Keyframe(1, width * .25f));
            t.startColor = Near;
            t.endColor = Far;
            t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            t.receiveShadows = false;
        }

        void LateUpdate()
        {
            if (body != null && (body.position - transform.position).sqrMagnitude < MaxJoin * MaxJoin || body != null && flying())
                transform.position = body.position;
            if (body != null && flying()) return;
            // 이번 자리까지 그린 뒤 멈추고, 남은 꼬리가 사라지면 치운다.
            enabled = false;
            Destroy(gameObject, trail.time + .1f);
        }
    }
}

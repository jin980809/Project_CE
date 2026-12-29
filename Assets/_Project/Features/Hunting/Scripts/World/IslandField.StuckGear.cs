using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 나무·바위·땅·구조물에 박힌 화살과 창(12-15 사용자): 박혀 있던 것이 없어지면(나무가 쓰러짐, 바위가 깨짐, 땅을 팜, 구조물을 치움, 문이 열림) 아래로 떨어져 눕는다.
    // 예전에는 허공에 그대로 떠 있었고, 높이 박힌 것은 손이 닿지 않아 되찾을 수 없었다.
    // - 박힌 자리 둘레에 충돌체가 남아 있는지로 본다. 바위는 깨질 때마다 충돌체가 바뀌므로 처음 맞은 충돌체를 기억하는 것으로는 안 된다.
    // - 로컬 멀티: 창은 주인 PC가 정해 떨어질 자리를 알리고(SpearSettled), 받은 PC는 그 자리로 떨어뜨린다(SettleRemote).
    //   다른 사람 화살은 몇 초 뒤 사라지므로 각 PC가 스스로 떨어뜨린다.
    public sealed partial class IslandField
    {
        // 살피는 간격(초), 이만큼 잇달아 비어 있으면 없어졌다고 본다(바위 모양을 바꾸는 순간을 잘못 보지 않게).
        const float PerchEvery = .15f;
        const int PerchMisses = 2;
        // 박힌 자리에서 이 반지름(m) 안에 남은 것이 있으면 아직 박혀 있다.
        const float PerchRadius = .12f;
        // 이보다 먼(m) 것은 살피지 않는다. 가까이 가면 그때 떨어진다.
        const float PerchRange = 60f;
        // 누울 때 그루터기에 파묻히지 않게 박혔던 면에서 떼는 거리, 떨어질 바닥을 찾는 깊이, 화살이 눕는 높이(m).
        const float FallGap = .15f, FallReach = 60f, ArrowLieHeight = .02f;

        sealed class Perch
        {
            // 박힌 자리(면 위). held: 그 자리에 정말 무언가 있는 것을 한 번은 봤다. 본 적이 없으면 떨어뜨리지 않는다.
            public Vector3 at;
            public bool held;
            public int misses;
            // 떨어지는 중: from에서 to로 seconds 동안.
            public bool falling;
            public Pose from, to;
            public float time, seconds;
        }

        readonly Collider[] perchHits = new Collider[16];
        float nextPerch;

        // FlyArrows·FlySpears 다음에 부른다.
        void TickStuckGear(float dt)
        {
            nextPerch -= dt;
            bool look = nextPerch <= 0f;
            if (look) nextPerch = PerchEvery;
            foreach (var a in arrows)
                if (a.stuck && a.perch != null && a.body && a.body.parent == null)
                    a.perch = TickPerch(a.perch, a.body, Archer.ArrowLength, ArrowLieHeight, look, out _);
            foreach (var s in spears)
            {
                if (!s.stuck || s.perch == null || !s.body || s.host != null) continue;
                s.perch = TickPerch(s.perch, s.body, SurvivorBlade.Length, SpearLieHeight, look && !s.ghost, out bool dropped);
                if (!dropped) continue;
                s.tip = s.perch.to.position + s.perch.to.rotation * Vector3.forward * SurvivorBlade.Length;
                NotifySpearSettled(s);
            }
        }

        // 떨어지는 중이면 옮기고, 아니면 박힌 자리를 살핀다. 더 볼 것이 없으면 null. dropped: 이번에 떨어지기 시작했다.
        Perch TickPerch(Perch perch, Transform body, float length, float lie, bool look, out bool dropped)
        {
            dropped = false;
            if (perch.falling)
            {
                perch.time += Time.deltaTime;
                float t = perch.seconds > 0f ? Mathf.Clamp01(perch.time / perch.seconds) : 1f;
                body.SetPositionAndRotation(Vector3.Lerp(perch.from.position, perch.to.position, t * t), Quaternion.Slerp(perch.from.rotation, perch.to.rotation, t));
                if (t >= 1f) perch.falling = perch.held = false;
                return perch;
            }
            if (!look || (perch.at - _player.position).sqrMagnitude > PerchRange * PerchRange) return perch;
            if (StillThere(perch.at))
            {
                perch.held = true;
                perch.misses = 0;
                return perch;
            }
            if (!perch.held) return null;
            if (++perch.misses < PerchMisses) return perch;
            if (!FindRest(perch.at, body, length, lie, out var rest, out var floor)) return null;
            // 떨어진 곳도 다시 살핀다(바위 위에 떨어졌는데 그 바위도 캘 수 있다).
            dropped = true;
            return FallTo(body, rest, floor);
        }

        static Perch FallTo(Transform body, Pose rest, Vector3 floor) => new Perch
        {
            at = floor,
            falling = true,
            from = new Pose(body.position, body.rotation),
            to = rest,
            seconds = Mathf.Sqrt(2f * Mathf.Max(0f, body.position.y - rest.position.y) / -Physics.gravity.y),
        };

        bool StillThere(Vector3 at)
        {
            int count = Physics.OverlapSphereNonAlloc(at, PerchRadius, perchHits, SurfaceProbe.Mask | world.GroundMask | world.ObstacleMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (!(perchHits[i] is CharacterController) && perchHits[i].attachedRigidbody == null) return true;
            return false;
        }

        // 아래에서 처음 닿는 바닥에, 날아간 쪽을 보고 바닥 기울기에 맞춰 눕는 자세.
        bool FindRest(Vector3 at, Transform body, float length, float lie, out Pose rest, out Vector3 floor)
        {
            rest = default;
            floor = default;
            var flat = Flat(body.forward);
            if (flat.sqrMagnitude < .01f) flat = Flat(body.up);
            flat.Normalize();
            var above = at - flat * (length * .5f + FallGap) + Vector3.up * .1f;
            // 옆 자리가 비탈 속이면 아래에 닿는 것이 없다. 그때는 박혔던 자리에서 바로 내려 본다.
            if (!SurfaceProbe.Cast(above, new Ray(above, Vector3.down), FallReach, out var hit)
                && !SurfaceProbe.Cast(at, new Ray(at, Vector3.down), FallReach, out hit)) return false;
            var normal = hit.Normal.y > .3f ? hit.Normal : Vector3.up;
            var along = Vector3.ProjectOnPlane(flat, normal).normalized;
            floor = hit.Point;
            rest = new Pose(floor + normal * lie - along * (length * .5f), Quaternion.LookRotation(along, normal));
            return true;
        }
    }
}

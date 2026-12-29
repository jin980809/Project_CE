using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // Runs a short distance between pauses. The same ground and obstacle meshes drive the
    // survivor, rabbits and rats, including after the island is reshaped.
    public sealed class FieldRat : System.IDisposable
    {
        // Arrow target along the body at model scale 1 (the FBX is in metres): rump, snout and body radius.
        static readonly Vector3 Rump = new Vector3(0, .040f, -.075f), Snout = new Vector3(0, .045f, .130f);
        const float BodyRadius = .045f;
        // Probes for a new heading: the usual run-up first, then a short one to back out of a narrow gap.
        static readonly float[] Probes = { .35f, .12f };
        // How long a rat may keep failing to move before it is put on the nearest open ground.
        const float StuckSeconds = 1.5f;
        // What a hit adds to the ragdoll: kept running speed, push along the arrow, a small hop, a roll (radians per second)
        // and a blow on the trunk where it struck. Smaller than for a rabbit, as a rat is much lighter.
        const float KeptSpeed = .7f, KnockSpeed = 1.2f, KnockHop = .4f, RollSpin = 8, KnockImpulse = .06f;
        // Held by the tail: how short the cord ends up, how fast it is pulled in, and how quickly the hook follows the hand or belt.
        // The cord is pulled in fast, so the tail end is in the fingers almost at once.
        const float GripLength = .002f, GripSpeed = 4, FollowRate = 140;
        // Physics steps do not line up with frames, so each step aims at where the hand will be by then (as in Belt).
        const float MaxLead = .05f;
        // A missed arrow landing close by sends it running for this long, away from where the arrow struck.
        const float ScareSeconds = 2;
        // 놀라 달아나는 동안 생존자가 이만큼(m) 안에서 보이면 화살 자리 대신 생존자에게서 달아난다(달아나는 쥐가 생존자를 피하는 거리와 같음).
        const float ScareSpot = 4.2f;

        readonly IslandField island;
        readonly Transform body;
        readonly FieldMotion motion;
        readonly RatRagdoll ragdoll;
        Vector3 heading;
        float timer, phase, clock, weight, stuck;
        bool moving, fleeing, blocked;
        Vector3 velocity, scareFrom, holdAt, holdVelocity;
        float holdSampled;
        // Fastened to the belt by the trunk: the frame it is held in (forward toward the head, up toward the back),
        // and how far it has eased in from the pose it had when it was fastened.
        bool pinned;
        Quaternion pinFrame = Quaternion.identity;
        float pinBlend;
        const float PinSeconds = .25f;
        float scare, cord;
        bool settled;
        Rigidbody hook;

        public bool Dead { get; private set; }
        public Transform Body => body;
        public Vector3 Tail => body.TransformPoint(Rump);
        public Vector3 Nose => body.TransformPoint(Snout);
        public float Radius => BodyRadius * body.lossyScale.z;
        public bool Carried { get; private set; }
        // A dead rat on the ground, which can be picked up.
        public bool Lying => Dead && !Carried;
        public Vector3 TailTip => ragdoll.TailTip;
        public Vector3 Center => ragdoll.Center;

        /// <summary>쓰러져 얼어 있는 몸 밑을 팠을 때(12-11): 몸을 깨워 구덩이로 떨어지게 한다. 멈추면 Tick이 다시 얼린다.</summary>
        public void Unsettle()
        {
            if (!Lying || !settled) return;
            settled = false;
            ragdoll.Wake();
        }
        public Transform Nearest(Vector3 point) => ragdoll.Nearest(point);

        // ---- 로컬 멀티: 참가자 화면에서는 방장이 보낸 위치를 따라가기만 한다(IslandField.Net.cs).
        public long NetId { get; set; }
        Vector3 netPos;
        Quaternion netRot;
        bool netSet;
        const float FollowSharpness = 12, SnapDistance = 4;

        /// <summary>방장 쪽 위치·방향. 다음 Follow부터 그쪽으로 부드럽게 옮긴다.</summary>
        public void SetTarget(Vector3 position, Quaternion rotation)
        {
            netPos = position;
            netRot = rotation;
            if (!netSet) body.SetPositionAndRotation(position, rotation);
            netSet = true;
        }

        /// <summary>살아 있는 동안 Tick 대신 부른다. 움직인 거리만큼 종종걸음 애니메이션을 넘긴다.</summary>
        public void Follow(float dt)
        {
            if (Dead || dt <= 0) return;
            clock += dt;
            var before = body.position;
            if (netSet)
            {
                float k = 1 - Mathf.Exp(-FollowSharpness * dt);
                body.position = (netPos - before).sqrMagnitude > SnapDistance * SnapDistance ? netPos : Vector3.Lerp(before, netPos, k);
                body.rotation = Quaternion.Slerp(body.rotation, netRot, k);
            }
            var moved = body.position - before;
            velocity = moved / dt;
            moved.y = 0;
            float travel = moved.magnitude;
            moving = travel / dt > .15f;
            fleeing = travel / dt > 1.5f;
            phase = Mathf.Repeat(phase + travel / ((fleeing ? .33f : .20f) * body.lossyScale.z), 1);
            weight = Mathf.MoveTowards(weight, moving ? 1 : 0, dt * 12);
            motion.Pose(clock, phase, weight);
        }

        public FieldRat(IslandField island, Transform body, GameObject model, float delay, PhysicsMaterial surface)
        {
            this.island = island;
            this.body = body;
            // Built before the first clip poses the skeleton, so the joint limits match the rest pose.
            ragdoll = new RatRagdoll(body, surface);
            heading = Vector3.ProjectOnPlane(body.forward, Vector3.up).normalized;
            timer = delay;
            clock = delay;
            motion = new FieldMotion(model, "FieldRat", "Sniff", "Scurry");
        }

        bool Choose(Vector3 wanted)
        {
            float side = Random.value < .5f ? 1 : -1;
            foreach (float probe in Probes)
                for (int i = 0; i < 12; i++)
                {
                    float offset = ((i + 1) / 2) * 30 * side * (i % 2 == 0 ? 1 : -1);
                    var way = Quaternion.Euler(0, offset, 0) * wanted;
                    if (!island.RatStep(body.position, way, probe, out _, out _)) continue;
                    heading = way;
                    return true;
                }
            return false;
        }

        // From here on the rat is a physics ragdoll: it keeps its speed, takes the blow of the arrow and hangs loose.
        public void Kill(Vector3 blow, Vector3 point)
        {
            if (Dead) return;
            Dead = true;
            moving = false;
            settled = false;
            motion.Stop();
            var way = blow.normalized;
            var flat = Vector3.ProjectOnPlane(way, Vector3.up).normalized;
            // It rolls away from the arrow, or to either side when hit from the front or back.
            float across = Vector3.Dot(way, body.right);
            float side = Mathf.Abs(across) > .3f ? -Mathf.Sign(across) : Random.value < .5f ? -1 : 1;
            ragdoll.Drop(velocity * KeptSpeed + flat * KnockSpeed + Vector3.up * KnockHop,
                body.forward * (side * RollSpin), point, way * KnockImpulse);
        }

        // Startled by an arrow that landed nearby. The rat flees from that point instead of from the player for a while.
        public void Scare(Vector3 from)
        {
            if (Dead) return;
            scareFrom = from;
            scare = ScareSeconds;
            timer = 0;
        }

        // Taken by the tail at the hand: a kinematic hook is tied to the end of the tail and the cord is pulled in.
        public void Grab(Vector3 hand)
        {
            Carried = true;
            hook = new GameObject("Rat tail hold").AddComponent<Rigidbody>();
            hook.isKinematic = true;
            // Drawn between physics steps like the ragdoll, so the tail end does not appear to lag behind the fingers.
            hook.interpolation = RigidbodyInterpolation.Interpolate;
            hook.transform.position = hook.position = holdAt = hand;
            holdVelocity = Vector3.zero;
            holdSampled = Time.time;
            cord = ragdoll.HoldTail(hook);
        }

        // Where the tail should be held from now on: the hand, then a place on the belt. Call after the survivor is posed.
        public void HoldAt(Vector3 point)
        {
            float dt = Time.deltaTime;
            holdVelocity = dt > 0 ? (point - holdAt) / dt : Vector3.zero;
            holdAt = point;
            holdSampled = Time.time;
        }

        // Fastens the trunk to the belt. The tail is a thin thing to hang by, so on the belt the body is held still
        // and only the head, tail and legs swing. It collides only with what hangs there and the survivor's legs.
        public void Pin(int layer)
        {
            ragdoll.CollideOnBelt(layer);
            ragdoll.Pin();
            if (hook) Object.Destroy(hook.gameObject);
            hook = null;
            pinned = true;
            pinBlend = 0;
        }

        // Where the middle of the trunk goes on the belt, and how it is turned. Call after the survivor is posed.
        public void PinAt(Vector3 center, Quaternion frame)
        {
            HoldAt(center);
            pinFrame = frame;
        }

        // Lets go of the tail, so the body drops and settles on the ground again.
        public void Drop()
        {
            Carried = false;
            settled = false;
            pinned = false;
            ragdoll.Release();
            if (hook) Object.Destroy(hook.gameObject);
            hook = null;
        }

        // Call in every physics step.
        public void Step(float dt)
        {
            float lead = Mathf.Clamp(Time.fixedTime - holdSampled, 0, MaxLead);
            if (pinned)
            {
                pinBlend = Mathf.Min(1, pinBlend + dt / PinSeconds);
                ragdoll.PinTo(holdAt + holdVelocity * lead, pinFrame, Mathf.SmoothStep(0, 1, pinBlend));
                return;
            }
            if (!hook) return;
            hook.MovePosition(Vector3.Lerp(hook.position, holdAt + holdVelocity * lead, 1 - Mathf.Exp(-FollowRate * dt)));
            cord = Mathf.MoveTowards(cord, GripLength, GripSpeed * dt);
            ragdoll.SetCord(cord);
        }

        bool Sees(Vector3 player) => island.Aware(body.position, .2f, player);

        float calm;
        IslandField.CornerWatch corner;

        public void Tick(float dt, Vector3 player)
        {
            if (Dead)
            {
                // A body at rest is frozen and costs no physics.
                if (!Carried && !settled && ragdoll.AtRest(dt))
                {
                    settled = true;
                    ragdoll.Freeze();
                }
                return;
            }
            clock += dt;
            timer -= dt;
            scare -= dt;
            calm -= dt;
            // 목책·벽 너머의 사람이거나 갇혀서 더 못 달아나면 그만 뛴다(12-23 사용자).
            if (!fleeing) corner.Reset();
            else if (corner.Cornered(body.position, dt) || scare <= 0 && IslandField.Barred(body.position, player))
            {
                scare = 0;
                calm = IslandField.CalmAfter;
            }
            // 화살 자리에서 달아나는 사이에 생존자가 가까이 보이면 생존자에게서 달아난다(12-18 사용자: 화살 쪽에서 달아나다 사람 쪽으로 옴).
            if (scare > 0 && Vector3.ProjectOnPlane(player - body.position, Vector3.up).sqrMagnitude < ScareSpot * ScareSpot
                && Sees(player)) scare = 0;
            var away = body.position - (scare > 0 ? scareFrom : player);
            away.y = 0;
            // 물체에 가려진 사람에게는 놀라지 않는다. 이미 달아나는 중이면 멀어질 때까지 달아난다(12-23 사용자).
            bool alarm = scare > 0 || calm <= 0 && (fleeing ? away.sqrMagnitude < 4.2f * 4.2f : away.sqrMagnitude < 2.5f * 2.5f && Sees(player));
            if (alarm != fleeing) { fleeing = alarm; timer = 0; moving = false; }
            if (timer <= 0)
            {
                bool start = fleeing || !moving;
                var wish = fleeing && away.sqrMagnitude > .0001f ? away.normalized : heading;
                float spread = fleeing ? 16 : 85;
                moving = start && Choose(Quaternion.Euler(0, Random.Range(-spread, spread), 0) * wish);
                // Resting by choice is not being stuck; finding no way at all is.
                blocked = start && !moving;
                timer = moving ? (fleeing ? .24f : Random.Range(.65f, 1.45f)) : Random.Range(.35f, 1.6f);
                if (blocked) timer = Mathf.Min(timer, .3f);
            }
            float speed = fleeing ? 2.7f : .70f;
            if (moving)
            {
                var forward = body.forward;
                forward.y = 0;
                var turn = Quaternion.RotateTowards(Quaternion.LookRotation(forward), Quaternion.LookRotation(heading), dt * 680f);
                var way = turn * Vector3.forward;
                if (island.RatStep(body.position, way, speed * dt, out var next, out var up))
                {
                    next = island.EaseStep(body, next);
                    float travel = Vector3.Distance(next, body.position);
                    velocity = dt > 0 ? (next - body.position) / dt : Vector3.zero;
                    body.position = next;
                    body.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(way, up), up);
                    phase = Mathf.Repeat(phase + travel / ((fleeing ? .33f : .20f) * body.lossyScale.z), 1);
                    blocked = false;
                }
                else
                {
                    moving = false;
                    blocked = true;
                    velocity = Vector3.zero;
                    // Reorient before the next burst, including when facing a rock head-on.
                    if (Choose(heading)) body.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(heading, body.up), body.up);
                    timer = .12f;
                }
            }
            stuck = blocked ? stuck + dt : 0;
            if (stuck > StuckSeconds)
            {
                stuck = 0;
                blocked = false;
                if (island.Unwedge(body.position, out var free, out var normal))
                {
                    body.position = free;
                    body.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(heading, normal), normal);
                }
            }
            if (!moving) velocity = Vector3.zero;
            weight = Mathf.MoveTowards(weight, moving ? 1 : 0, dt * 12);
            motion.Pose(clock, phase, weight);
        }

        public void Dispose()
        {
            motion.Dispose();
            if (hook) Object.Destroy(hook.gameObject);
        }
    }
}

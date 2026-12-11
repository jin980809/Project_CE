using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // Physics body for a rat, built on the rest pose like the rabbit's Ragdoll, so the joint limits are right whatever the
    // rat is doing when it dies. While the rat lives every part is kinematic and follows the animation without colliding.
    public sealed class RatRagdoll
    {
        sealed class Part
        {
            public string name, parent;
            // Capsule along the bone's y axis: start, end and radius. The trunk is a box (width across, height belly to back).
            public float from, to, radius, width, height;
            public float mass;
            // Joint limits in degrees: folding, twisting along the bone, swinging sideways.
            public float fold, twist, swing;
        }

        // Sizes are for model scale 1, from the bones made by work/forest_rat.py.
        static readonly Part[] Parts =
        {
            new Part { name = "Body", from = -.01f, to = .13f, width = .056f, height = .050f, mass = .12f },
            new Part { name = "Head", parent = "Body", to = .075f, radius = .021f, mass = .035f, fold = 40, twist = 25, swing = 40 },
            new Part { name = "Tail0", parent = "Body", to = .046f, radius = .008f, mass = .012f, fold = 45, twist = 15, swing = 45 },
            new Part { name = "Tail1", parent = "Tail0", to = .055f, radius = .007f, mass = .010f, fold = 45, twist = 15, swing = 45 },
            new Part { name = "Tail2", parent = "Tail1", to = .051f, radius = .006f, mass = .009f, fold = 45, twist = 15, swing = 45 },
            new Part { name = "Tail3", parent = "Tail2", to = .051f, radius = .005f, mass = .008f, fold = 45, twist = 15, swing = 45 },
            new Part { name = "Tail4", parent = "Tail3", to = .044f, radius = .004f, mass = .007f, fold = 45, twist = 15, swing = 45 },
            new Part { name = "ForeL", parent = "Body", to = .038f, radius = .008f, mass = .012f, fold = 60, twist = 15, swing = 35 },
            new Part { name = "ForeR", parent = "Body", to = .038f, radius = .008f, mass = .012f, fold = 60, twist = 15, swing = 35 },
            new Part { name = "HindL", parent = "Body", to = .046f, radius = .010f, mass = .016f, fold = 60, twist = 15, swing = 35 },
            new Part { name = "HindR", parent = "Body", to = .046f, radius = .010f, mass = .016f, fold = 60, twist = 15, swing = 35 },
        };
        const int TailTipPart = 6;

        const float QuietSpeed = .06f, QuietSpin = .7f, QuietSeconds = .4f, MinSeconds = 1, MaxSeconds = 6;
        const float MaxSpeed = 9, MaxSpin = 18, MinInertia = .0003f, Drag = .1f, SpinDrag = .8f, TrunkDrag = 2.5f;
        // Hanging by the tail, the whole rat pulls on the thin tail joints. They stay firm only if the tail is not much
        // lighter than the trunk, so the tail is made heavier and the trunk lighter while it hangs.
        const float HungTailMass = .04f, HungMass = .6f;
        // Weight while hanging: a small body is light and whips about, so it turns and swings more slowly than a rabbit,
        // and the joints are damped so the tail and legs do not flail.
        const float HungDrag = 2.2f, HungSpinDrag = 16, HungMaxSpeed = 5, HungMaxSpin = 4, HungJointDamper = .3f;

        readonly List<Rigidbody> bodies = new List<Rigidbody>();
        readonly List<Collider> colliders = new List<Collider>();
        readonly List<ConfigurableJoint> cords = new List<ConfigurableJoint>();
        // One per part; null for the trunk.
        readonly List<ConfigurableJoint> joints = new List<ConfigurableJoint>();
        readonly SkinnedMeshRenderer[] skins;
        readonly Transform trunk, head, tailEnd;
        readonly Vector3 tailAnchor;
        // In the trunk bone's own space: forward toward the head, up toward the back, measured on the rest pose.
        readonly Quaternion trunkFrame;
        // On the belt the trunk is held still and only the head, tail and legs swing. Pinning eases in from this pose.
        bool pinned;
        Vector3 pinFrom;
        Quaternion pinFromRotation;
        readonly float scale;
        float age, quiet;

        public RatRagdoll(Transform root, PhysicsMaterial surface)
        {
            scale = root.lossyScale.z;
            skins = root.GetComponentsInChildren<SkinnedMeshRenderer>();
            var bones = new Dictionary<string, Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>()) bones[t.name] = t;
            var made = new Dictionary<string, Rigidbody>();
            foreach (var part in Parts)
            {
                if (!bones.TryGetValue(part.name, out var bone))
                    throw new System.InvalidOperationException("Missing rat bone: " + part.name);
                // Imported bones can carry their own scale, so world sizes are turned into local ones.
                float unit = scale / bone.lossyScale.y;
                var body = bone.gameObject.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.detectCollisions = false;
                body.mass = part.mass;

                var center = Vector3.up * ((part.from + part.to) * .5f * unit);
                var size = new Vector3(part.radius * 2, part.to - part.from, part.radius * 2);
                Collider collider;
                if (part.height > 0)
                {
                    size = new Vector3(part.width, size.y, part.height);
                    var box = bone.gameObject.AddComponent<BoxCollider>();
                    box.center = center;
                    box.size = size * unit;
                    collider = box;
                }
                else
                {
                    var capsule = bone.gameObject.AddComponent<CapsuleCollider>();
                    capsule.direction = 1;
                    capsule.radius = part.radius * unit;
                    capsule.height = size.y * unit;
                    capsule.center = center;
                    collider = capsule;
                }
                collider.sharedMaterial = surface;
                collider.contactOffset = .003f;

                body.linearDamping = Drag;
                body.angularDamping = part.parent == null ? TrunkDrag : SpinDrag;
                body.maxAngularVelocity = MaxSpin;
                body.maxLinearVelocity = MaxSpeed;
                body.maxDepenetrationVelocity = 1.5f;
                body.solverIterations = 30;
                body.solverVelocityIterations = 10;
                // Set by hand, as in Ragdoll: automatic values read right after adding the collider are wrong.
                size *= scale;
                var squares = Vector3.Scale(size, size);
                var inertia = new Vector3(squares.y + squares.z, squares.x + squares.z, squares.x + squares.y) * (part.mass / 12);
                body.centerOfMass = center;
                body.inertiaTensor = Vector3.Max(inertia, Vector3.one * (part.mass * MinInertia));
                body.inertiaTensorRotation = Quaternion.identity;

                joints.Add(part.parent != null ? Connect(part, bone, root, body, made[part.parent]) : null);
                made[part.name] = body;
                bodies.Add(body);
                colliders.Add(collider);
            }
            trunk = bones["Body"];
            head = bones["Head"];
            tailEnd = bones["Tail4"];
            tailAnchor = Vector3.up * (Parts[TailTipPart].to * scale / tailEnd.lossyScale.y);
            trunkFrame = Quaternion.LookRotation(trunk.InverseTransformDirection(head.position - trunk.position),
                trunk.InverseTransformDirection(root.up));

            // Parts overlap where they join and pass through each other.
            for (int i = 0; i < colliders.Count; i++)
                for (int k = i + 1; k < colliders.Count; k++) Physics.IgnoreCollision(colliders[i], colliders[k]);
        }

        static ConfigurableJoint Connect(Part part, Transform bone, Transform root, Rigidbody body, Rigidbody parent)
        {
            var joint = bone.gameObject.AddComponent<ConfigurableJoint>();
            joint.connectedBody = parent;
            joint.anchor = Vector3.zero;
            joint.axis = bone.InverseTransformDirection(root.right);
            joint.secondaryAxis = Vector3.up;
            joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Locked;
            joint.angularXMotion = joint.angularYMotion = joint.angularZMotion = ConfigurableJointMotion.Limited;
            joint.lowAngularXLimit = new SoftJointLimit { limit = -part.fold };
            joint.highAngularXLimit = new SoftJointLimit { limit = part.fold };
            joint.angularYLimit = new SoftJointLimit { limit = part.twist };
            joint.angularZLimit = new SoftJointLimit { limit = part.swing };
            var spring = new SoftJointLimitSpring { spring = part.mass * 14, damper = part.mass * .25f };
            joint.angularXLimitSpring = spring;
            joint.angularYZLimitSpring = spring;
            joint.rotationDriveMode = RotationDriveMode.Slerp;
            joint.slerpDrive = new JointDrive { positionSpring = 0, positionDamper = part.mass * .02f, maximumForce = float.MaxValue };
            joint.projectionMode = JointProjectionMode.PositionAndRotation;
            joint.projectionDistance = .005f;
            joint.projectionAngle = 10;
            joint.enablePreprocessing = false;
            return joint;
        }

        public Vector3 Center => trunk.position;
        // The end of the tail, where the hand takes it.
        public Vector3 TailTip => tailEnd.TransformPoint(tailAnchor);
        // The bone an arrow sticks to: the trunk or the head, whichever is closer.
        public Transform Nearest(Vector3 point) =>
            (head.position - point).sqrMagnitude < (trunk.position - point).sqrMagnitude ? head : trunk;

        // Lets go of the animation. The body keeps its speed and starts to roll, and the trunk takes the blow.
        public void Drop(Vector3 velocity, Vector3 spin, Vector3 point, Vector3 impulse)
        {
            age = quiet = 0;
            Physics.SyncTransforms();
            var center = trunk.position;
            foreach (var skin in skins) skin.updateWhenOffscreen = true;
            foreach (var body in bodies)
            {
                body.isKinematic = false;
                body.detectCollisions = true;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.linearVelocity = velocity + Vector3.Cross(spin, body.worldCenterOfMass - center);
                body.angularVelocity = spin;
            }
            bodies[0].AddForceAtPosition(impulse, point, ForceMode.Impulse);
        }

        public bool AtRest(float dt)
        {
            age += dt;
            bool still = true;
            foreach (var body in bodies)
                if (body.linearVelocity.sqrMagnitude > QuietSpeed * QuietSpeed || body.angularVelocity.sqrMagnitude > QuietSpin * QuietSpin)
                {
                    still = false;
                    break;
                }
            quiet = still ? quiet + dt : 0;
            return age > MinSeconds && quiet > QuietSeconds || age > MaxSeconds;
        }

        // 얼려 둔 몸을 다시 물리로 돌린다(12-11). 밑을 삽으로 파면 구덩이로 떨어져 다시 눕고, 멈추면 또 언다.
        public void Wake()
        {
            age = quiet = 0;
            foreach (var body in bodies)
            {
                if (!body.isKinematic) continue;
                body.isKinematic = false;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.WakeUp();
            }
        }

        public void Freeze()
        {
            foreach (var body in bodies)
            {
                body.interpolation = RigidbodyInterpolation.None;
                body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                body.isKinematic = true;
            }
        }

        // Ties the end of the tail to the hook and wakes the body. Returns how long the cord has to be to reach.
        public float HoldTail(Rigidbody hook)
        {
            float reach = (TailTip - hook.position).magnitude;
            var cord = tailEnd.gameObject.AddComponent<ConfigurableJoint>();
            cord.autoConfigureConnectedAnchor = false;
            cord.connectedBody = hook;
            cord.anchor = tailAnchor;
            cord.connectedAnchor = Vector3.zero;
            cord.xMotion = cord.yMotion = cord.zMotion = ConfigurableJointMotion.Limited;
            cord.enablePreprocessing = false;
            cords.Add(cord);
            SetCord(reach);
            Rebalance();
            return reach;
        }

        public void SetCord(float length)
        {
            foreach (var cord in cords) cord.linearLimit = new SoftJointLimit { limit = length };
        }

        // On the belt a rat collides with nothing. Its trunk is held still there, and a held trunk at a rabbit's place
        // would keep shoving the hung rabbits about.
        public void CollideOnBelt(int layer)
        {
            foreach (var body in bodies)
            {
                body.gameObject.layer = layer;
                body.detectCollisions = false;
            }
        }

        // Fastens the trunk to the belt: the tail is let go and the trunk becomes kinematic, moved by PinTo.
        public void Pin()
        {
            foreach (var cord in cords) Object.Destroy(cord);
            cords.Clear();
            pinned = true;
            pinFrom = bodies[0].position;
            pinFromRotation = bodies[0].rotation;
            Rebalance();
        }

        // Moves the pinned trunk so its middle is at center, the head along frame's forward and the back along its up.
        // blend runs from 0 to 1 while it eases in from where it was when pinned. Call in a physics step.
        public void PinTo(Vector3 center, Quaternion frame, float blend)
        {
            var body = bodies[0];
            var turn = frame * Quaternion.Inverse(trunkFrame);
            var middle = turn * (Quaternion.Inverse(body.rotation) * (body.worldCenterOfMass - body.position));
            body.MovePosition(Vector3.Lerp(pinFrom, center - middle, blend));
            body.MoveRotation(Quaternion.Slerp(pinFromRotation, turn, blend));
        }

        // Lets go of the tail or the belt, so the body drops and settles on the ground like a fresh one.
        public void Release()
        {
            foreach (var cord in cords) Object.Destroy(cord);
            cords.Clear();
            pinned = false;
            foreach (var body in bodies)
            {
                body.gameObject.layer = 0;
                body.detectCollisions = true;
            }
            Rebalance();
            age = quiet = 0;
        }

        void Rebalance()
        {
            bool held = cords.Count > 0, hung = held || pinned;
            for (int i = 0; i < bodies.Count; i++)
            {
                var body = bodies[i];
                var part = Parts[i];
                bool tail = part.name.StartsWith("Tail");
                // Only a tail that carries the whole body needs the extra mass.
                float mass = !held ? part.mass : tail ? HungTailMass : part.mass * HungMass;
                bool still = pinned && i == 0;
                body.isKinematic = still;
                body.collisionDetectionMode = still ? CollisionDetectionMode.ContinuousSpeculative : CollisionDetectionMode.ContinuousDynamic;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.inertiaTensor *= mass / body.mass;
                body.mass = mass;
                body.maxLinearVelocity = hung ? HungMaxSpeed : MaxSpeed;
                body.maxAngularVelocity = hung ? HungMaxSpin : MaxSpin;
                body.linearDamping = hung ? HungDrag : Drag;
                body.angularDamping = hung ? HungSpinDrag : part.parent == null ? TrunkDrag : SpinDrag;
                if (joints[i] != null)
                    joints[i].slerpDrive = new JointDrive { positionSpring = 0, positionDamper = mass * (hung ? HungJointDamper : .02f), maximumForce = float.MaxValue };
            }
        }
    }
}

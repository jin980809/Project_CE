using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // Physics body for a rabbit. It is built on the rest pose, so the joint limits are right whatever the rabbit is doing
    // when it dies. While the rabbit lives every part is kinematic and follows the animation without colliding.
    public sealed class Ragdoll
    {
        sealed class Part
        {
            public string name, parent;
            // Capsule along the bone's y axis: start, end and radius, plus an offset toward the rabbit's back.
            public float from, to, radius, lift;
            // The trunk is a box instead, narrower than it is tall. Like a real rabbit it cannot balance on its belly
            // and comes to rest on its flat side, where a round shape would roll back upright.
            public float width, height;
            public float mass;
            // Joint limits in degrees: folding forward and back, twisting along the bone, swinging sideways.
            public float fold, twist, swing;
        }

        // Sizes are for model scale 1 and were measured from the skinned mesh.
        static readonly Part[] Parts =
        {
            new Part { name = "Pelvis", from = -.085f, to = .065f, width = .126f, height = .166f, lift = .028f, mass = .70f },
            new Part { name = "Chest", parent = "Pelvis", from = -.01f, to = .105f, width = .118f, height = .150f, mass = .55f, fold = 28, twist = 18, swing = 28 },
            new Part { name = "Head", parent = "Chest", from = -.005f, to = .128f, radius = .042f, lift = .008f, mass = .25f, fold = 50, twist = 35, swing = 50 },
            new Part { name = "EarL", parent = "Head", to = .145f, radius = .011f, mass = .04f, fold = 85, twist = 25, swing = 70 },
            new Part { name = "EarR", parent = "Head", to = .145f, radius = .011f, mass = .04f, fold = 85, twist = 25, swing = 70 },
            new Part { name = "ForeL", parent = "Chest", to = .066f, radius = .017f, mass = .10f, fold = 70, twist = 20, swing = 50 },
            new Part { name = "ForeR", parent = "Chest", to = .066f, radius = .017f, mass = .10f, fold = 70, twist = 20, swing = 50 },
            new Part { name = "PawL", parent = "ForeL", to = .055f, radius = .013f, mass = .05f, fold = 55, twist = 10, swing = 14 },
            new Part { name = "PawR", parent = "ForeR", to = .055f, radius = .013f, mass = .05f, fold = 55, twist = 10, swing = 14 },
            new Part { name = "ThighL", parent = "Pelvis", to = .078f, radius = .028f, mass = .17f, fold = 65, twist = 20, swing = 42 },
            new Part { name = "ThighR", parent = "Pelvis", to = .078f, radius = .028f, mass = .17f, fold = 65, twist = 20, swing = 42 },
            new Part { name = "HockL", parent = "ThighL", to = .062f, radius = .017f, mass = .08f, fold = 60, twist = 8, swing = 10 },
            new Part { name = "HockR", parent = "ThighR", to = .062f, radius = .017f, mass = .08f, fold = 60, twist = 8, swing = 10 },
            new Part { name = "FootL", parent = "HockL", from = -.015f, to = .095f, radius = .016f, mass = .07f, fold = 60, twist = 8, swing = 14 },
            new Part { name = "FootR", parent = "HockR", from = -.015f, to = .095f, radius = .016f, mass = .07f, fold = 60, twist = 8, swing = 14 },
        };

        const float QuietSpeed = .08f, QuietSpin = .7f, QuietSeconds = .4f, MinSeconds = 1, MaxSeconds = 6;
        // How far from its base an ear is held.
        const float EarGrip = .055f;
        // While hanging, the whole rabbit pulls on its hind legs or ears. Joints stay firm only if those are not much
        // lighter than the trunk, and the legs need more room to stretch out behind the body.
        // Weight comes from the spin drag only. Speed caps near the survivor's running speed (3.35) hold the body back
        // against the cord and pull the joints apart, so the caps stay as they were.
        const float HungLimbMass = .28f, HungMass = .7f, HungStretch = 60, HungDrag = 1.2f, HungSpinDrag = 7;
        // Quick turns must not whip the rabbits around.
        const float HungMaxSpeed = 5, HungMaxSpin = 9, MaxSpin = 18;
        const float MaxSpeed = 9, MinInertia = .0003f, Drag = .1f, SpinDrag = .8f, TrunkDrag = 2.5f;

        readonly List<Rigidbody> bodies = new List<Rigidbody>();
        readonly List<ConfigurableJoint> joints = new List<ConfigurableJoint>();
        readonly List<ConfigurableJoint> cords = new List<ConfigurableJoint>();
        readonly List<ConfigurableJoint> grips = new List<ConfigurableJoint>();
        readonly SkinnedMeshRenderer[] skins;
        readonly Transform pelvis, head, leftFoot, rightFoot, leftEar, rightEar;
        readonly float scale;
        float age, quiet;

        public Ragdoll(Transform root, PhysicsMaterial surface)
        {
            scale = root.lossyScale.z;
            skins = root.GetComponentsInChildren<SkinnedMeshRenderer>();
            var bones = new Dictionary<string, Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>()) bones[t.name] = t;
            var colliders = new List<Collider>();
            var made = new Dictionary<string, Rigidbody>();
            foreach (var part in Parts)
            {
                if (!bones.TryGetValue(part.name, out var bone))
                    throw new System.InvalidOperationException("Missing rabbit bone: " + part.name);
                // The imported bones are scaled by 100, so world sizes are turned into local ones.
                float unit = scale / bone.lossyScale.y;
                var body = bone.gameObject.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.detectCollisions = false;
                body.mass = part.mass;

                var center = Vector3.up * ((part.from + part.to) * .5f * unit) + bone.InverseTransformDirection(root.up) * (part.lift * unit);
                // World size across, along the bone, and from belly to back.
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
                collider.contactOffset = .004f;

                body.linearDamping = Drag;
                // The trunk resists rolling, so it stops on its side instead of tumbling on.
                body.angularDamping = part.mass > .5f ? TrunkDrag : SpinDrag;
                body.maxAngularVelocity = MaxSpin;
                body.maxLinearVelocity = MaxSpeed;
                body.maxDepenetrationVelocity = 1.5f;
                body.solverIterations = 30;
                body.solverVelocityIterations = 10;
                // Set by hand: the automatic values can come from the collider before it was sized, which makes
                // every part far too heavy to turn. Thin parts get a floor, which keeps the small joints from shaking.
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
            pelvis = bones["Pelvis"];
            head = bones["Head"];
            leftFoot = bones["FootL"];
            rightFoot = bones["FootR"];
            leftEar = bones["EarL"];
            rightEar = bones["EarR"];

            // Parts overlap where they join, so they pass through each other. Left and right legs do not:
            // when the body lies on its side, the upper leg comes to rest on the lower one.
            for (int i = 0; i < colliders.Count; i++)
                for (int k = i + 1; k < colliders.Count; k++)
                    if (!OppositeLegs(Parts[i].name, Parts[k].name)) Physics.IgnoreCollision(colliders[i], colliders[k]);
        }

        static bool OppositeLegs(string a, string b) =>
            a.Length == b.Length && a != b && a.Substring(0, a.Length - 1) == b.Substring(0, b.Length - 1)
            && !a.StartsWith("Ear") && !a.StartsWith("Thigh");

        static ConfigurableJoint Connect(Part part, Transform bone, Transform root, Rigidbody body, Rigidbody parent)
        {
            var joint = bone.gameObject.AddComponent<ConfigurableJoint>();
            joint.connectedBody = parent;
            joint.anchor = Vector3.zero;
            // x folds around the rabbit's left-right axis, y twists along the bone, z swings sideways.
            joint.axis = bone.InverseTransformDirection(root.right);
            joint.secondaryAxis = Vector3.up;
            joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Locked;
            joint.angularXMotion = joint.angularYMotion = joint.angularZMotion = ConfigurableJointMotion.Limited;
            joint.lowAngularXLimit = new SoftJointLimit { limit = -part.fold };
            joint.highAngularXLimit = new SoftJointLimit { limit = part.fold };
            joint.angularYLimit = new SoftJointLimit { limit = part.twist };
            joint.angularZLimit = new SoftJointLimit { limit = part.swing };
            // Soft limits: a leg caught mid-stride beyond its limit eases back instead of snapping.
            var spring = new SoftJointLimitSpring { spring = part.mass * 14, damper = part.mass * .25f };
            joint.angularXLimitSpring = spring;
            joint.angularYZLimitSpring = spring;
            // No muscle, only a little drag, so the joints hang loose without flailing.
            joint.rotationDriveMode = RotationDriveMode.Slerp;
            joint.slerpDrive = new JointDrive { positionSpring = 0, positionDamper = part.mass * .02f, maximumForce = float.MaxValue };
            joint.projectionMode = JointProjectionMode.PositionAndRotation;
            joint.projectionDistance = .01f;
            joint.projectionAngle = 10;
            joint.enablePreprocessing = false;
            return joint;
        }

        public Vector3 Center => pelvis.position;
        public Vector3 Tail => pelvis.position - pelvis.up * (.04f * scale);
        public Vector3 Nose => head.position + head.up * (.09f * scale);

        // Lets go of the animation. The whole body keeps its speed and starts to roll, and the trunk where it was hit takes the extra blow.
        public void Drop(Vector3 velocity, Vector3 spin, Vector3 point, Vector3 impulse)
        {
            age = quiet = 0;
            Physics.SyncTransforms();
            var center = pelvis.position;
            foreach (var skin in skins) skin.updateWhenOffscreen = true;
            foreach (var body in bodies)
            {
                body.isKinematic = false;
                body.detectCollisions = true;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                // Turn the whole body as one piece, so the roll does not pull the joints apart.
                body.linearVelocity = velocity + Vector3.Cross(spin, body.worldCenterOfMass - center);
                body.angularVelocity = spin;
            }
            // Thin parts would be flung off by the full blow, so it goes into the trunk.
            Trunk(point).AddForceAtPosition(impulse, point, ForceMode.Impulse);
        }

        // True once the body has come to rest, or has been moving for too long.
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

        // Freezes the pose, so a resting body costs no physics.
        public void Freeze()
        {
            foreach (var body in bodies)
            {
                body.interpolation = RigidbodyInterpolation.None;
                body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                body.isKinematic = true;
            }
        }

        public Vector3 LeftAnkle => leftFoot.position;
        public Vector3 RightAnkle => rightFoot.position;
        public Vector3 Ankles => (LeftAnkle + RightAnkle) * .5f;

        static bool HindLeg(Part part) => part.name.StartsWith("Thigh") || part.name.StartsWith("Hock") || part.name.StartsWith("Foot");
        static bool Ear(Part part) => part.name.StartsWith("Ear");

        Vector3 EarAnchor(Transform ear) => Vector3.up * (EarGrip * scale / ear.lossyScale.y);

        // Between the two ears, where a hand takes them.
        public Vector3 Ears => (leftEar.TransformPoint(EarAnchor(leftEar)) + rightEar.TransformPoint(EarAnchor(rightEar))) * .5f;

        // Holds both ears to the hook and wakes the body. Returns how far the ears are from it.
        public float HoldEars(Rigidbody hook)
        {
            float reach = 0;
            foreach (var ear in new[] { leftEar, rightEar })
            {
                reach = Mathf.Max(reach, (ear.TransformPoint(EarAnchor(ear)) - hook.position).magnitude);
                grips.Add(Tie(ear, hook, EarAnchor(ear)));
            }
            SetGrip(reach);
            Rebalance();
            return reach;
        }

        public void SetGrip(float length)
        {
            foreach (var grip in grips) grip.linearLimit = new SoftJointLimit { limit = length };
        }

        public void ReleaseEars()
        {
            foreach (var grip in grips) Object.Destroy(grip);
            grips.Clear();
            Rebalance();
        }

        // Ties both hind feet to the hook and wakes the body. Returns how long the cord has to be to reach.
        public float Hang(Rigidbody hook)
        {
            float reach = Mathf.Max((LeftAnkle - hook.position).magnitude, (RightAnkle - hook.position).magnitude);
            cords.Add(Tie(leftFoot, hook, Vector3.zero));
            cords.Add(Tie(rightFoot, hook, Vector3.zero));
            SetCord(reach);
            Rebalance();
            return reach;
        }

        static ConfigurableJoint Tie(Transform bone, Rigidbody hook, Vector3 anchor)
        {
            var cord = bone.gameObject.AddComponent<ConfigurableJoint>();
            cord.autoConfigureConnectedAnchor = false;
            cord.connectedBody = hook;
            cord.anchor = anchor;
            cord.connectedAnchor = Vector3.zero;
            cord.xMotion = cord.yMotion = cord.zMotion = ConfigurableJointMotion.Limited;
            cord.enablePreprocessing = false;
            return cord;
        }

        public void SetCord(float length)
        {
            foreach (var cord in cords) cord.linearLimit = new SoftJointLimit { limit = length };
        }

        // On the belt only the trunk and head collide. Wedged paws and ears would be flung about.
        public void CollideOnBelt(int layer)
        {
            for (int i = 0; i < bodies.Count; i++)
            {
                bodies[i].gameObject.layer = layer;
                bodies[i].detectCollisions = i < 3;
            }
        }

        // Cuts the cord, so the body drops and settles on the ground like a fresh one.
        public void Unhang(Vector3 velocity)
        {
            foreach (var cord in cords) Object.Destroy(cord);
            cords.Clear();
            foreach (var body in bodies)
            {
                body.gameObject.layer = 0;
                body.detectCollisions = true;
            }
            Rebalance();
            foreach (var body in bodies) body.linearVelocity = velocity;
            age = quiet = 0;
        }

        // Sets masses, drag and joint room for what the body hangs from, if anything.
        void Rebalance()
        {
            bool tied = cords.Count > 0, held = grips.Count > 0, hung = tied || held;
            for (int i = 0; i < bodies.Count; i++)
            {
                var body = bodies[i];
                var part = Parts[i];
                bool hind = HindLeg(part);
                bool loaded = tied && hind || held && Ear(part);
                float mass = !hung ? part.mass : loaded ? HungLimbMass : part.mass * HungMass;
                body.isKinematic = false;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.inertiaTensor *= mass / body.mass;
                body.mass = mass;
                body.maxLinearVelocity = hung ? HungMaxSpeed : MaxSpeed;
                body.maxAngularVelocity = hung ? HungMaxSpin : MaxSpin;
                body.linearDamping = hung ? HungDrag : Drag;
                body.angularDamping = hung ? HungSpinDrag : part.mass > .5f ? TrunkDrag : SpinDrag;
                if (!hind) continue;
                float fold = part.fold + (tied ? HungStretch : 0);
                joints[i].lowAngularXLimit = new SoftJointLimit { limit = -fold };
                joints[i].highAngularXLimit = new SoftJointLimit { limit = fold };
            }
        }

        // The bone an arrow should stick to: never a leg or an ear, where a loose joint would swing it around.
        public Transform Nearest(Vector3 point) => Trunk(point).transform;

        // Pelvis, chest or head, whichever is closest. They are the first three parts.
        Rigidbody Trunk(Vector3 point)
        {
            var nearest = bodies[0];
            for (int i = 1; i < 3; i++)
                if ((bodies[i].worldCenterOfMass - point).sqrMagnitude < (nearest.worldCenterOfMass - point).sqrMagnitude) nearest = bodies[i];
            return nearest;
        }
    }
}

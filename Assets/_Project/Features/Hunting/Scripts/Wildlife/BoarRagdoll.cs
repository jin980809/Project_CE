using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 멧돼지 물리 몸. RatRagdoll과 같은 방식(기본 자세에서 만들고, 살아 있는 동안은 kinematic으로 애니메이션을 따라감)이지만
    // 멧돼지는 허리에 매달지 않으므로 꼬리 잡기·허리 고정은 없다.
    public sealed class BoarRagdoll : IAnimalRagdoll
    {
        sealed class Part
        {
            public string name, parent;
            // 뼈의 y축을 따라 from~to 길이의 캡슐(반지름 radius). 몸통은 상자(width 좌우, height 배~등).
            public float from, to, radius, width, height;
            public float mass;
            // 관절 한계(도): 앞뒤로 접힘, 뼈를 축으로 비틀림, 옆으로 꺾임.
            public float fold, twist, swing;
        }

        // 크기는 Tools/Blender/field_boar.py가 만든 뼈 기준(모델 크기 1, 미터). 합계 약 88kg.
        static readonly Part[] Parts =
        {
            new Part { name = "Body", from = -.10f, to = .66f, width = .42f, height = .44f, mass = 50 },
            new Part { name = "Neck", parent = "Body", to = .18f, radius = .16f, mass = 6, fold = 30, twist = 20, swing = 30 },
            new Part { name = "Head", parent = "Neck", from = .02f, to = .45f, radius = .11f, mass = 9, fold = 25, twist = 15, swing = 25 },
            new Part { name = "Tail", parent = "Body", to = .21f, radius = .03f, mass = .5f, fold = 50, twist = 20, swing = 50 },
            new Part { name = "ForeUpperL", parent = "Body", to = .24f, radius = .07f, mass = 3, fold = 60, twist = 10, swing = 20 },
            new Part { name = "ForeLowerL", parent = "ForeUpperL", to = .23f, radius = .045f, mass = 1.5f, fold = 70, twist = 10, swing = 15 },
            new Part { name = "ForeFootL", parent = "ForeLowerL", to = .10f, radius = .04f, mass = .7f, fold = 50, twist = 10, swing = 15 },
            new Part { name = "HindUpperL", parent = "Body", to = .24f, radius = .075f, mass = 4, fold = 60, twist = 10, swing = 20 },
            new Part { name = "HindLowerL", parent = "HindUpperL", to = .26f, radius = .045f, mass = 1.5f, fold = 70, twist = 10, swing = 15 },
            new Part { name = "HindFootL", parent = "HindLowerL", to = .12f, radius = .04f, mass = .7f, fold = 50, twist = 10, swing = 15 },
            new Part { name = "ForeUpperR", parent = "Body", to = .24f, radius = .07f, mass = 3, fold = 60, twist = 10, swing = 20 },
            new Part { name = "ForeLowerR", parent = "ForeUpperR", to = .23f, radius = .045f, mass = 1.5f, fold = 70, twist = 10, swing = 15 },
            new Part { name = "ForeFootR", parent = "ForeLowerR", to = .10f, radius = .04f, mass = .7f, fold = 50, twist = 10, swing = 15 },
            new Part { name = "HindUpperR", parent = "Body", to = .24f, radius = .075f, mass = 4, fold = 60, twist = 10, swing = 20 },
            new Part { name = "HindLowerR", parent = "HindUpperR", to = .26f, radius = .045f, mass = 1.5f, fold = 70, twist = 10, swing = 15 },
            new Part { name = "HindFootR", parent = "HindLowerR", to = .12f, radius = .04f, mass = .7f, fold = 50, twist = 10, swing = 15 },
        };

        const float QuietSpeed = .08f, QuietSpin = .6f, QuietSeconds = .5f, MinSeconds = 1.2f, MaxSeconds = 8;
        const float MaxSpeed = 12, MaxSpin = 12, Drag = .05f, SpinDrag = .6f, TrunkDrag = 1.5f;

        readonly List<Rigidbody> bodies = new List<Rigidbody>();
        readonly SkinnedMeshRenderer[] skins;
        readonly Transform trunk, neck, head;
        float age, quiet;

        public BoarRagdoll(Transform root, PhysicsMaterial surface)
        {
            float scale = root.lossyScale.z;
            skins = root.GetComponentsInChildren<SkinnedMeshRenderer>();
            var bones = new Dictionary<string, Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>()) bones[t.name] = t;
            var made = new Dictionary<string, Rigidbody>();
            var colliders = new List<Collider>();
            foreach (var part in Parts)
            {
                if (!bones.TryGetValue(part.name, out var bone))
                    throw new System.InvalidOperationException("Missing boar bone: " + part.name);
                // 임포트한 뼈는 자기 크기를 가질 수 있어서 월드 크기를 뼈 로컬 크기로 바꾼다.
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
                    capsule.height = Mathf.Max(size.y, part.radius * 2) * unit;
                    capsule.center = center;
                    collider = capsule;
                }
                collider.sharedMaterial = surface;

                body.linearDamping = Drag;
                body.angularDamping = part.parent == null ? TrunkDrag : SpinDrag;
                body.maxAngularVelocity = MaxSpin;
                body.maxLinearVelocity = MaxSpeed;
                body.maxDepenetrationVelocity = 2;
                body.solverIterations = 16;
                body.solverVelocityIterations = 6;
                // RatRagdoll처럼 직접 넣는다. 콜라이더를 붙인 직후 자동 계산값은 틀린다.
                size *= scale;
                var squares = Vector3.Scale(size, size);
                body.centerOfMass = center;
                body.inertiaTensor = new Vector3(squares.y + squares.z, squares.x + squares.z, squares.x + squares.y) * (part.mass / 12);
                body.inertiaTensorRotation = Quaternion.identity;

                if (part.parent != null) Connect(part, bone, root, made[part.parent]);
                made[part.name] = body;
                bodies.Add(body);
                colliders.Add(collider);
            }
            trunk = bones["Body"];
            neck = bones["Neck"];
            head = bones["Head"];
            // 부위끼리는 이어지는 곳에서 겹치므로 서로 통과한다.
            for (int i = 0; i < colliders.Count; i++)
                for (int k = i + 1; k < colliders.Count; k++) Physics.IgnoreCollision(colliders[i], colliders[k]);
        }

        static void Connect(Part part, Transform bone, Transform root, Rigidbody parent)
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
            var spring = new SoftJointLimitSpring { spring = part.mass * 40, damper = part.mass * 2 };
            joint.angularXLimitSpring = spring;
            joint.angularYZLimitSpring = spring;
            joint.rotationDriveMode = RotationDriveMode.Slerp;
            // 무거운 몸에 매달린 다리가 흔들거리지 않게 조금 버틴다.
            joint.slerpDrive = new JointDrive { positionSpring = 0, positionDamper = part.mass * .3f, maximumForce = float.MaxValue };
            joint.projectionMode = JointProjectionMode.PositionAndRotation;
            joint.projectionDistance = .01f;
            joint.projectionAngle = 10;
            joint.enablePreprocessing = false;
        }

        // 몸통의 무게 중심. 손질할 때 다가가는 자리이고, 쓰러진 몸을 찾는 기준이다.
        public Vector3 Center => bodies[0].worldCenterOfMass;
        public Vector3 HeadPoint => head.position;
        // 화살이 박힐 뼈: 머리·목·몸통 중 가장 가까운 것.
        public Transform Nearest(Vector3 point)
        {
            float h = (head.TransformPoint(0, .2f, 0) - point).sqrMagnitude, n = (neck.position - point).sqrMagnitude;
            float b = (bodies[0].worldCenterOfMass - point).sqrMagnitude;
            return h < n && h < b ? head : n < b ? neck : trunk;
        }

        // 애니메이션을 놓는다. 몸은 달리던 속도를 유지하며 구르기 시작하고, 맞은 자리에 충격을 받는다.
        public void Drop(Vector3 velocity, Vector3 spin, Vector3 point, Vector3 impulse)
        {
            age = quiet = 0;
            Physics.SyncTransforms();
            var center = bodies[0].worldCenterOfMass;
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
    }
}

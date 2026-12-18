using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 늑대 물리 몸. BoarRagdoll과 같은 방식(기본 자세에서 만들고, 살아 있는 동안은 kinematic으로 애니메이션을 따라감).
    // 멧돼지는 몸통이 상자 하나지만 늑대는 허리가 길고 잘 휘어서 골반·허리·가슴 세 덩어리로 나눈다.
    // 어깨뼈(Scapula)·꼬리 중간(Tail.02·04)·귀는 몸을 만들지 않는다. 그 뼈는 죽는 순간 자세 그대로 부모를 따라간다.
    public sealed class WolfRagdoll : IAnimalRagdoll
    {
        sealed class Part
        {
            public string name, parent;
            // 뼈의 y축(뼈가 뻗는 방향)을 따라 from~to 길이의 캡슐(반지름 radius). 몸통은 상자(width 좌우, height 배~등).
            public float from, to, radius, width, height;
            public float mass;
            // 관절 한계(도): 앞뒤로 접힘, 뼈를 축으로 비틀림, 옆으로 꺾임.
            public float fold, twist, swing;
        }

        // 크기는 CastEmber 늑대 R4의 본_치수.txt(모델 크기 1, 미터)를 바탕으로, 털 두께만큼 조금 줄였다. 합계 약 43kg.
        // 몸통 상자는 폭보다 높이가 커야 쓰러진 뒤 배로 서지 않고 옆으로 눕는다.
        static readonly Part[] Parts =
        {
            new Part { name = "Pelvis", from = -.06f, to = .12f, width = .16f, height = .19f, mass = 8 },
            new Part { name = "Spine", parent = "Pelvis", from = 0, to = .13f, width = .16f, height = .19f, mass = 7, fold = 15, twist = 10, swing = 15 },
            new Part { name = "Chest", parent = "Spine", from = -.01f, to = .15f, width = .19f, height = .26f, mass = 11, fold = 15, twist = 10, swing = 15 },
            new Part { name = "Neck", parent = "Chest", to = .15f, radius = .085f, mass = 2.5f, fold = 35, twist = 20, swing = 35 },
            new Part { name = "Head", parent = "Neck", from = -.02f, to = .19f, radius = .075f, mass = 3.5f, fold = 30, twist = 15, swing = 25 },
            new Part { name = "Tail.01", parent = "Pelvis", to = .18f, radius = .045f, mass = .3f, fold = 50, twist = 20, swing = 50 },
            new Part { name = "Tail.03", parent = "Tail.01", to = .20f, radius = .035f, mass = .2f, fold = 50, twist = 20, swing = 50 },
            new Part { name = "UpperArm.L", parent = "Chest", to = .14f, radius = .055f, mass = 1.4f, fold = 60, twist = 10, swing = 20 },
            new Part { name = "Forearm.L", parent = "UpperArm.L", to = .17f, radius = .032f, mass = .6f, fold = 70, twist = 10, swing = 15 },
            new Part { name = "Carpus.L", parent = "Forearm.L", to = .11f, radius = .028f, mass = .3f, fold = 50, twist = 10, swing = 15 },
            new Part { name = "UpperArm.R", parent = "Chest", to = .14f, radius = .055f, mass = 1.4f, fold = 60, twist = 10, swing = 20 },
            new Part { name = "Forearm.R", parent = "UpperArm.R", to = .17f, radius = .032f, mass = .6f, fold = 70, twist = 10, swing = 15 },
            new Part { name = "Carpus.R", parent = "Forearm.R", to = .11f, radius = .028f, mass = .3f, fold = 50, twist = 10, swing = 15 },
            new Part { name = "Thigh.L", parent = "Pelvis", to = .14f, radius = .06f, mass = 2, fold = 60, twist = 10, swing = 20 },
            new Part { name = "Shin.L", parent = "Thigh.L", to = .17f, radius = .032f, mass = .8f, fold = 70, twist = 10, swing = 15 },
            new Part { name = "Metatarsus.L", parent = "Shin.L", to = .17f, radius = .028f, mass = .4f, fold = 50, twist = 10, swing = 15 },
            new Part { name = "Thigh.R", parent = "Pelvis", to = .14f, radius = .06f, mass = 2, fold = 60, twist = 10, swing = 20 },
            new Part { name = "Shin.R", parent = "Thigh.R", to = .17f, radius = .032f, mass = .8f, fold = 70, twist = 10, swing = 15 },
            new Part { name = "Metatarsus.R", parent = "Shin.R", to = .17f, radius = .028f, mass = .4f, fold = 50, twist = 10, swing = 15 },
        };

        const float QuietSpeed = .08f, QuietSpin = .6f, QuietSeconds = .5f, MinSeconds = 1.2f, MaxSeconds = 8;
        const float MaxSpeed = 14, MaxSpin = 14, Drag = .05f, SpinDrag = .6f, TrunkDrag = 1.5f;

        readonly List<Rigidbody> bodies = new List<Rigidbody>();
        readonly SkinnedMeshRenderer[] skins;
        readonly Rigidbody chest;
        readonly Transform trunk, neck, head;
        float age, quiet;

        public WolfRagdoll(Transform root, PhysicsMaterial surface)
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
                    throw new System.InvalidOperationException("Missing wolf bone: " + part.name);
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
                    // 높이(배~등)를 뼈의 x·z 중 기본 자세에서 위를 향한 축에 둔다. Blender 뼈는 z가 등 쪽이지만,
                    // 뼈 roll이 바뀌어도 상자가 눕지 않게 실제 방향을 본다.
                    var up = bone.InverseTransformDirection(root.up);
                    size = Mathf.Abs(up.x) > Mathf.Abs(up.z)
                        ? new Vector3(part.height, size.y, part.width)
                        : new Vector3(part.width, size.y, part.height);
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
                // BoarRagdoll처럼 직접 넣는다. 콜라이더를 붙인 직후 자동 계산값은 틀린다.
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
            chest = made["Chest"];
            trunk = bones["Spine"];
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

        // 몸통(골반과 가슴 사이)의 무게 중심. 손질할 때 다가가는 자리이고, 쓰러진 몸을 찾는 기준이다.
        public Vector3 Center => (bodies[0].worldCenterOfMass + chest.worldCenterOfMass) * .5f;
        // 화살이 박힐 뼈: 머리·목·허리 중 가장 가까운 것.
        public Transform Nearest(Vector3 point)
        {
            float h = (head.TransformPoint(0, .1f, 0) - point).sqrMagnitude, n = (neck.position - point).sqrMagnitude;
            float b = (Center - point).sqrMagnitude;
            return h < n && h < b ? head : n < b ? neck : trunk;
        }

        // 애니메이션을 놓는다. 몸은 달리던 속도를 유지하며 구르기 시작하고, 맞은 자리에 충격을 받는다.
        public void Drop(Vector3 velocity, Vector3 spin, Vector3 point, Vector3 impulse)
        {
            age = quiet = 0;
            Physics.SyncTransforms();
            var center = Center;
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
            // 충격은 맞은 곳에서 가장 가까운 몸통 덩어리에 준다.
            var struck = (chest.worldCenterOfMass - point).sqrMagnitude < (bodies[0].worldCenterOfMass - point).sqrMagnitude ? chest : bodies[0];
            struck.AddForceAtPosition(impulse, point, ForceMode.Impulse);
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

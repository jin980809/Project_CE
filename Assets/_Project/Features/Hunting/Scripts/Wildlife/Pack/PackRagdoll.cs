using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // Animal pack 짐승(늑대·사슴·멧돼지)의 물리 몸. WolfRagdoll·DeerRagdoll·BoarRagdoll과 같은 방식이다:
    // 기본 자세에서 만들고, 살아 있는 동안은 kinematic으로 애니메이션을 따라가다가 죽으면 놓는다.
    // 팩 뼈는 뻗는 방향이 뼈마다 제각각이라(축이 y가 아님) 부위마다 "다음 뼈" 쪽으로 돌린 작은 자식에 충돌체를 붙인다.
    public sealed class PackRagdoll : IAnimalRagdoll
    {
        public enum Role { Limb, Pelvis, Chest, Neck, Head }

        public sealed class Part
        {
            public string bone, parent, toward;
            public Role role;
            // 모델 크기 1 기준(m). toward 뼈까지가 캡슐 길이, length를 주면 그 길이. width·height를 주면 상자(좌우·배~등).
            public float radius, length, width, height;
            public float mass;
            // 관절 한계(도): 앞뒤로 접힘, 뼈를 축으로 비틀림, 옆으로 꺾임.
            public float fold, twist, swing;
        }

        const float QuietSpeed = .08f, QuietSpin = .6f, QuietSeconds = .5f, MinSeconds = 1.2f, MaxSeconds = 8;
        const float MaxSpeed = 14, MaxSpin = 14, Drag = .05f, SpinDrag = .6f, TrunkDrag = 1.5f;

        readonly List<Rigidbody> bodies = new List<Rigidbody>();
        readonly SkinnedMeshRenderer[] skins;
        readonly Rigidbody pelvis, chest;
        readonly Transform neck, head;
        float age, quiet;

        // facing: 앞·위·옆 방향을 잴 기준(없으면 root). CastEmber 모델은 임포트 때 돌아가 있어 몸(body)을 준다(12-17).
        public PackRagdoll(Transform root, PhysicsMaterial surface, Part[] parts, string what, Transform facing = null)
        {
            var frame = facing ? facing : root;
            float scale = root.lossyScale.z;
            skins = root.GetComponentsInChildren<SkinnedMeshRenderer>();
            var bones = new Dictionary<string, Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>()) bones[t.name] = t;
            Transform Bone(string name) =>
                bones.TryGetValue(name, out var t) ? t : throw new System.InvalidOperationException("Missing " + what + " bone: " + name);

            var made = new Dictionary<string, Rigidbody>();
            var colliders = new List<Collider>();
            foreach (var part in parts)
            {
                var bone = Bone(part.bone);
                var body = bone.gameObject.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.detectCollisions = false;
                body.mass = part.mass;

                // 뼈 로컬에서 다음 뼈 쪽 방향과 길이. 충돌체는 그 방향을 y로 둔 자식에 붙인다.
                var toward = part.toward != null ? bone.InverseTransformPoint(Bone(part.toward).position) : Vector3.zero;
                float unit = 1 / bone.lossyScale.x;
                float length = part.length > 0 ? part.length * scale * unit : toward.magnitude;
                var axis = toward.sqrMagnitude > 1e-8f ? toward.normalized : bone.InverseTransformDirection(frame.forward);
                var shape = new GameObject("Ragdoll " + part.bone).transform;
                shape.SetParent(bone, false);
                shape.localRotation = Quaternion.FromToRotation(Vector3.up, axis);
                shape.localPosition = axis * (length * .5f);
                Collider collider;
                if (part.height > 0)
                {
                    // 상자의 높이(배~등)는 기본 자세에서 위를 향한 쪽에 둔다(쓰러지면 옆으로 눕게 높이가 폭보다 크다).
                    var up = shape.InverseTransformDirection(frame.up);
                    var box = shape.gameObject.AddComponent<BoxCollider>();
                    float w = part.width * scale * unit, h = part.height * scale * unit;
                    box.size = Mathf.Abs(up.x) > Mathf.Abs(up.z) ? new Vector3(h, length, w) : new Vector3(w, length, h);
                    collider = box;
                }
                else
                {
                    var capsule = shape.gameObject.AddComponent<CapsuleCollider>();
                    capsule.direction = 1;
                    capsule.radius = part.radius * scale * unit;
                    capsule.height = Mathf.Max(length, capsule.radius * 2);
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
                if (part.parent != null) Connect(part, bone, frame, made[part.parent]);
                made[part.bone] = body;
                bodies.Add(body);
                colliders.Add(collider);
                switch (part.role)
                {
                    case Role.Pelvis: pelvis = body; break;
                    case Role.Chest: chest = body; break;
                    case Role.Neck: neck = bone; break;
                    case Role.Head: head = bone; break;
                }
            }
            if (!pelvis) pelvis = bodies[0];
            if (!chest) chest = pelvis;
            if (!neck) neck = chest.transform;
            if (!head) head = neck;
            // 충돌체를 다 붙인 뒤에 질량 중심·관성을 다시 계산한다(자식 충돌체 기준).
            Physics.SyncTransforms();
            foreach (var body in bodies)
            {
                body.ResetCenterOfMass();
                body.ResetInertiaTensor();
            }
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
            var along = bone.InverseTransformDirection(root.up);
            joint.secondaryAxis = Vector3.Cross(joint.axis, along).sqrMagnitude > 1e-4f ? along : bone.InverseTransformDirection(root.forward);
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
        public Vector3 Center => (pelvis.worldCenterOfMass + chest.worldCenterOfMass) * .5f;
        public Vector3 HeadPoint => head.position;
        // 골반 뼈 자리(애니메이션을 따라감). 화살 판정이 몸의 움직임을 따라가게 쓴다.
        public Vector3 PelvisPoint => pelvis.transform.position;

        // 화살이 박힐 뼈: 머리·목·몸통 중 가장 가까운 것.
        public Transform Nearest(Vector3 point)
        {
            float h = (head.position - point).sqrMagnitude, n = (neck.position - point).sqrMagnitude;
            float p = (pelvis.worldCenterOfMass - point).sqrMagnitude, c = (chest.worldCenterOfMass - point).sqrMagnitude;
            if (h < n && h < p && h < c) return head;
            if (n < p && n < c) return neck;
            return p < c ? pelvis.transform : chest.transform;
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
            var struck = (chest.worldCenterOfMass - point).sqrMagnitude < (pelvis.worldCenterOfMass - point).sqrMagnitude ? chest : pelvis;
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

        // 얼려 둔 몸을 다시 물리로 돌린다(밑을 삽으로 파면 구덩이로 떨어져 다시 눕고, 멈추면 또 언다).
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

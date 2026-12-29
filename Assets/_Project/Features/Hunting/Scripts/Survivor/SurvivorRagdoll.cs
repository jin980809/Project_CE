using System;
using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 쓰러진 생존자의 물리 몸(12-29 사용자). 내 생존자(IslandField)와 다른 사람 아바타(NetworkSurvivor)가 같이 쓴다.
    /// 애니메이션이 매 프레임 뼈를 새로 쓰므로 뼈에 강체를 붙이지 않고, 따로 만든 물리 뼈대를 굴려 그 자세를 뼈에 덮어쓴다.
    /// 보이는 모습만 바꾼다: 발 위치(CharacterController)는 그대로라 업기·깨우기 거리와 멀티 위치 동기화는 예전과 같다.
    /// 그래서 몸이 발 위치에서 멀리 굴러가지 않게 붙잡아 둔다(Tether).
    /// 순서: Drop → 매 프레임 클립·활 자세를 다 정한 뒤 Apply → 깨어나면 Release(일어나는 클립으로 섞임) 또는 Cancel(바로 끝).
    /// </summary>
    public sealed class SurvivorRagdoll : IDisposable
    {
        sealed class Part
        {
            public HumanBodyBones Bone, Parent, Toward;
            // 캡슐 반지름, 상자면 좌우·앞뒤 폭(m). 길이는 Toward 뼈까지.
            public float Radius, Width, Depth, Mass;
            // 접히는 쪽(+)과 반대쪽(-) 한계, 비틀림, 옆으로 벌어짐(도). 똑바로 서서 팔을 벌린 기준 자세에서 잰다.
            public float Low, High, Twist, Swing;
            // 접히는 축: 몸 오른쪽(다리·몸통), 몸 위쪽(팔은 옆으로 벌린 자세라).
            public bool Arm;
        }

        const HumanBodyBones None = HumanBodyBones.LastBone;

        static readonly Part[] Parts =
        {
            new Part { Bone = HumanBodyBones.Hips, Parent = None, Toward = HumanBodyBones.Spine, Width = .30f, Depth = .20f, Mass = 14 },
            new Part { Bone = HumanBodyBones.Spine, Parent = HumanBodyBones.Hips, Toward = HumanBodyBones.Neck, Width = .32f, Depth = .20f, Mass = 24, Low = -20, High = 40, Twist = 20, Swing = 20 },
            new Part { Bone = HumanBodyBones.Head, Parent = HumanBodyBones.Spine, Toward = None, Radius = .11f, Mass = 5, Low = -30, High = 35, Twist = 40, Swing = 25 },
            Limb(HumanBodyBones.LeftUpperArm, HumanBodyBones.Spine, HumanBodyBones.LeftLowerArm, .05f, 2.5f, -80, 80, 40, 95, true),
            Limb(HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftHand, .042f, 2, -5, 130, 40, 8, true),
            Limb(HumanBodyBones.RightUpperArm, HumanBodyBones.Spine, HumanBodyBones.RightLowerArm, .05f, 2.5f, -80, 80, 40, 95, true),
            Limb(HumanBodyBones.RightLowerArm, HumanBodyBones.RightUpperArm, HumanBodyBones.RightHand, .042f, 2, -5, 130, 40, 8, true),
            Limb(HumanBodyBones.LeftUpperLeg, HumanBodyBones.Hips, HumanBodyBones.LeftLowerLeg, .075f, 8, -25, 90, 20, 35, false),
            Limb(HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftFoot, .055f, 5, -3, 125, 10, 6, false),
            Limb(HumanBodyBones.RightUpperLeg, HumanBodyBones.Hips, HumanBodyBones.RightLowerLeg, .075f, 8, -25, 90, 20, 35, false),
            Limb(HumanBodyBones.RightLowerLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightFoot, .055f, 5, -3, 125, 10, 6, false),
        };

        static Part Limb(HumanBodyBones bone, HumanBodyBones parent, HumanBodyBones toward, float radius, float mass,
            float low, float high, float twist, float swing, bool arm) => new Part
        {
            Bone = bone, Parent = parent, Toward = toward, Radius = radius, Mass = mass, Low = low, High = high, Twist = twist, Swing = swing, Arm = arm,
        };

        // 땅·자연물·건축물(기본 레이어)하고만 부딪친다. 레이어는 카메라·화살·상호작용 광선이 보지 않는 Ignore Raycast.
        const int Layer = 2;
        const int Solid = 1 | (1 << WorldLayers.Ground) | (1 << WorldLayers.Obstacle);
        const float MaxSpeed = 10, MaxSpin = 12;
        // 발 위치에서 이만큼(m)까지는 자유롭게 구르고, 넘으면 당긴다. LostGap보다 멀어지면(땅을 뚫음 등) 발 위치로 옮긴다.
        const float FreeGap = .45f, LostGap = 2.5f;
        // 랙돌 자세에서 일어나는 클립으로 섞는 시간(초).
        const float BlendSeconds = .55f;

        readonly Transform root, model, hips, head;
        // 깨어날 때 root를 누워 있던 방향으로 돌려도 되는지. 남의 아바타는 방향을 네트워크가 정하므로 돌리지 않는다.
        readonly bool turnRoot;
        readonly Transform[] partBones;
        // 골반 아래 모든 뼈. 쓰러진 동안 물리로 돌지 않는 뼈(목·손가락 등)는 쓰러진 순간의 모양을 지킨다.
        readonly Transform[] skeleton;
        readonly Quaternion[] held;
        readonly Pose[] rest;
        // 부위마다 다음 뼈까지의 길이(m)와 기준 자세에서의 방향(모델 공간).
        readonly float[] lengths;
        readonly Vector3[] towards;
        readonly PhysicsMaterial surface;
        readonly Rigidbody[] bodies;
        GameObject holder;
        // 1 = 랙돌 그대로, 깨어난 뒤 0까지 준다.
        float weight;
        bool aligned;
        Vector3 hipsOffset, lying;
        Quaternion hipsRotation;

        /// <summary>물리로 쓰러져 있는 중(깨어나 섞이는 동안은 false).</summary>
        public bool Down => holder != null;

        /// <summary>root는 발 위치를 가진 오브젝트, model은 그 밑의 휴머노이드 모델. 뼈가 모자라면 null(예전처럼 눕는 클립만 쓴다).</summary>
        public static SurvivorRagdoll Create(Transform root, GameObject model, bool turnRoot)
        {
            var animator = model.GetComponentInChildren<Animator>();
            var skin = model.GetComponentInChildren<SkinnedMeshRenderer>();
            if (animator == null || !animator.isHuman || skin == null || skin.sharedMesh == null) return null;
            var bones = new Transform[Parts.Length];
            var rest = new Pose[Parts.Length];
            var binds = skin.sharedMesh.bindposes;
            for (int i = 0; i < Parts.Length; i++)
            {
                bones[i] = animator.GetBoneTransform(Parts[i].Bone);
                if (bones[i] == null || !RestPose(skin, binds, bones[i], model.transform, out rest[i]))
                {
                    Debug.LogWarning("SurvivorRagdoll: '" + Parts[i].Bone + "' 뼈가 없어 쓰러질 때 물리를 쓰지 않습니다.", model);
                    return null;
                }
            }
            return new SurvivorRagdoll(root, model.transform, turnRoot, animator, skin, binds, bones, rest);
        }

        // 몸 메시가 묶인 기준 자세(팔을 벌리고 똑바로 선 자세)에서 뼈의 자리(모델 공간). FBX 뼈대에 저장된 자세는 팔다리가
        // 돌아가 있어 관절 한계의 기준으로 쓸 수 없다(SurvivorSkin과 같은 이유).
        static bool RestPose(SkinnedMeshRenderer skin, Matrix4x4[] binds, Transform bone, Transform model, out Pose pose)
        {
            int index = Array.IndexOf(skin.bones, bone);
            pose = default;
            if (index < 0 || index >= binds.Length) return false;
            var at = model.worldToLocalMatrix * skin.transform.localToWorldMatrix * binds[index].inverse;
            pose = new Pose(at.GetColumn(3), at.rotation);
            return true;
        }

        SurvivorRagdoll(Transform root, Transform model, bool turnRoot, Animator animator, SkinnedMeshRenderer skin, Matrix4x4[] binds,
            Transform[] bones, Pose[] rest)
        {
            this.root = root;
            this.model = model;
            this.turnRoot = turnRoot;
            this.rest = rest;
            partBones = bones;
            hips = bones[0];
            head = bones[2];
            skeleton = hips.GetComponentsInChildren<Transform>();
            held = new Quaternion[skeleton.Length];
            bodies = new Rigidbody[Parts.Length];
            lengths = new float[Parts.Length];
            towards = new Vector3[Parts.Length];
            for (int i = 0; i < Parts.Length; i++)
            {
                // 머리는 다음 뼈가 없어 위쪽으로 둔다.
                var way = Vector3.up * .16f;
                if (Parts[i].Toward != None)
                {
                    var next = animator.GetBoneTransform(Parts[i].Toward);
                    if (next != null && RestPose(skin, binds, next, model, out var end)) way = end.position - rest[i].position;
                }
                lengths[i] = Mathf.Max(.05f, way.magnitude * model.lossyScale.y);
                towards[i] = way.normalized;
            }
            surface = new PhysicsMaterial("Survivor") { dynamicFriction = .7f, staticFriction = .8f, bounciness = 0 };
        }

        /// <summary>지금 자세에서 힘을 빼고 쓰러뜨린다. velocity는 밀려나던 속도(m/s).</summary>
        public void Drop(Vector3 velocity)
        {
            Cancel();
            holder = new GameObject("Survivor ragdoll");
            var colliders = new Collider[Parts.Length];
            // 관절 한계는 만들 때의 자세를 0으로 잰다. 그래서 기준 자세로 먼저 세워 만들고, 다 만든 뒤 지금 자세로 옮긴다.
            for (int i = 0; i < Parts.Length; i++)
            {
                var part = Parts[i];
                var go = new GameObject(part.Bone.ToString()) { layer = Layer };
                go.transform.SetParent(holder.transform, false);
                go.transform.SetPositionAndRotation(model.TransformPoint(rest[i].position), model.rotation * rest[i].rotation);
                var body = bodies[i] = go.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.mass = part.Mass;
                body.linearDamping = .05f;
                body.angularDamping = part.Parent == None ? 1.2f : .8f;
                body.maxAngularVelocity = MaxSpin;
                body.maxLinearVelocity = MaxSpeed;
                body.maxDepenetrationVelocity = 2;
                body.solverIterations = 16;
                body.solverVelocityIterations = 6;
                colliders[i] = Shape(part, go.transform, lengths[i], model.rotation * towards[i]);
                if (part.Parent != None) Join(part, body, bodies[Index(part.Parent)]);
            }
            // 이어진 부위는 겹쳐 있으므로 서로 통과한다. 살아 있는 사람·동물의 몸(CharacterController)도 밀거나 막지 않는다.
            for (int i = 0; i < colliders.Length; i++)
                for (int k = i + 1; k < colliders.Length; k++) Physics.IgnoreCollision(colliders[i], colliders[k]);
            foreach (var walker in UnityEngine.Object.FindObjectsByType<CharacterController>(FindObjectsSortMode.None))
                foreach (var collider in colliders) Physics.IgnoreCollision(walker, collider);

            for (int i = 0; i < Parts.Length; i++)
                bodies[i].transform.SetPositionAndRotation(partBones[i].position, partBones[i].rotation);
            Physics.SyncTransforms();
            velocity = Vector3.ClampMagnitude(velocity, 5);
            // 윗몸이 더 빨리 움직이게 해서, 선 채로 주저앉지 않고 밀린 쪽으로 넘어간다.
            float foot = root.position.y;
            for (int i = 0; i < Parts.Length; i++)
            {
                var body = bodies[i];
                body.isKinematic = false;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.linearVelocity = velocity * Mathf.Clamp(body.position.y - foot, .2f, 1.6f);
            }
            for (int i = 0; i < skeleton.Length; i++) held[i] = skeleton[i].localRotation;
            weight = 1;
        }

        static int Index(HumanBodyBones bone)
        {
            for (int i = 0; i < Parts.Length; i++)
                if (Parts[i].Bone == bone) return i;
            return 0;
        }

        Collider Shape(Part part, Transform bone, float length, Vector3 way)
        {
            var shape = new GameObject("Shape") { layer = Layer }.transform;
            shape.SetParent(bone, false);
            shape.SetPositionAndRotation(bone.position + way * (length * .5f), Quaternion.LookRotation(model.forward, way));
            Collider collider;
            if (part.Width > 0)
            {
                var box = shape.gameObject.AddComponent<BoxCollider>();
                box.size = new Vector3(part.Width, length, part.Depth);
                collider = box;
            }
            else
            {
                var capsule = shape.gameObject.AddComponent<CapsuleCollider>();
                capsule.radius = part.Radius;
                capsule.height = Mathf.Max(length + part.Radius, part.Radius * 2);
                collider = capsule;
            }
            collider.sharedMaterial = surface;
            collider.excludeLayers = ~Solid;
            return collider;
        }

        void Join(Part part, Rigidbody body, Rigidbody parent)
        {
            var bone = body.transform;
            var joint = body.gameObject.AddComponent<ConfigurableJoint>();
            joint.connectedBody = parent;
            joint.anchor = Vector3.zero;
            // +쪽으로 돌면 접힌다: 무릎은 뒤로, 허벅지·몸통·고개는 앞으로, 팔은 몸 앞으로.
            bool left = part.Bone == HumanBodyBones.LeftUpperArm || part.Bone == HumanBodyBones.LeftLowerArm;
            bool knee = part.Bone == HumanBodyBones.LeftLowerLeg || part.Bone == HumanBodyBones.RightLowerLeg;
            bool thigh = part.Bone == HumanBodyBones.LeftUpperLeg || part.Bone == HumanBodyBones.RightUpperLeg;
            var fold = part.Arm ? left ? model.up : -model.up : thigh ? -model.right : model.right;
            if (knee) fold = model.right;
            var along = part.Arm ? model.right : model.up;
            // ConfigurableJoint의 X 한계는 축을 도는 방향과 부호가 반대라 축을 뒤집어 준다.
            joint.axis = bone.InverseTransformDirection(-fold);
            joint.secondaryAxis = bone.InverseTransformDirection(along);
            joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Locked;
            joint.angularXMotion = joint.angularYMotion = joint.angularZMotion = ConfigurableJointMotion.Limited;
            joint.lowAngularXLimit = new SoftJointLimit { limit = part.Low };
            joint.highAngularXLimit = new SoftJointLimit { limit = part.High };
            joint.angularYLimit = new SoftJointLimit { limit = part.Twist };
            joint.angularZLimit = new SoftJointLimit { limit = part.Swing };
            joint.rotationDriveMode = RotationDriveMode.Slerp;
            // 힘이 빠진 몸이라도 팔다리가 휘청거리지 않게 조금 버틴다.
            joint.slerpDrive = new JointDrive { positionSpring = 0, positionDamper = part.Mass * .25f, maximumForce = float.MaxValue };
            joint.projectionMode = JointProjectionMode.PositionAndRotation;
            joint.projectionDistance = .02f;
            joint.projectionAngle = 10;
            joint.enablePreprocessing = false;
        }

        /// <summary>깨어났다: 물리를 끝내고 지금 자세에서 일어나는 클립으로 섞는다. 그사이 멀리 옮겨졌으면 섞지 않는다.</summary>
        public void Release()
        {
            if (!Down) return;
            // 이 프레임의 클립 자세는 Apply가 읽어야 하므로 되돌려 놓는다.
            var clipHips = new Pose(hips.position, hips.rotation);
            var clip = new Quaternion[skeleton.Length];
            for (int i = 0; i < skeleton.Length; i++) clip[i] = skeleton[i].localRotation;
            Write();
            hipsRotation = hips.rotation;
            hipsOffset = hips.position - root.position;
            lying = Flat(head.position - hips.position);
            for (int i = 0; i < skeleton.Length; i++)
            {
                held[i] = skeleton[i].localRotation;
                skeleton[i].localRotation = clip[i];
            }
            hips.SetPositionAndRotation(clipHips.position, clipHips.rotation);
            Clear();
            aligned = !turnRoot;
            weight = hipsOffset.sqrMagnitude < LostGap * LostGap ? 1 : 0;
        }

        /// <summary>섞지 않고 바로 끝낸다(업힘, 물에 빠짐, 거점으로 옮겨짐).</summary>
        public void Cancel()
        {
            Clear();
            weight = 0;
        }

        /// <summary>
        /// 이 프레임의 클립 자세 위에 랙돌 자세를 덮는다. 자세를 정하는 다른 코드가 모두 끝난 뒤(LateUpdate) 부른다.
        /// </summary>
        public void Apply(float dt)
        {
            if (Down)
            {
                Tether(dt);
                Write();
                return;
            }
            if (weight <= 0) return;
            if (!aligned)
            {
                // 누워 있던 방향 그대로 일어나게, 깨어난 첫 프레임에 한 번 몸을 돌린다.
                aligned = true;
                var clip = Flat(head.position - hips.position);
                if (lying.sqrMagnitude > .04f && clip.sqrMagnitude > .04f)
                    root.Rotate(Vector3.up, Vector3.SignedAngle(clip, lying, Vector3.up), Space.World);
            }
            float mix = Mathf.SmoothStep(0, 1, weight);
            var hipsAt = Vector3.Lerp(hips.position, root.position + hipsOffset, mix);
            var hipsTurn = Quaternion.Slerp(hips.rotation, hipsRotation, mix);
            for (int i = 0; i < skeleton.Length; i++) skeleton[i].localRotation = Quaternion.Slerp(skeleton[i].localRotation, held[i], mix);
            hips.SetPositionAndRotation(hipsAt, hipsTurn);
            weight = Mathf.MoveTowards(weight, 0, dt / BlendSeconds);
        }

        // 물리 뼈대의 자세를 뼈에 쓴다. 부모부터 차례로 써야 자식이 맞는다(Parts·skeleton 모두 부모가 먼저).
        void Write()
        {
            for (int i = 0; i < skeleton.Length; i++) skeleton[i].localRotation = held[i];
            hips.position = bodies[0].transform.position;
            for (int i = 0; i < Parts.Length; i++) partBones[i].rotation = bodies[i].transform.rotation;
        }

        void Tether(float dt)
        {
            var gap = bodies[0].position - root.position;
            if (gap.sqrMagnitude > LostGap * LostGap)
            {
                var back = Vector3.up * .3f - gap;
                foreach (var body in bodies)
                {
                    body.position += back;
                    body.linearVelocity = Vector3.zero;
                }
                return;
            }
            gap.y = 0;
            float far = gap.magnitude;
            if (far <= FreeGap) return;
            var way = gap / far;
            // 더 멀어지는 속도는 없애고, 넘은 만큼 천천히 당긴다.
            float leave = Vector3.Dot(bodies[0].linearVelocity, way);
            float pull = Mathf.Max(0, leave) * Mathf.Clamp01(dt * 12) + (far - FreeGap) * 20 * dt;
            foreach (var body in bodies) body.AddForce(-way * pull, ForceMode.VelocityChange);
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);

        void Clear()
        {
            if (holder == null) return;
            // Destroy는 프레임 끝에야 지우므로, 같은 프레임에 다시 쓰러져도 겹치지 않게 먼저 끈다.
            holder.SetActive(false);
            UnityEngine.Object.Destroy(holder);
            holder = null;
            Array.Clear(bodies, 0, bodies.Length);
        }

        public void Dispose()
        {
            Cancel();
            UnityEngine.Object.Destroy(surface);
        }
    }
}

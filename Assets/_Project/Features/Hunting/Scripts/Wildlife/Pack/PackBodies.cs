using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // Animal pack 네발짐승(늑대·사슴·멧돼지)의 몸 치수. 셋 다 뼈대 짜임이 같고(<이름>_ROOT·Spine·Neck·Head·FrontLeg·HindLeg)
    // 이름 앞부분만 다르다. 위치는 ProjectCE > Hunting > Probe Animal Pack(모델 크기 1, 미터)에서 읽었다.
    public static class PackBodies
    {
        /// <summary>몸 치수(모델 크기 1). 화살 판정 캡슐(엉덩이~주둥이), 몸 두께, 머리 판정 반지름.</summary>
        public sealed class Profile
        {
            public PackSpecies species;
            public string prefix;
            public Vector3 rump, snout;
            public float bodyRadius, headReach;
            public PackRagdoll.Part[] parts;
        }

        public static readonly Profile Wolf = new Profile
        {
            species = PackSpecies.Wolf,
            prefix = "Wolf_",
            rump = new Vector3(0, .66f, -.38f),
            snout = new Vector3(0, .76f, .90f),
            bodyRadius = .17f,
            headReach = .26f,
            // 합계 약 43kg.
            parts = Build("Wolf_", trunkWidth: .20f, trunkHeight: .28f, trunkMass: 26, neckRadius: .085f, headRadius: .08f, headTo: "Head_JawEndSHJnt",
                upperRadius: .055f, lowerRadius: .032f, legMass: 1.6f, tailTo: "Tail_01_03SHJnt",
                front: new[] { "FrontLeg_HipSHJnt", "FrontLeg_KneeSHJnt", "FrontLeg_AnkleSHJnt", "FrontLeg_BallSHJnt" },
                hind: new[] { "HindLeg_HipSHJnt", "HindLeg_Knee1SHJnt", "HindLeg_Knee2SHJnt", "HindLeg_BallSHJnt" }),
        };

        public static readonly Profile Deer = new Profile
        {
            species = PackSpecies.Deer,
            prefix = "Deer_",
            rump = new Vector3(0, .86f, -.42f),
            snout = new Vector3(0, 1.17f, 1.05f),
            bodyRadius = .2f,
            headReach = .24f,
            // 합계 약 70kg.
            parts = Build("Deer_", trunkWidth: .26f, trunkHeight: .36f, trunkMass: 44, neckRadius: .075f, headRadius: .08f, headTo: "Head_JawEndSHJnt",
                upperRadius: .055f, lowerRadius: .03f, legMass: 2.2f, tailTo: "Tail_01_03SHJnt",
                front: new[] { "FrontLeg_HipSHJnt", "FrontLeg_Knee1SHJnt", "FrontLeg_Knee2SHJnt", "FrontLeg_BallSHJnt" },
                hind: new[] { "HindLeg_HipSHJnt", "HindLeg_Knee1SHJnt", "HindLeg_Knee2SHJnt", "HindLeg_BallSHJnt" }),
        };

        public static readonly Profile Boar = new Profile
        {
            species = PackSpecies.Boar,
            prefix = "WildBoar_",
            rump = new Vector3(0, .62f, -.55f),
            snout = new Vector3(0, .62f, .95f),
            bodyRadius = .25f,
            headReach = .4f,
            // 합계 약 88kg(예전 BoarRagdoll과 같게).
            parts = Build("WildBoar_", trunkWidth: .36f, trunkHeight: .44f, trunkMass: 62, neckRadius: .14f, headRadius: .12f, headTo: "Nose_01_02SHJnt",
                upperRadius: .07f, lowerRadius: .042f, legMass: 2.4f, tailTo: "Tail_01_03SHJnt",
                front: new[] { "FrontLeg_HipSHJnt", "FrontLeg_Knee1SHJnt", "FrontLeg_Knee2SHJnt", "FrontLeg_BallSHJnt" },
                hind: new[] { "HindLeg_HipSHJnt", "HindLeg_Knee1SHJnt", "HindLeg_Knee2SHJnt", "HindLeg_BallSHJnt" }),
        };

        // ---- CastEmber 모델(12-17). 뼈 이름이 팩과 다르다(Pelvis·Chest·Head ...). 위치는 Blender에서 IDLE 첫 프레임을 잰 값(모델 크기 1, 미터).

        /// <summary>늑대 굴 우두머리(CastEmber 우두머리 늑대 156cm R1). 골반 높이 1m, 귀 끝 1.56m.</summary>
        public static readonly Profile AlphaWolf = new Profile
        {
            species = PackSpecies.Wolf,
            rump = new Vector3(0, 1.0f, -.5f),
            snout = new Vector3(0, 1.12f, 1.0f),
            // 몸통(폭 .34·높이 .46)보다 판정이 두꺼우면 화살이 털 밖 허공에 박혀 보여서 높이에 맞춘다(12-17).
            bodyRadius = .24f,
            headReach = .38f,
            // 합계 약 95kg.
            parts = CastEmber(neck: "Neck", head: "Head", headTo: "Jaw", headLength: .32f, tail: "Tail.01", tailTo: "Tail.03",
                front: new[] { "UpperArm", "Forearm", "Carpus", "ForePaw" }, hind: new[] { "Thigh", "Shin", "Metatarsus", "HindPaw" },
                trunkWidth: .34f, trunkHeight: .46f, trunkMass: 60, neckRadius: .15f, headRadius: .13f, upper: .1f, lower: .055f, legMass: 3.5f),
        };

        /// <summary>박치기 바위 서식지 대머리 멧돼지(CastEmber 대머리 멧돼지 R2, 길이 1.74m·높이 1.22m).</summary>
        public static readonly Profile BaldBoar = new Profile
        {
            species = PackSpecies.Boar,
            rump = new Vector3(0, .78f, -.6f),
            snout = new Vector3(0, .62f, .92f),
            bodyRadius = .32f,
            headReach = .38f,
            // 합계 약 120kg. 머리는 아래턱(Jaw)이 아래를 향해 있어 앞쪽으로 길이만 준다.
            parts = CastEmber(neck: "Neck.Base", head: "Head", headTo: null, headLength: .42f, tail: "Tail.Base", tailTo: "Tail.Tip",
                front: new[] { "UpperArm", "Forearm", "ForePastern", "ForeHoof" }, hind: new[] { "Thigh", "Shin", "HindPastern", "HindHoof" },
                trunkWidth: .5f, trunkHeight: .56f, trunkMass: 85, neckRadius: .2f, headRadius: .16f, upper: .1f, lower: .055f, legMass: 3.5f),
        };

        // CastEmber 네발짐승: 골반(Pelvis→Chest)·가슴(Chest→목) 두 상자, 목 하나, 머리 하나, 꼬리 하나, 다리마다 세 마디. 좌우는 .L·.R.
        static PackRagdoll.Part[] CastEmber(string neck, string head, string headTo, float headLength, string tail, string tailTo,
            string[] front, string[] hind, float trunkWidth, float trunkHeight, float trunkMass, float neckRadius, float headRadius,
            float upper, float lower, float legMass)
        {
            var parts = new List<PackRagdoll.Part>
            {
                new PackRagdoll.Part { bone = "Pelvis", toward = "Chest", role = PackRagdoll.Role.Pelvis,
                    width = trunkWidth, height = trunkHeight, mass = trunkMass * .5f },
                new PackRagdoll.Part { bone = "Chest", parent = "Pelvis", toward = neck, role = PackRagdoll.Role.Chest,
                    width = trunkWidth * 1.05f, height = trunkHeight * 1.1f, mass = trunkMass * .5f, fold = 15, twist = 10, swing = 15 },
                new PackRagdoll.Part { bone = neck, parent = "Chest", toward = head, role = PackRagdoll.Role.Neck,
                    radius = neckRadius, mass = trunkMass * .06f, fold = 35, twist = 20, swing = 35 },
                new PackRagdoll.Part { bone = head, parent = neck, toward = headTo, length = headLength, role = PackRagdoll.Role.Head,
                    radius = headRadius, mass = trunkMass * .09f, fold = 30, twist = 15, swing = 25 },
                new PackRagdoll.Part { bone = tail, parent = "Pelvis", toward = tailTo,
                    radius = lower, mass = legMass * .2f, fold = 50, twist = 20, swing = 50 },
            };
            foreach (var side in new[] { ".L", ".R" })
            {
                CastEmberLeg(parts, front, side, "Chest", upper, lower, legMass);
                CastEmberLeg(parts, hind, side, "Pelvis", upper, lower, legMass);
            }
            return parts.ToArray();
        }

        static void CastEmberLeg(List<PackRagdoll.Part> parts, string[] joints, string side, string trunk, float upper, float lower, float mass)
        {
            string parent = trunk;
            for (int i = 0; i < 3; i++)
            {
                parts.Add(new PackRagdoll.Part
                {
                    bone = joints[i] + side, parent = parent, toward = joints[i + 1] + side,
                    radius = i == 0 ? upper : lower, mass = mass * (i == 0 ? .55f : i == 1 ? .3f : .15f) * 2,
                    fold = i == 0 ? 60 : 70, twist = 10, swing = i == 0 ? 20 : 15,
                });
                parent = joints[i] + side;
            }
        }

        // 몸통은 골반(ROOT→Spine_03)·가슴(Spine_03→Spine_Top) 두 상자, 목 하나, 머리 하나, 꼬리 하나, 다리마다 세 마디.
        // 사이에 낀 뼈(Spine_01·02·04, 쇄골)는 몸을 만들지 않고 부모를 따라간다.
        static PackRagdoll.Part[] Build(string p, float trunkWidth, float trunkHeight, float trunkMass, float neckRadius, float headRadius,
            string headTo, float upperRadius, float lowerRadius, float legMass, string tailTo, string[] front, string[] hind)
        {
            const string Pelvis = "ROOTSHJnt", Chest = "Spine_03SHJnt";
            var parts = new List<PackRagdoll.Part>
            {
                new PackRagdoll.Part { bone = p + Pelvis, toward = p + Chest, role = PackRagdoll.Role.Pelvis,
                    width = trunkWidth, height = trunkHeight, mass = trunkMass * .5f },
                new PackRagdoll.Part { bone = p + Chest, parent = p + Pelvis, toward = p + "Spine_TopSHJnt", role = PackRagdoll.Role.Chest,
                    width = trunkWidth * 1.05f, height = trunkHeight * 1.1f, mass = trunkMass * .5f, fold = 15, twist = 10, swing = 15 },
                new PackRagdoll.Part { bone = p + "Neck_01SHJnt", parent = p + Chest, toward = p + "Neck_TopSHJnt", role = PackRagdoll.Role.Neck,
                    radius = neckRadius, mass = trunkMass * .06f, fold = 35, twist = 20, swing = 35 },
                new PackRagdoll.Part { bone = p + "Neck_TopSHJnt", parent = p + "Neck_01SHJnt", toward = p + headTo, role = PackRagdoll.Role.Head,
                    radius = headRadius, mass = trunkMass * .09f, fold = 30, twist = 15, swing = 25 },
                new PackRagdoll.Part { bone = p + "Tail_01_01SHJnt", parent = p + Pelvis, toward = p + tailTo,
                    radius = lowerRadius, mass = legMass * .2f, fold = 50, twist = 20, swing = 50 },
            };
            foreach (var side in new[] { "l_", "r_" })
            {
                Leg(parts, p + side, front, p + Chest, upperRadius, lowerRadius, legMass);
                Leg(parts, p + side, hind, p + Pelvis, upperRadius, lowerRadius, legMass);
            }
            return parts.ToArray();
        }

        static void Leg(List<PackRagdoll.Part> parts, string p, string[] joints, string trunk, float upper, float lower, float mass)
        {
            string parent = trunk;
            for (int i = 0; i < 3; i++)
            {
                parts.Add(new PackRagdoll.Part
                {
                    bone = p + joints[i], parent = parent, toward = p + joints[i + 1],
                    radius = i == 0 ? upper : lower, mass = mass * (i == 0 ? .55f : i == 1 ? .3f : .15f) * 2,
                    fold = i == 0 ? 60 : 70, twist = 10, swing = i == 0 ? 20 : 15,
                });
                parent = p + joints[i];
            }
        }

        /// <summary>모델이 몸(body)의 +Z를 보게 돌린다(팩 모델은 원래 +Z지만, 몸에 붙일 때 기울어진 경우를 위해 골반 → 머리로 맞춘다).</summary>
        public static void FaceForward(Transform body, Transform model, Profile profile)
        {
            FaceForward(body, model, profile.prefix + "ROOTSHJnt", profile.prefix + "Neck_TopSHJnt");
        }

        /// <summary>골반 뼈(pelvisBone) → 머리 뼈(headBone)가 몸(body)의 +Z를 보게 모델을 돌린다. CastEmber 모델(Pelvis·Head)에도 쓴다.</summary>
        public static void FaceForward(Transform body, Transform model, string pelvisBone, string headBone)
        {
            Transform pelvis = null, head = null;
            foreach (var t in model.GetComponentsInChildren<Transform>())
            {
                if (t.name == pelvisBone) pelvis = t;
                else if (t.name == headBone) head = t;
            }
            if (!pelvis || !head) throw new System.InvalidOperationException("Missing bone: " + pelvisBone + "/" + headBone + " (" + model.name + ")");
            var ahead = body.InverseTransformDirection(head.position - pelvis.position);
            ahead.y = 0;
            if (ahead.sqrMagnitude < 1e-6f) return;
            model.localRotation = Quaternion.AngleAxis(Vector3.SignedAngle(ahead, Vector3.forward, Vector3.up), Vector3.up) * model.localRotation;
        }
    }
}

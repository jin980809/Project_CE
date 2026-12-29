using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // Animal pack 모델을 꺼내는 곳. 팩 모델은 모두 머리가 +Z, 땅 동물은 발이 y=0, 물고기·상어는 몸 가운데가 y=0이다
    // (ProjectCE > Hunting > Probe Animal Pack으로 확인, 12-15). 크기만 종마다 섬에 맞게 줄인다.
    public static class PackModels
    {
        // 리그 FBX 이름(확장자 없이). 같은 폴더의 다른 FBX는 애니메이션만 들어 있다.
        static readonly Dictionary<PackSpecies, string> Rigs = new Dictionary<PackSpecies, string>
        {
            { PackSpecies.Wolf, "Wolf_Rig" },
            { PackSpecies.Deer, "Deer_Rig" },
            { PackSpecies.Boar, "WildBoar_Rig" },
            { PackSpecies.Rabbit, "WildRabbit_Rig" },
            { PackSpecies.Rat, "rat_rig_exp" },
            { PackSpecies.Perch, "perch_fish_rig_exp" },
            { PackSpecies.Pike, "pike_rig_exp" },
            { PackSpecies.Salmon, "salmon_rig_exp" },
            { PackSpecies.Crab, "crab_rig" },
            { PackSpecies.Frog, "common_frog_rig_exp" },
            { PackSpecies.Snail, "snail_rig_exp" },
            { PackSpecies.Butterfly, "butterfly_rig_exp" },
            { PackSpecies.Viper, "Viper_Rig" },
            { PackSpecies.Goose, "swan_goose_rig_exp" },
            { PackSpecies.Shark, "great_white_shark_rig_exp" },
            { PackSpecies.Chicken, "Chicken_Rig" },
        };

        /// <summary>
        /// 섬에서 쓰는 기본 크기(팩 원본 = 1). 팩 개구리·달팽이는 30cm 가까이 되고 독사는 1.5m라서 실제 크기에 가깝게 줄였다.
        /// 바다 물고기는 처음 값(0.5~0.55)이 작아 보여서 2배로 키웠다(12-15, 길이 0.64~0.8m).
        /// 늑대·사슴·멧돼지·토끼·쥐는 원본 크기 그대로(늑대 몸길이 약 1.7m, 사슴 어깨 약 1.2m).
        /// </summary>
        public static float Scale(PackSpecies species)
        {
            switch (species)
            {
                case PackSpecies.Perch: return 1.1f;
                case PackSpecies.Pike: return 1f;
                case PackSpecies.Salmon: return 1.1f;
                case PackSpecies.Frog: return .4f;
                case PackSpecies.Snail: return .45f;
                case PackSpecies.Butterfly: return .7f;
                case PackSpecies.Viper: return .6f;
                case PackSpecies.Shark: return .8f;
                // 원본은 키가 61cm. 실제 크기에 가까운 52cm(.85)는 플레이해 보니 너무 작아 약 80cm로 키웠다(12-23 사용자).
                case PackSpecies.Chicken: return 1.3f;
                default: return 1;
            }
        }

        /// <summary>
        /// 잡힌 물고기(창 끝·낚싯줄에 걸린 것): 움직이지 않는 팩 물고기. 세 종을 모두 넣어 두고 ShowCaught로 잡은 종만 보인다. 헤엄치는 물고기와 같은 모델이다.
        /// ItemModelShape.Fish와 같은 축(머리 +z, 등 +y, 몸 가운데가 원점)이고 크기는 Scale × scale. 모델이 없으면 null.
        /// </summary>
        public static Transform Caught(string name, Transform parent, float scale = 1)
        {
            foreach (var type in CaughtKinds)
                if (!Prefab(FishOf(type))) return null;
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            foreach (var type in CaughtKinds) AddCaught(root, type);
            ShowCaught(root, ResourceType.Salmon);
            root.localScale = Vector3.one * scale;
            return root;
        }

        static readonly ResourceType[] CaughtKinds = { ResourceType.Perch, ResourceType.Pike, ResourceType.Salmon };

        /// <summary>물고기 아이템의 팩 모델.</summary>
        public static PackSpecies FishOf(ResourceType type) =>
            type == ResourceType.Perch ? PackSpecies.Perch : type == ResourceType.Pike ? PackSpecies.Pike : PackSpecies.Salmon;

        /// <summary>Caught로 만든 물고기를 잡은 종으로 바꿔 보인다. 팩 모델이 아니면(예비 모양) 그대로 둔다.</summary>
        public static void ShowCaught(Transform caught, ResourceType type)
        {
            if (!caught || !caught.Find(type.ToString())) return;
            foreach (var kind in CaughtKinds)
            {
                var model = caught.Find(kind.ToString());
                if (model) model.gameObject.SetActive(kind == type);
            }
        }

        static void AddCaught(Transform root, ResourceType type)
        {
            var species = FishOf(type);
            var model = Object.Instantiate(Prefab(species), root, false).transform;
            model.name = type.ToString();
            model.localScale = Vector3.one * Scale(species);
            // 보이기만 하는 소품: 애니메이션·부딪힘·그림자를 끈다(기본 자세가 곧게 편 물고기).
            foreach (var animator in model.GetComponentsInChildren<Animator>()) animator.enabled = false;
            foreach (var collider in model.GetComponentsInChildren<Collider>()) Object.Destroy(collider);
            var renderer = model.GetComponentInChildren<Renderer>();
            foreach (var r in model.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (renderer) model.localPosition -= root.InverseTransformPoint(renderer.bounds.center);
        }

        public static string Folder(PackSpecies species) => "Pack/" + species;

        public static GameObject Prefab(PackSpecies species) =>
            Resources.Load<GameObject>("Hunting/Models/" + Folder(species) + "/" + Rigs[species]);

        /// <summary>
        /// 모델을 parent 밑에 만든다. 돌려주는 것은 모델 자체(Animator가 붙을 곳)이고, 크기는 Scale × scale.
        /// 나비는 원본 메시가 원점에서 떨어져 있어서 몸 가운데를 원점으로 옮긴다.
        /// </summary>
        public static GameObject Spawn(PackSpecies species, Transform parent, float scale = 1)
        {
            var prefab = Prefab(species);
            if (!prefab) throw new System.InvalidOperationException("Missing pack model: " + species);
            var model = Object.Instantiate(prefab, parent, false);
            model.name = species.ToString();
            model.transform.localScale = Vector3.one * (Scale(species) * scale);
            if (species == PackSpecies.Butterfly)
            {
                var renderer = model.GetComponentInChildren<Renderer>();
                if (renderer)
                {
                    var center = model.transform.InverseTransformPoint(renderer.bounds.center);
                    model.transform.localPosition -= model.transform.localRotation * Vector3.Scale(center, model.transform.localScale);
                }
            }
            return model;
        }
    }
}

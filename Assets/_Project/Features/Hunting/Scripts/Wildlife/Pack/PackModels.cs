using System.Collections.Generic;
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
        };

        /// <summary>
        /// 섬에서 쓰는 기본 크기(팩 원본 = 1). 팩 개구리·달팽이는 30cm 가까이 되고 독사는 1.5m라서 실제 크기에 가깝게 줄였다.
        /// 늑대·사슴·멧돼지·토끼·쥐는 원본 크기 그대로(늑대 몸길이 약 1.7m, 사슴 어깨 약 1.2m).
        /// </summary>
        public static float Scale(PackSpecies species)
        {
            switch (species)
            {
                case PackSpecies.Perch: return .55f;
                case PackSpecies.Pike: return .5f;
                case PackSpecies.Salmon: return .55f;
                case PackSpecies.Frog: return .4f;
                case PackSpecies.Snail: return .45f;
                case PackSpecies.Butterfly: return .7f;
                case PackSpecies.Viper: return .6f;
                case PackSpecies.Shark: return .8f;
                default: return 1;
            }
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

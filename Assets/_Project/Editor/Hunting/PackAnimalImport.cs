using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ProjectCE.Editor.Hunting
{
    // Animal pack deluxe 동물(Resources/Hunting/Models/Pack/<동물>/)의 임포트 설정.
    // 팩 원본 .meta를 쓰지 않고 FBX만 가져왔기 때문에, 원본 .meta에 있던 클립 구간·반복 여부를 여기 표로 옮겨 적었다.
    // (애니메이션 FBX 하나에 여러 동작이 이어져 있는 것이 많아서, 구간을 지정하지 않으면 다른 동작까지 섞인다)
    // 클립 이름은 FieldMotion이 "이름 끝"으로 찾으므로 서로 끝이 겹치지 않게 지었다(SWIM과 DASH, GLIDE와 RUSH).
    public sealed class PackAnimalImport : AssetPostprocessor
    {
        public const string Root = "Assets/_Project/Features/Hunting/Resources/Hunting/";
        public const string Models = Root + "Models/Pack/";
        public const string Textures = Root + "Textures/Pack/";
        public const string Materials = Root + "Materials/Pack/";

        // 파일 이름(확장자 없이, 소문자) → 클립 이름, 첫 프레임, 끝 프레임, 반복
        static readonly Dictionary<string, (string name, int first, int last, bool loop)> Clips =
            new Dictionary<string, (string, int, int, bool)>
            {
                { "wolf_attack", ("ATTACK", 1, 42, false) },
                { "wolf_die", ("DIE", 1, 125, false) },
                { "wolf_eat", ("EAT", 1, 210, false) },
                { "wolf_howl", ("HOWL", 1, 130, false) },
                { "wolf_idlea", ("IDLE", 1, 210, true) },
                { "wolf_idleb", ("IDLE2", 1, 160, true) },
                { "wolf_idlec", ("IDLE3", 1, 210, true) },
                { "wolf_run", ("RUN", 1, 17, true) },
                { "wolf_walk", ("WALK", 1, 29, true) },

                { "deer_die", ("DIE", 1, 25, false) },
                { "deer_eat", ("EAT", 1, 120, false) },
                { "deer_idle", ("IDLE", 1, 160, true) },
                { "deer_run", ("RUN", 1, 19, true) },
                { "deer_walk", ("WALK", 1, 29, true) },

                { "wildboar_attack", ("ATTACK", 1, 21, false) },
                { "wildboar_die", ("DIE", 1, 19, false) },
                { "wildboar_eat", ("EAT", 1, 180, false) },
                { "wildboar_idle", ("IDLE", 1, 180, true) },
                { "wildboar_run", ("RUN", 1, 15, true) },
                { "wildboar_walk", ("WALK", 1, 29, true) },

                { "wildrabbit_die", ("DIE", 1, 60, false) },
                { "wildrabbit_eat", ("EAT", 1, 60, false) },
                { "wildrabbit_idle", ("IDLE", 1, 239, true) },
                { "wildrabbit_run", ("RUN", 1, 13, true) },
                { "wildrabbit_walk", ("WALK", 1, 19, true) },

                { "rat_die_anim", ("DIE", 250, 280, false) },
                { "rat_idle_anim", ("IDLE", 400, 500, true) },
                { "rat_walk_anim", ("WALK", 10, 50, true) },

                { "perch_fish_swim_anim", ("SWIM", 10, 60, true) },
                { "perch_fish_fastswim_anim", ("DASH", 80, 105, true) },
                { "pike_swim_anim", ("SWIM", 10, 60, true) },
                { "pike_fastswim_anim", ("DASH", 80, 105, true) },
                { "salmon_swim_anim", ("SWIM", 10, 60, true) },
                { "salmon_fastswim_anim", ("DASH", 80, 105, true) },

                { "crab_die_anim", ("DIE", 50, 70, false) },
                { "crab_idle_anim", ("IDLE", 110, 111, true) },
                { "crab_run_anim", ("RUN", 100, 115, true) },
                { "crab_walk_anim", ("WALK", 10, 40, true) },

                { "common_frog_die_anim", ("DIE", 600, 627, false) },
                { "common_frog_idle_anim", ("IDLE", 0, 300, true) },
                { "common_frog_run_anim", ("RUN", 300, 320, true) },
                { "common_frog_walk_anim", ("WALK", 400, 440, true) },

                { "snail_die_anim", ("DIE", 180, 260, false) },
                { "snail_idle_anim", ("IDLE", 400, 670, true) },
                { "snail_walk_anim", ("WALK", 10, 140, true) },

                { "butterfly_fly_cycle_anim_exp", ("FLY", 0, 1536, true) },

                { "viper_attack", ("ATTACK", 1, 50, false) },
                { "viper_die", ("DIE", 1, 60, false) },
                { "viper_fastglide", ("RUSH", 18, 51, true) },
                { "viper_glide", ("GLIDE", 1, 46, true) },
                { "viper_hissing", ("HISS", 1, 40, false) },
                { "viper_idle", ("IDLE", 1, 240, true) },
                { "viper_sleep", ("SLEEP", 1, 90, true) },

                { "swan_goose_die_anim", ("DIE", 500, 530, false) },
                { "swan_goose_eat_anim", ("EAT", 700, 800, false) },
                { "swan_goose_idle_anim", ("IDLE", 100, 400, true) },
                { "swan_goose_run_anim", ("RUN", 60, 75, true) },
                { "swan_goose_walk_anim", ("WALK", 10, 40, true) },

                { "chicken_die", ("DIE", 1, 45, false) },
                { "chicken_eat", ("EAT", 1, 230, false) },
                { "chicken_idle", ("IDLE", 1, 180, true) },
                { "chicken_run", ("RUN", 1, 17, true) },
                { "chicken_walk", ("WALK", 1, 31, true) },

                { "great_white_shark_attack_anim", ("ATTACK", 350, 370, false) },
                { "great_white_shark_fastswim_anim", ("DASH", 250, 300, true) },
                { "great_white_shark_swim_anim", ("SWIM", 80, 186, true) },
            };

        // 동물 폴더 이름 → 텍스처 이름 앞부분(Pack<동물>_BaseColor.png, _Normal.png)은 폴더 이름과 같다.
        static string Animal(string path)
        {
            if (!path.StartsWith(Models)) return null;
            var rest = path.Substring(Models.Length);
            int slash = rest.IndexOf('/');
            return slash > 0 ? rest.Substring(0, slash) : null;
        }

        static bool IsRig(string path) => Path.GetFileNameWithoutExtension(path).ToLowerInvariant().Contains("rig");

        void OnPreprocessModel()
        {
            if (Animal(assetPath) == null) return;
            var model = (ModelImporter)assetImporter;
            model.animationType = ModelImporterAnimationType.Generic;
            model.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            model.useFileScale = true; // 팩 FBX는 cm 단위(뼈대 크기 0.01)라서 켜야 m로 맞는다.
            model.globalScale = 1;
            model.importAnimation = !IsRig(assetPath);
            model.importBlendShapes = false;
            model.importCameras = false;
            model.importLights = false;
            model.isReadable = false;
            model.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        }

        void OnPreprocessAnimation()
        {
            if (Animal(assetPath) == null || IsRig(assetPath)) return;
            var model = (ModelImporter)assetImporter;
            var key = Path.GetFileNameWithoutExtension(assetPath).ToLowerInvariant();
            if (!Clips.TryGetValue(key, out var info))
            {
                Debug.LogWarning("PackAnimalImport: 클립 표에 없는 파일 " + assetPath);
                return;
            }
            var takes = model.defaultClipAnimations;
            if (takes.Length == 0) return;
            var clip = takes[0];
            clip.name = info.name;
            clip.firstFrame = info.first;
            clip.lastFrame = info.last;
            clip.loopTime = info.loop;
            clip.loopPose = false;
            clip.lockRootRotation = false;
            clip.lockRootHeightY = false;
            clip.lockRootPositionXZ = false;
            model.clipAnimations = new[] { clip };
        }

        // 임포트 중에는 머티리얼을 새로 만들 수 없어서(Unity 6) 있는 것만 붙인다.
        // 없으면 아래 OnPostprocessAllAssets가 만든 뒤 리그를 다시 임포트해 이 함수가 다시 불린다.
        Material OnAssignMaterialModel(Material source, Renderer renderer)
        {
            var animal = Animal(assetPath);
            if (animal == null) return null;
            return AssetDatabase.LoadAssetAtPath<Material>(Materials + "Pack" + animal + ".mat");
        }

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            var animals = new HashSet<string>();
            foreach (var path in imported)
            {
                var animal = Animal(path);
                if (animal == null && path.StartsWith(Textures) && path.EndsWith("_BaseColor.png"))
                {
                    var name = Path.GetFileNameWithoutExtension(path);
                    animal = name.Substring(4, name.Length - 4 - "_BaseColor".Length);
                }
                if (animal != null) animals.Add(animal);
            }
            if (animals.Count == 0) return;
            var reimport = new List<string>();
            foreach (var animal in animals)
            {
                bool created = !AssetDatabase.LoadAssetAtPath<Material>(Materials + "Pack" + animal + ".mat");
                if (!EnsureMaterial(animal) || !created) continue;
                var folder = Models + animal;
                if (!AssetDatabase.IsValidFolder(folder)) continue;
                reimport.AddRange(AssetDatabase.FindAssets("t:GameObject", new[] { folder })
                    .Select(AssetDatabase.GUIDToAssetPath).Where(IsRig));
            }
            if (reimport.Count == 0) return;
            EditorApplication.delayCall += () =>
            {
                foreach (var path in reimport) AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            };
        }

        static Material EnsureMaterial(string animal)
        {
            var path = Materials + "Pack" + animal + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (!shader) return null;
                if (!AssetDatabase.IsValidFolder(Materials.TrimEnd('/')))
                    AssetDatabase.CreateFolder(Root + "Materials", "Pack");
                material = new Material(shader) { name = "Pack" + animal };
                AssetDatabase.CreateAsset(material, path);
            }
            var color = AssetDatabase.LoadAssetAtPath<Texture2D>(Textures + "Pack" + animal + "_BaseColor.png");
            var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(Textures + "Pack" + animal + "_Normal.png");
            bool changed = false;
            if (color && material.GetTexture("_BaseMap") != color)
            {
                material.SetTexture("_BaseMap", color);
                changed = true;
            }
            if (normal && material.GetTexture("_BumpMap") != normal)
            {
                material.SetTexture("_BumpMap", normal);
                material.EnableKeyword("_NORMALMAP");
                changed = true;
            }
            material.SetFloat("_Smoothness", animal == "Perch" || animal == "Pike" || animal == "Salmon" || animal == "Shark" || animal == "Frog" ? .55f : .15f);
            if (animal == "Butterfly" && material.GetFloat("_AlphaClip") < .5f)
            {
                // 나비 날개는 텍스처 투명 부분을 잘라 내고, 날개 뒷면도 보이게 한다.
                material.SetFloat("_AlphaClip", 1);
                material.SetFloat("_Cutoff", .5f);
                material.EnableKeyword("_ALPHATEST_ON");
                material.SetFloat("_Cull", 0);
                material.doubleSidedGI = true;
                changed = true;
            }
            if (changed)
            {
                EditorUtility.SetDirty(material);
                AssetDatabase.SaveAssetIfDirty(material);
            }
            return material;
        }
    }
}

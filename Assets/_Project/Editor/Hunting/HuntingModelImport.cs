using System.IO;
using UnityEditor;
using UnityEngine;

namespace ProjectCE.Editor.Hunting
{
    // 사냥 모델·텍스처 임포트 설정을 자동으로 맞춘다. 사람이 Inspector에서 하나씩 바꾸다 빠뜨리지 않게 하려는 것.
    public sealed class HuntingModelImport : AssetPostprocessor
    {
        const string Models = "Assets/_Project/Features/Hunting/Resources/Hunting/Models/";
        const string Textures = "Assets/_Project/Features/Hunting/Resources/Hunting/Textures/";

        // Models/Pack/(Animal pack deluxe)은 PackAnimalImport가 맡는다.
        bool Mine => assetPath.StartsWith(Models) && !assetPath.StartsWith(PackAnimalImport.Models);

        void OnPreprocessModel()
        {
            if (!Mine) return;
            var model = (ModelImporter)assetImporter;
            model.animationType = ModelImporterAnimationType.Generic;
            model.importAnimation = true;
            if (assetPath == Models + "FieldRat.fbx" || assetPath == Models + "FieldBoar.fbx")
                model.useFileScale = true; // 두 FBX 모두 cm 단위라서 켜야 Unity에서 m로 맞는다(끄면 100배).
            model.isReadable = false;
            model.importCameras = false;
            model.importLights = false;
        }

        void OnPreprocessTexture()
        {
            // CastEmber 모델 폴더(Models/AlphaWolf/Textures 등)에 같이 둔 텍스처도 같은 규칙을 따른다.
            if (!assetPath.StartsWith(Textures) && !Mine) return;
            var texture = (TextureImporter)assetImporter;
            var name = Path.GetFileNameWithoutExtension(assetPath);
            if (name.EndsWith("_Normal")) texture.textureType = TextureImporterType.NormalMap;
            // 차폐·거칠기·금속은 색이 아니라 숫자라서 sRGB를 끈다.
            else if (name.EndsWith("_ORM") || name.EndsWith("_Metallic") || name.EndsWith("_metallic") || name.EndsWith("_Roughness")) texture.sRGBTexture = false;
        }

        Material OnAssignMaterialModel(Material source, Renderer renderer)
        {
            if (!Mine) return null;
            // 늑대(CastEmber R4)는 자기 머티리얼 Wolf_Coat(텍스처 털)를 쓴다. 팔레트로 바꾸면 털 무늬가 사라진다.
            if (assetPath == Models + "FieldWolf.fbx") return null;
            // 사슴(CastEmber Graze)도 자기 머티리얼 Deer_Coat를 그대로 쓴다.
            if (assetPath == Models + "FieldDeer.fbx") return null;
            // 새끼 늑대(CastEmber 27-4)도 자기 털 텍스처(Textures/CE_WolfPup_*)를 그대로 쓴다.
            if (assetPath == Models + "WolfPup/CE_WolfPup.fbx") return null;
            // 우두머리 늑대·대머리 멧돼지·흰 앵무새(CastEmber, 12-17)도 자기 텍스처 머티리얼을 쓴다. 텍스처는 같은 폴더(또는 Textures/)에 있다.
            if (assetPath.StartsWith(Models + "AlphaWolf/") || assetPath.StartsWith(Models + "BaldBoar/") || assetPath.StartsWith(Models + "Cockatoo/")) return null;
            // 파랑새(CastEmber 25, 12-22)도 자기 머티리얼(BlueBird/Materials)을 쓴다.
            if (assetPath.StartsWith(Models + "BlueBird/")) return null;
            return AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Features/Hunting/Resources/Hunting/Materials/FieldPalette.mat");
        }
    }
}

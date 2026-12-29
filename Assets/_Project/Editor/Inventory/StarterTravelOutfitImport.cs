using UnityEditor;
using UnityEngine;

namespace ProjectCE.Editor.Inventory
{
    sealed class StarterTravelOutfitImport : AssetPostprocessor
    {
        const string Root = "Assets/_Project/Features/Player/Resources/Player/";
        bool IsOutfit => assetPath == Root + "IslandHawaiianOutfit.fbx" || IsBackpack;
        // 배낭(12-23)도 여행복처럼 생존자 뼈에 묶는다. 등만 감싸 쓰지 않는 뼈가 많지만, 그 뼈로 기준 자세를 재므로 지우지 않는다.
        bool IsBackpack => assetPath == Root + "CE_Backpack.fbx";

        void OnPreprocessModel()
        {
            if (!IsOutfit) return;
            var importer = (ModelImporter)assetImporter;
            importer.globalScale = 1.75f;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.Generic;
            if (IsBackpack) importer.optimizeBones = false;
        }

        void OnPostprocessMaterial(Material material)
        {
            if (!IsOutfit && !assetPath.EndsWith("/WorldProps/stone_knife.fbx", System.StringComparison.Ordinal)
                && !assetPath.EndsWith("/WorldProps/forest_lookout.fbx", System.StringComparison.Ordinal)
                && !assetPath.EndsWith("/WorldProps/island_raft.fbx", System.StringComparison.Ordinal)
                && !assetPath.EndsWith("/WorldProps/raft_flax_sail.fbx", System.StringComparison.Ordinal))
                return;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) return;
            var color = material.color;
            var texture = material.mainTexture;
            material.shader = shader;
            material.SetColor("_BaseColor", color);
            material.SetTexture("_BaseMap", texture);
            material.SetFloat("_Smoothness", .2f);
        }

        void OnPostprocessModel(GameObject model)
        {
            if (!IsOutfit) return;
            var print = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "HibiscusPrint.png");
            if (print == null) return;
            foreach (var renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>())
                foreach (var material in renderer.sharedMaterials)
                    if (material != null && material.name.Contains("Faded sea green linen"))
                    {
                        material.SetTexture("_BaseMap", print);
                        material.SetColor("_BaseColor", Color.white);
                    }
        }
    }
}

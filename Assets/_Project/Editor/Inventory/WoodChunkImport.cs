using System;
using UnityEditor;
using UnityEngine;

namespace ProjectCE.Editor.Inventory
{
    // 바닥 나무토막(12-29)의 껍질에 저장소의 코코넛 줄기 재질을 잇는다. 잘린 면(WoodCut)은 모델의 색을 두고, 게임에서 나이테를 입힌다(GroundItemLook).
    public sealed class WoodChunkImport : AssetPostprocessor
    {
        const string Model = "Assets/_Project/Core/Resources/WorldProps/CE_WoodChunk.fbx";
        const string Bark = "Assets/BK/PureNature_Islands/Models/Trees/Coconut/CoconutTrunk.mat";

        void OnPreprocessModel()
        {
            if (!string.Equals(assetPath, Model, StringComparison.Ordinal)) return;
            var importer = (ModelImporter)assetImporter;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            var bark = AssetDatabase.LoadAssetAtPath<Material>(Bark);
            // 처음 이은 뒤에는 .meta에 남는다. 새로 받은 PC에서 재질보다 모델을 먼저 가져와도 이음이 지워지지 않게 없을 때는 건드리지 않는다.
            if (bark != null) importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "CoconutTrunk"), bark);
        }
    }
}

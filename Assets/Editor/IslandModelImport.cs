using UnityEditor;
using UnityEngine;
using System.IO;

public sealed class IslandModelImport : AssetPostprocessor
{
    void OnPreprocessModel()
    {
        if (!assetPath.StartsWith("Assets/Resources/Models/")) return;
        var model = (ModelImporter)assetImporter;
        bool actor = Path.GetFileNameWithoutExtension(assetPath) != "Island";
        model.animationType = actor ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None;
        model.importAnimation = actor;
        if (assetPath == "Assets/Resources/Models/FieldRat.fbx")
            model.useFileScale = true; // Convert the FBX centimetres to Unity metres.
        model.isReadable = !actor;
        model.importCameras = false;
        model.importLights = false;
    }

    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith("Assets/Resources/Textures/")) return;
        var texture = (TextureImporter)assetImporter;
        var name = Path.GetFileNameWithoutExtension(assetPath);
        if (name.EndsWith("_Normal")) texture.textureType = TextureImporterType.NormalMap;
        // Occlusion, roughness and metal are numbers, not colors.
        else if (name.EndsWith("_ORM")) texture.sRGBTexture = false;
    }

    Material OnAssignMaterialModel(Material source, Renderer renderer)
    {
        if (!assetPath.StartsWith("Assets/Resources/Models/")) return null;
        return AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/FieldPalette.mat");
    }
}

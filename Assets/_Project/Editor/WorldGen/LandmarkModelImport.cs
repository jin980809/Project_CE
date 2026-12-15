using System.IO;
using UnityEditor;

namespace ProjectCE.Editor.WorldGen
{
    // 섬 랜드마크 모델(큰 나무, 동굴 입구)·줍는 돌 모델·텍스처 임포트 설정을 자동으로 맞춘다. 사람이 Inspector에서 하나씩 바꾸다 빠뜨리지 않게 하려는 것.
    public sealed class LandmarkModelImport : AssetPostprocessor
    {
        const string Folder = "Assets/_Project/Features/WorldGen/Resources/WorldGen/Landmarks/";
        const string RockFolder = "Assets/_Project/Features/WorldGen/Resources/WorldGen/Rocks/";

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Folder) && !assetPath.StartsWith(RockFolder)) return;
            var model = (ModelImporter)assetImporter;
            // 런타임에 MeshCollider를 붙이므로(빌드에서도 충돌 메시를 만들 수 있게) 읽기를 켠다.
            model.isReadable = true;
            model.importAnimation = false;
            model.importCameras = false;
            model.importLights = false;
        }

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Folder)) return;
            var texture = (TextureImporter)assetImporter;
            if (Path.GetFileNameWithoutExtension(assetPath).EndsWith("_Normal"))
                texture.textureType = TextureImporterType.NormalMap;
        }
    }
}

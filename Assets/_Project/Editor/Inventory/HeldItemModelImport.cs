using System;
using UnityEditor;

namespace ProjectCE.Editor.Inventory
{
    // 손에 드는 아이템 모델을 읽을 수 있게 가져온다. 작업대 조립 창(12-10)이 재료를 넣은 만큼 부분을 아래부터 채우려고
    // 실행 중에 메시 삼각형을 읽기 때문이다(읽기가 꺼져 있으면 부분 전체를 진하기로만 보여 준다).
    public sealed class HeldItemModelImport : AssetPostprocessor
    {
        const string Folder = "Assets/_Project/Features/Inventory/Art/HeldItems/Models/";

        const string WorldFolder = "Assets/_Project/Core/Resources/WorldProps/";

        public override uint GetVersion() => 1;

        void OnPreprocessModel()
        {
            bool heldModel = assetPath.StartsWith(Folder, StringComparison.Ordinal);
            bool assembledModel = assetPath.StartsWith(WorldFolder, StringComparison.Ordinal)
                && !assetPath.EndsWith("_bones.fbx", StringComparison.OrdinalIgnoreCase);
            if (!heldModel && !assembledModel) return;
            ((ModelImporter)assetImporter).isReadable = true;
        }
    }
}

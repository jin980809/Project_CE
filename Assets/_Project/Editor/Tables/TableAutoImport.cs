using System;
using System.Linq;
using ProjectCE.Core;
using UnityEditor;

namespace ProjectCE.Editor
{
    /// <summary>
    /// Data/Tables의 JSON이 바뀌면 TableImporter를 자동으로 돌립니다.
    /// git pull로 표만 받아도 SO가 맞춰지게 하려는 것이고, 처음 열었을 때 SO가 없으면 한 번 만듭니다.
    /// </summary>
    [InitializeOnLoad]
    internal sealed class TableAutoImport : AssetPostprocessor
    {
        private static bool _queued;

        static TableAutoImport()
        {
            // 스크립트보다 JSON이 먼저 들어온 경우(처음 받은 직후)를 위해 SO가 없으면 한 번 만듭니다.
            if (!System.IO.File.Exists($"{TableImporter.GeneratedDir}/{ItemDatabase.ResourceName}.asset")) Queue();
        }

        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (imported.Concat(deleted).Concat(moved).Concat(movedFrom).Any(IsTable)) Queue();
        }

        private static bool IsTable(string path) =>
            path.StartsWith(TableImporter.TablesDir + "/", StringComparison.Ordinal) && path.EndsWith(".json", StringComparison.OrdinalIgnoreCase);

        // 임포트 콜백 안에서 에셋을 만들면 안 되므로 다음 에디터 틱으로 미룹니다.
        private static void Queue()
        {
            if (_queued) return;
            _queued = true;
            EditorApplication.delayCall += () =>
            {
                _queued = false;
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                TableImporter.Import();
            };
        }
    }
}

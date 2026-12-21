using System.IO;
using ProjectCE.Features.LocalMulti;
using UnityEditor;

namespace ProjectCE.Editor
{
    /// <summary>멀티 성능 기록(<see cref="PerfRecorder"/>)의 에디터 메뉴. 게임 안에서는 F9와 같다.</summary>
    public static class PerfRecordMenu
    {
        private const string TogglePath = "ProjectCE/Test/멀티 성능 기록 시작·끝 (F9)";

        [MenuItem(TogglePath)]
        private static void Toggle() => PerfRecorder.Instance.Toggle();

        [MenuItem(TogglePath, true)]
        private static bool CanToggle() => EditorApplication.isPlaying && PerfRecorder.Instance != null;

        [MenuItem("ProjectCE/Test/멀티 성능 기록 폴더 열기")]
        private static void OpenFolder()
        {
            Directory.CreateDirectory(PerfRecorder.Folder);
            EditorUtility.RevealInFinder(PerfRecorder.Folder);
        }
    }
}

using ProjectCE.Features.Hunting;
using UnityEditor;
using UnityEngine;

namespace ProjectCE.Editor.Hunting
{
    /// <summary>
    /// Play 중에 내 생존자 앞에 동물을 소환하는 테스트 창(12-18, 예전 F7 늑대 소환 대신).
    /// 동물은 방장 기준이라 혼자 플레이나 방장 PC에서만 된다. 멀리 두면 보이지 않는 동안 120m 밖에서 치워지니 가까이 둔다.
    /// </summary>
    public sealed class AnimalSpawnWindow : EditorWindow
    {
        private static readonly (IslandField.DebugAnimal Kind, string Name, bool Group)[] Animals =
        {
            (IslandField.DebugAnimal.Rabbit, "토끼", false),
            (IslandField.DebugAnimal.Rat, "쥐", false),
            (IslandField.DebugAnimal.DeerHerd,"사슴 무리", true),
            (IslandField.DebugAnimal.Boar, "멧돼지", false),
            (IslandField.DebugAnimal.BaldBoar, "대머리 멧돼지 (박치기 바위 서식지)", false),
            (IslandField.DebugAnimal.Wolf, "늑대 (혼자)", false),
            (IslandField.DebugAnimal.WolfPack, "늑대 무리", true),
            (IslandField.DebugAnimal.Bird, "새 (가까운 판다누스 가지)", false),
            (IslandField.DebugAnimal.Chicken, "닭", false),
        };

        private int _count = 1;
        private float _distance = 12f;
        private string _message;

        [MenuItem("ProjectCE/Test/동물 소환")]
        private static void Open() => GetWindow<AnimalSpawnWindow>("동물 소환");

        private void OnInspectorUpdate() => Repaint();

        private void OnGUI()
        {
            var field = Application.isPlaying ? FindFirstObjectByType<IslandField>() : null;
            if (field == null)
            {
                _message = null;
                EditorGUILayout.HelpBox("Play를 눌러 섬이 열리면 동물을 소환할 수 있습니다.", MessageType.Info);
                return;
            }

            _count = Mathf.Clamp(EditorGUILayout.IntField("마릿수", _count), 1, 10);
            _distance = EditorGUILayout.Slider("앞쪽 거리(m)", _distance, 4f, 40f);
            if (!string.IsNullOrEmpty(_message)) EditorGUILayout.HelpBox(_message, MessageType.None);

            EditorGUILayout.Space();
            foreach (var (kind, name, group) in Animals)
            {
                string label = group ? $"{name} ({_count}마리 한 무리)" : _count > 1 ? $"{name} ×{_count}" : name;
                if (GUILayout.Button(label)) field.DebugSpawn(kind, _count, _distance, out _message);
            }
            EditorGUILayout.HelpBox("바라보는 쪽 앞 땅에 둡니다. 물·바위·나무 쪽이면 자리를 못 찾을 수 있어요.\n친구 방에 들어간 참가자 PC에서는 소환되지 않습니다(방장 PC에서 하세요).", MessageType.None);
        }
    }
}

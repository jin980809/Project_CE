using ProjectCE.Core;
using ProjectCE.Features.Hunting;
using UnityEditor;
using UnityEngine;

namespace ProjectCE.Editor.Survival
{
    /// <summary>
    /// Play 중에 내 생존자에게 상태 이상을 걸고 풀거나 포만감·수분을 바꾸는 테스트 창(12-23).
    /// 참가자 PC에서도 된다: 수치는 내 PC에 있고, 바꾼 것을 방장에게 알려 방장 기록도 따라오게 한다.
    /// </summary>
    public sealed class SurvivalConditionWindow : EditorWindow
    {
        private static readonly (SurvivalCondition Condition, string Name)[] Conditions =
        {
            (SurvivalCondition.Bleed, "출혈"),
            (SurvivalCondition.Poison, "중독"),
            (SurvivalCondition.Fracture, "골절"),
            (SurvivalCondition.Cold, "저체온"),
            (SurvivalCondition.Heat, "고체온"),
            (SurvivalCondition.Fatigue, "피로"),
        };

        // 허기·탈수 단계 경계(100·50·20) 바로 아래, 화면 효과가 시작되는 60 아래, 양 끝.
        private static readonly float[] Marks = { 0, 19, 49, 59, 80, 99, NeedMax };

        private const float NeedMax = 120f;

        private Vector2 _scroll;

        [MenuItem("ProjectCE/Test/상태 이상·허기·수분")]
        private static void Open() => GetWindow<SurvivalConditionWindow>("상태 이상·허기·수분");

        private void OnInspectorUpdate() => Repaint();

        private void OnGUI()
        {
            var field = Application.isPlaying ? FindFirstObjectByType<IslandField>() : null;
            if (field == null)
            {
                EditorGUILayout.HelpBox("Play를 눌러 섬이 열리면 쓸 수 있습니다.", MessageType.Info);
                return;
            }
            bool ready = field.DebugVitalsReady;
            if (!ready) EditorGUILayout.HelpBox("기절한 동안에는 바꿀 수 없습니다. 깨어난 뒤 하세요.", MessageType.Warning);

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            using (new EditorGUI.DisabledScope(!ready))
            {
                DrawNeeds(field);
                EditorGUILayout.Space();
                DrawConditions(field);
                EditorGUILayout.Space();
                if (GUILayout.Button("모두 낫고 포만감·수분 가득")) HealAll(field);
            }
            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(field.DebugCarcasses == 0))
                if (GUILayout.Button($"사체 {field.DebugCarcasses}마리 5분 더 썩히기 (이 PC에서만)")) field.DebugRot(300);
            EditorGUILayout.HelpBox("허기는 포만감, 탈수는 수분이 100 아래면 걸리고, 둘 다 100 이상이면 회복이 2배입니다. 화면 효과는 60 아래부터 서서히 나타나 0으로 내리면 12초쯤 뒤에 가장 심합니다.\n"
                + "저체온·고체온은 체온을 바꾸는 것이라 날씨·불에 따라 저절로 풀립니다.", MessageType.None);
            EditorGUILayout.EndScrollView();
        }

        private static void DrawNeeds(IslandField field)
        {
            EditorGUILayout.LabelField("포만감·수분", EditorStyles.boldLabel);
            if (DrawNeed("포만감 (허기)", field.DebugHunger, out float hunger)) field.DebugSetNeeds(hunger, field.DebugThirst);
            if (DrawNeed("수분 (탈수)", field.DebugThirst, out float thirst)) field.DebugSetNeeds(field.DebugHunger, thirst);
            if (GUILayout.Button("둘 다 가득 채우기")) field.DebugSetNeeds(NeedMax, NeedMax);
            EditorGUI.BeginChangeCheck();
            float fatigue = EditorGUILayout.Slider("피로 (100이면 잠듦)", field.DebugFatigue, 0, 100);
            if (EditorGUI.EndChangeCheck()) field.DebugSetFatigue(fatigue);
        }

        // 막대를 움직이거나 단추를 눌렀을 때만 true. 저절로 줄어드는 값은 건드리지 않는다.
        private static bool DrawNeed(string label, float now, out float want)
        {
            EditorGUI.BeginChangeCheck();
            want = EditorGUILayout.Slider(label, now, 0, NeedMax);
            bool changed = EditorGUI.EndChangeCheck();
            using (new EditorGUILayout.HorizontalScope())
                foreach (float mark in Marks)
                    if (GUILayout.Button(mark >= NeedMax ? "가득" : mark.ToString("0")))
                    {
                        want = mark;
                        changed = true;
                    }
            return changed;
        }

        private static void DrawConditions(IslandField field)
        {
            EditorGUILayout.LabelField($"상태 이상 (체온 {field.DebugTemperature:0.0}°C)", EditorStyles.boldLabel);
            var now = field.DebugConditions;
            foreach (var (condition, name) in Conditions)
            {
                bool on = (now & condition) != 0;
                float left = field.DebugSecondsLeft(condition);
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(name, GUILayout.Width(60));
                    EditorGUILayout.LabelField(!on ? "-" : left > 0 ? $"걸림 · {left:0}초 남음" : "걸림", GUILayout.MinWidth(90));
                    if (GUILayout.Button("걸기", GUILayout.Width(56))) field.DebugCondition(condition, true);
                    using (new EditorGUI.DisabledScope(!on))
                        if (GUILayout.Button("낫기", GUILayout.Width(56))) field.DebugCondition(condition, false);
                }
            }
        }

        private static void HealAll(IslandField field)
        {
            foreach (var (condition, _) in Conditions) field.DebugCondition(condition, false);
            field.DebugSetNeeds(NeedMax, NeedMax);
        }
    }
}

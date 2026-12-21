using System.Collections.Generic;
using ProjectCE.Features.WorldGen;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectCE.Editor.Performance
{
    /// <summary>
    /// 풀을 가볍게 하고 그림자 선명도가 바뀌는 경계를 멀리 보내는 메뉴(12-21 렌더링 비용 측정).
    /// 숲 중턱에서 풀 거리 50m·밀도 0.6으로 전체 프레임이 약 8.7ms 줄었다. 풀 배치 데이터는 건드리지 않아 시드·저장본은 그대로다.
    /// </summary>
    public static class GrassShadowSetting
    {
        private const string ProfilePath = "Assets/_Project/Data/WorldGen/IslandBiomeProfile_PureNature.asset";
        private const string PipelinePath = "Assets/_Project/Settings/URP/PC_RPAsset.asset";

        private const float OriginalDistance = 80f, LightDistance = 50f;
        private const float OriginalDensity = 1f, LightDensity = .6f;
        // 그림자 거리(35m) 중 가까운 구역의 비율. 0.25 = 8.75m, 0.5 = 17.5m.
        private const float OriginalSplit = .25f, FarSplit = .5f;

        // 한 포기의 삼각형이 많은데 넓게 깔리는 것. 전체 밀도에 더해 한 번 더 솎는다. (이름, 원래 밀도, 줄인 밀도)
        private static readonly (string Name, float Original, float Light)[] HeavyDetails =
        {
            ("Blindweed", 2f, 1.4f), // 보라색 꽃, 428개
            ("Algae2", 1.5f, .8f),   // 수중 해초, 315개
            ("BigKelp2", 2f, 1.2f),  // 다시마, 1,050~2,554개
            ("BigKelp3", 2f, 1.2f),
            ("BigKelp4", 2f, 1.2f),
        };

        [MenuItem("ProjectCE/Rendering/풀 가볍게·그림자 경계 멀리 적용")]
        private static void ApplyLight() => Apply(true);

        [MenuItem("ProjectCE/Rendering/풀·그림자 경계 원래대로")]
        private static void ApplyOriginal() => Apply(false);

        // Play 중에는 이미 만든 섬에 반영되지 않고 측정 창도 값을 바꾸므로 막는다.
        [MenuItem("ProjectCE/Rendering/풀 가볍게·그림자 경계 멀리 적용", true)]
        [MenuItem("ProjectCE/Rendering/풀·그림자 경계 원래대로", true)]
        private static bool CanApply() => !EditorApplication.isPlayingOrWillChangePlaymode;

        private static void Apply(bool light)
        {
            var profile = AssetDatabase.LoadAssetAtPath<IslandBiomeProfile>(ProfilePath);
            var pipeline = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(PipelinePath);
            var serialized = pipeline != null ? new SerializedObject(pipeline) : null;
            var split = serialized?.FindProperty("m_Cascade2Split");
            if (profile == null || split == null)
            {
                Debug.LogError($"[GrassShadowSetting] 에셋을 찾지 못해 아무것도 바꾸지 않았습니다: {ProfilePath}, {PipelinePath}");
                return;
            }
            split.floatValue = light ? FarSplit : OriginalSplit;
            serialized.ApplyModifiedProperties();

            Undo.RecordObject(profile, "풀 설정");
            profile.DetailDistance = light ? LightDistance : OriginalDistance;
            profile.DetailDensity = light ? LightDensity : OriginalDensity;
            var missing = new List<string>();
            foreach (var heavy in HeavyDetails)
            {
                var entry = System.Array.Find(profile.Details, d => d != null && d.Name == heavy.Name);
                if (entry == null) missing.Add(heavy.Name);
                else entry.Density = light ? heavy.Light : heavy.Original;
            }
            if (missing.Count > 0) Debug.LogWarning("[GrassShadowSetting] 프로필에 없는 풀은 건너뛰었습니다: " + string.Join(", ", missing));

            EditorUtility.SetDirty(profile);
            EditorUtility.SetDirty(pipeline);
            // 다른 에셋의 저장하지 않은 변경까지 함께 저장하지 않게 이 둘만 저장한다.
            AssetDatabase.SaveAssetIfDirty(profile);
            AssetDatabase.SaveAssetIfDirty(pipeline);
            Debug.Log(light
                ? $"[GrassShadowSetting] 풀 거리 {LightDistance}m·밀도 {LightDensity}, 그림자 경계 {FarSplit:P0}로 바꿨습니다."
                : "[GrassShadowSetting] 풀과 그림자 경계를 원래대로 되돌렸습니다.", profile);
        }
    }
}

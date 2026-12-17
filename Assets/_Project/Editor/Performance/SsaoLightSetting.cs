using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ProjectCE.Editor.Performance
{
    /// <summary>
    /// PC 렌더러의 SSAO를 가볍게 바꾸는 메뉴. 지금 방식(Depth Normals, 전체 해상도)은 불투명 물체를 한 번 더 그린다.
    /// 강가에서 잰 값으로 GPU 약 1.9ms가 줄었다(12-17 렌더링 비용 측정).
    /// </summary>
    public static class SsaoLightSetting
    {
        private const string RendererPath = "Assets/_Project/Settings/URP/PC_Renderer.asset";

        [MenuItem("ProjectCE/Rendering/SSAO 가볍게 적용")]
        private static void ApplyLight() => Apply(true);

        [MenuItem("ProjectCE/Rendering/SSAO 원래대로")]
        private static void ApplyOriginal() => Apply(false);

        // Play 중에는 측정 창이 같은 값을 잠깐씩 바꾸므로 막는다.
        [MenuItem("ProjectCE/Rendering/SSAO 가볍게 적용", true)]
        [MenuItem("ProjectCE/Rendering/SSAO 원래대로", true)]
        private static bool CanApply() => !EditorApplication.isPlayingOrWillChangePlaymode;

        private static void Apply(bool light)
        {
            var data = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(RendererPath);
            ScreenSpaceAmbientOcclusion ssao = null;
            if (data != null)
                foreach (var feature in data.rendererFeatures)
                    if (feature is ScreenSpaceAmbientOcclusion found) ssao = found;
            if (ssao == null)
            {
                Debug.LogError("[SsaoLightSetting] SSAO를 찾지 못했습니다: " + RendererPath);
                return;
            }
            var serialized = new SerializedObject(ssao);
            var source = serialized.FindProperty("m_Settings.Source");
            var afterOpaque = serialized.FindProperty("m_Settings.AfterOpaque");
            var downsample = serialized.FindProperty("m_Settings.Downsample");
            if (source == null || afterOpaque == null || downsample == null)
            {
                Debug.LogError("[SsaoLightSetting] URP 버전이 달라 SSAO 설정 이름을 찾지 못했습니다.");
                return;
            }
            // DepthSource: 0 = Depth, 1 = Depth Normals
            source.intValue = light ? 0 : 1;
            afterOpaque.boolValue = light;
            downsample.boolValue = light;
            serialized.ApplyModifiedProperties();
            EditorUtility.SetDirty(data);
            // 다른 에셋의 저장하지 않은 변경까지 함께 저장하지 않게 이 에셋만 저장한다.
            AssetDatabase.SaveAssetIfDirty(data);
            Debug.Log(light ? "[SsaoLightSetting] SSAO를 가볍게 바꿨습니다." : "[SsaoLightSetting] SSAO를 원래대로 되돌렸습니다.", data);
        }
    }
}

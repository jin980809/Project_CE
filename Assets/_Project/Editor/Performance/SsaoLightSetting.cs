using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ProjectCE.Editor.Performance
{
    /// <summary>
    /// PC 렌더러의 SSAO를 가볍게 바꾸는 메뉴. 지금 방식(Depth Normals, 전체 해상도)은 불투명 물체를 한 번 더 그린다.
    /// 강가에서 잰 값으로 GPU 약 1.9ms가 줄었다(12-17 렌더링 비용 측정).
    /// 처음에는 절반 해상도로도 낮췄는데 풀·덤불이 우글거려(12-21 사용자) 전체 해상도로 두고, 노이즈도 프레임마다 바뀌지 않는 방식으로 쓴다.
    /// </summary>
    public static class SsaoLightSetting
    {
        private const string RendererPath = "Assets/_Project/Settings/URP/PC_Renderer.asset";
        // Blue Noise는 URP가 반지름에 1.5를 곱해 쓴다. 방식을 바꿔도 음영 크기가 같게 맞춘다.
        private const float OriginalRadius = .3f, LightRadius = OriginalRadius * 1.5f;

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
            var method = serialized.FindProperty("m_Settings.AOMethod");
            var radius = serialized.FindProperty("m_Settings.Radius");
            if (source == null || afterOpaque == null || downsample == null || method == null || radius == null)
            {
                Debug.LogError("[SsaoLightSetting] URP 버전이 달라 SSAO 설정 이름을 찾지 못했습니다.");
                return;
            }
            // DepthSource: 0 = Depth, 1 = Depth Normals
            source.intValue = light ? 0 : 1;
            afterOpaque.boolValue = light;
            downsample.boolValue = false;
            // AOMethod: 0 = Blue Noise(프레임마다 무작위로 움직임), 1 = Interleaved Gradient(고정)
            method.intValue = light ? 1 : 0;
            radius.floatValue = light ? LightRadius : OriginalRadius;
            serialized.ApplyModifiedProperties();
            EditorUtility.SetDirty(data);
            // 다른 에셋의 저장하지 않은 변경까지 함께 저장하지 않게 이 에셋만 저장한다.
            AssetDatabase.SaveAssetIfDirty(data);
            Debug.Log(light ? "[SsaoLightSetting] SSAO를 가볍게 바꿨습니다." : "[SsaoLightSetting] SSAO를 원래대로 되돌렸습니다.", data);
        }
    }
}

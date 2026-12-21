using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectCE.Editor.Performance
{
    /// <summary>
    /// 그림자 가장자리를 부드럽게 하는 계산을 줄이는 메뉴. 픽셀마다 하는 7x7 필터(높음)를 5x5(중간, URP 기본값)로 바꾼다.
    /// 그림자 거리와 경계는 건드리지 않는다.
    /// </summary>
    public static class ShadowLightSetting
    {
        private const string PipelinePath = "Assets/_Project/Settings/URP/PC_RPAsset.asset";
        // URP SoftShadowQuality 값: 1 = 낮음, 2 = 중간, 3 = 높음
        private const int OriginalQuality = 3, LightQuality = 2;

        [MenuItem("ProjectCE/Rendering/그림자 가볍게 적용")]
        private static void ApplyLight() => Apply(LightQuality);

        [MenuItem("ProjectCE/Rendering/그림자 원래대로")]
        private static void ApplyOriginal() => Apply(OriginalQuality);

        // Play 중에는 측정 창이 같은 값을 바꾸므로 막는다.
        [MenuItem("ProjectCE/Rendering/그림자 가볍게 적용", true)]
        [MenuItem("ProjectCE/Rendering/그림자 원래대로", true)]
        private static bool CanApply() => !EditorApplication.isPlayingOrWillChangePlaymode;

        private static void Apply(int quality)
        {
            var pipeline = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(PipelinePath);
            var serialized = pipeline != null ? new SerializedObject(pipeline) : null;
            var property = serialized?.FindProperty("m_SoftShadowQuality");
            if (property == null)
            {
                Debug.LogError($"[ShadowLightSetting] {PipelinePath}에서 그림자 부드러움 설정을 찾지 못했습니다.");
                return;
            }
            property.intValue = quality;
            serialized.ApplyModifiedProperties();
            EditorUtility.SetDirty(pipeline);
            // 다른 에셋의 저장하지 않은 변경까지 함께 저장하지 않게 이 에셋만 저장한다.
            AssetDatabase.SaveAssetIfDirty(pipeline);
            Debug.Log($"[ShadowLightSetting] 그림자 부드러움을 {(quality == LightQuality ? "중간" : "높음")}으로 바꿨습니다.", pipeline);
        }
    }
}

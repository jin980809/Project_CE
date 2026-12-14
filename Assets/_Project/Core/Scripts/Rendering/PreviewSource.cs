using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectCE.Core
{
    /// <summary>
    /// 놓기 미리보기(가이드) 재질로 바꾸기 전의 원래 재질을 기억한다.
    /// 설치하는 동안 가이드 안이 진짜 모델 색으로 차오르게 할 때 쓴다(FacilityInstallView).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PreviewSource : MonoBehaviour
    {
        private Material[] _materials;

        /// <summary>미리보기 재질을 입히기 전에 부른다. 이미 기억했거나 반투명(미리보기) 재질이면 그대로 둔다.</summary>
        public static void Keep(Renderer renderer)
        {
            if (renderer.TryGetComponent<PreviewSource>(out _)) return;
            var materials = renderer.sharedMaterials;
            if (!Solid(materials)) return;
            renderer.gameObject.AddComponent<PreviewSource>()._materials = materials;
        }

        /// <summary>원래 재질. 코드로만 만든 미리보기라 원래 재질이 없으면 null.</summary>
        public static Material[] Of(Renderer renderer)
        {
            if (renderer.TryGetComponent<PreviewSource>(out var source) && source._materials != null) return source._materials;
            var materials = renderer.sharedMaterials;
            return Solid(materials) ? materials : null;
        }

        private static bool Solid(Material[] materials)
        {
            foreach (var material in materials)
                if (material == null || material.renderQueue >= (int)RenderQueue.Transparent) return false;
            return materials.Length > 0;
        }
    }
}

using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 코드로 만드는 기본 도형(큐브·원기둥 등)에 붙일 URP 재질.
    ///
    /// 왜 필요한가: GameObject.CreatePrimitive는 에디터에서는 URP 기본 재질(Lit)을 붙이지만,
    /// 그 기본 재질 설정(UniversalRenderPipelineEditorMaterials)은 에디터 전용이라 빌드에는 들어가지 않는다.
    /// 그래서 빌드에서는 내장 Standard 재질이 붙고 URP에서 분홍으로 보인다(12-11 빌드 플레이).
    /// 도형은 반드시 <see cref="CreatePrimitive"/>로 만들어 이 재질을 쓰게 한다.
    ///
    /// URP Lit 셰이더는 Resources 재질(사냥·플레이어)이 쓰고 있어 빌드에 들어간다.
    /// </summary>
    public static class RuntimeMaterials
    {
        private const string LitShader = "Universal Render Pipeline/Lit";
        private const string SimpleLitShader = "Universal Render Pipeline/Simple Lit";

        private static Material _lit;
        private static bool _warned;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _lit = null;
            _warned = false;
        }

        /// <summary>흰색 불투명 URP Lit 공용 재질. 직접 바꾸지 말고 복사(new Material)하거나 .material로 고친다.</summary>
        public static Material Lit
        {
            get
            {
                if (_lit != null) return _lit;
                var shader = Shader.Find(LitShader);
                if (shader == null) shader = Shader.Find(SimpleLitShader);
                if (shader == null)
                {
                    if (!_warned) Debug.LogWarning("[RuntimeMaterials] URP Lit 셰이더를 찾지 못해 도형이 분홍으로 보일 수 있습니다.");
                    _warned = true;
                    return null;
                }
                _lit = new Material(shader) { name = "Runtime Lit", hideFlags = HideFlags.DontSave };
                return _lit;
            }
        }

        /// <summary>GameObject.CreatePrimitive와 같지만 빌드에서도 URP 재질이 붙는다.</summary>
        public static GameObject CreatePrimitive(PrimitiveType type)
        {
            var go = GameObject.CreatePrimitive(type);
            var material = Lit;
            if (material != null && go.TryGetComponent<Renderer>(out var renderer)) renderer.sharedMaterial = material;
            return go;
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace ProjectCE.Core
{
    /// <summary>
    /// 흰 아웃라인 재질(12-10). ProjectCE/Outline 셰이더(Shared/Resources/Shared/Shaders)로 가림막·윤곽 재질을 만들어 둔다.
    /// 잎처럼 텍스처 알파로 잘라 그리는 재질은 그 텍스처를 그대로 써서 잎 모양대로 테두리를 그린다(원래 재질마다 한 벌).
    /// 붙이는 일은 <see cref="OutlineMarker"/>가 한다.
    /// </summary>
    public static class OutlineMaterials
    {
        /// <summary>윤곽 두께(1080p 기준 픽셀, 12-11 3 → 5)와 색.</summary>
        public const float Width = 5f;
        public static readonly Color Color = new Color(1, 1, 1, .95f);
        /// <summary>윤곽을 부풀리는 기준점(월드). 렌더러마다 MaterialPropertyBlock으로 준다.</summary>
        public static readonly int CenterId = Shader.PropertyToID("_Center");

        static readonly int SwayId = Shader.PropertyToID("_PlantSway");

        const string ShaderPath = "Shared/Shaders/Outline";
        // 셰이더 상태 값(UnityEngine.Rendering.CompareFunction·StencilOp).
        const int CompareAlways = 8, CompareNotEqual = 6, CompareLessEqual = 4, StencilReplace = 2, StencilKeep = 0;
        // 모든 가림막이 다 그려진 뒤에 윤곽을 그리도록 큐를 나눈다.
        const int MaskQueue = 3049, LineQueue = 3050;
        // 잎 모양(알파)이 든 텍스처 칸 이름(앞쪽이 먼저). PureNature 잎은 _MainTex·_Albedo가 없는 텍스처를 가리키고 _Diffuse에 잎이 있다.
        static readonly string[] LeafNames = { "_Diffuse", "_BaseMap", "_MainTex", "_Albedo", "_BaseColorMap", "_AlbedoMap" };
        // 잘라 내는 값 칸 이름. PureNature는 _AlphaCutoff(0.5)를 쓰고 _Cutoff에는 다른 값이 남아 있다.
        static readonly string[] CutoffNames = { "_AlphaCutoff", "_AlphaClippingTreshold", "_Cutoff" };
        static readonly string[] LeafWords = { "leaf", "leaves", "frond", "foliage", "grass" };

        static Shader shader;
        static bool missing;
        static readonly Dictionary<Material, Material[]> cache = new Dictionary<Material, Material[]>();
        static Material[] plain, bright;
        // 밝은 곳용: 검은 테의 두께(흰 선보다 바깥으로 나간 만큼 보임)와 색, 선을 카메라 쪽으로 당기는 거리(m).
        const float EdgeWidth = 9f, BrightLift = .15f;
        static readonly Color EdgeColor = new Color(.05f, .04f, .03f, .9f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            shader = null;
            missing = false;
            cache.Clear();
            plain = null;
            bright = null;
        }

        /// <summary>셰이더를 찾았는지. 못 찾으면 한 번만 경고하고 아웃라인을 그리지 않는다.</summary>
        public static bool Ready
        {
            get
            {
                if (shader) return true;
                if (missing) return false;
                shader = Resources.Load<Shader>(ShaderPath);
                if (shader) return true;
                missing = true;
                Debug.LogWarning("[Outline] " + ShaderPath + " 셰이더를 찾지 못해 아웃라인을 그리지 않습니다.");
                return false;
            }
        }

        /// <summary>원래 재질 자리에 그릴 가림막(mask) 또는 윤곽 재질. 원래 재질이 잎이면 잎 모양으로 자른다.</summary>
        public static Material For(Material original, bool mask)
        {
            if (!Ready) return null;
            Material[] pair;
            if (original == null || !IsCutout(original))
                pair = plain ??= new[] { New(true, null, 0), New(false, null, 0) };
            else if (!cache.TryGetValue(original, out pair))
            {
                var leaves = LeafTexture(original);
                float cutoff = .5f;
                foreach (var name in CutoffNames)
                    if (original.HasProperty(name)) { cutoff = original.GetFloat(name); break; }
                // 덤불은 사람이 지나가면 셰이더가 옆으로 민다. 테두리도 같은 값으로 밀어야 어긋나지 않는다.
                float sway = original.HasProperty(SwayId) ? original.GetFloat(SwayId) : 0;
                pair = leaves != null ? new[] { New(true, leaves, cutoff), New(false, leaves, cutoff) }
                    : plain ??= new[] { New(true, null, 0), New(false, null, 0) };
                if (leaves != null) foreach (var m in pair) m.SetFloat(SwayId, sway);
                cache[original] = pair;
            }
            return pair[mask ? 0 : 1];
        }

        /// <summary>둘레가 하얗게 밝은 대상에 쓰는 윤곽 재질: 바깥 검은 테(edge) 또는 그 안쪽 흰 선. 잎 모양으로 자르지 않는다.</summary>
        public static Material OnBright(bool edge)
        {
            if (!Ready) return null;
            if (bright == null)
            {
                bright = new[] { New(false, null, 0), New(false, null, 0) };
                bright[0].name = "Outline edge";
                bright[0].SetColor("_Color", EdgeColor);
                bright[0].SetFloat("_Width", EdgeWidth);
                // 검은 테를 먼저 그리고 흰 선을 그 위에 덮는다.
                bright[1].renderQueue = LineQueue + 1;
                foreach (var m in bright) m.SetFloat("_Lift", BrightLift);
            }
            return bright[edge ? 0 : 1];
        }

        static Material New(bool mask, Texture leaves, float cutoff)
        {
            var m = new Material(shader) { name = mask ? "Outline mask" : "Outline line", hideFlags = HideFlags.DontSave };
            m.SetColor("_Color", Color);
            m.SetFloat("_Width", mask ? 0 : Width);
            if (leaves != null) m.SetTexture("_BaseMap", leaves);
            m.SetFloat("_Cutoff", leaves != null ? cutoff : 0);
            m.SetFloat("_StencilComp", mask ? CompareAlways : CompareNotEqual);
            m.SetFloat("_StencilPass", mask ? StencilReplace : StencilKeep);
            m.SetFloat("_ColorMask", mask ? 0 : 15);
            m.SetFloat("_ZTest", mask ? CompareAlways : CompareLessEqual);
            m.renderQueue = mask ? MaskQueue : LineQueue;
            return m;
        }

        // 알파로 잘라 그리는 재질인지(잎). 나무껍질 같은 재질은 텍스처 알파가 다른 뜻(매끈함 등)이라 자르면 안 된다.
        static bool IsCutout(Material m)
        {
            if (m.renderQueue >= 2450 && m.renderQueue < 3000) return true;
            if (m.IsKeywordEnabled("_ALPHATEST_ON") || m.GetTag("RenderType", false) == "TransparentCutout") return true;
            var name = m.name.ToLowerInvariant();
            foreach (var w in LeafWords)
                if (name.Contains(w)) return true;
            return false;
        }

        // 재질에 실제로 붙어 있는 잎 텍스처. 이름으로 못 찾으면 알파가 있는 첫 텍스처(잡음·노멀 같은 것은 뺌).
        static Texture LeafTexture(Material material)
        {
            foreach (var name in LeafNames)
                if (material.HasProperty(name) && material.GetTexture(name) is Texture found && found != null) return found;
            foreach (var name in material.GetTexturePropertyNames())
            {
                var lower = name.ToLowerInvariant();
                if (lower.Contains("noise") || lower.Contains("normal") || lower.Contains("bump") || lower.Contains("mask") || lower.Contains("occlusion")) continue;
                if (material.GetTexture(name) is Texture2D t && t != null && GraphicsFormatUtility.HasAlphaChannel(t.graphicsFormat)) return t;
            }
            return null;
        }
    }
}

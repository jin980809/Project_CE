// 가리킨 덤불·열매의 흰 아웃라인(12-10, BerryBushes.Highlight). 같은 모양을 두 번 그린다.
// 1) 가림막(큐 3049): 화면에 색은 쓰지 않고 그 모양 자리 스텐실에 표시만 한다(잎 텍스처 알파로 잎 모양을 잘라 냄).
// 2) 윤곽(큐 3050): 모양을 화면에서 가운데(_Center)로부터 바깥쪽으로 _Width 픽셀만큼 부풀려 흰색으로 그리되, 가림막 자리는 건너뛴다.
// 그래서 바깥 테두리만 남는다. 두 가지는 같은 셰이더에 재질 값(_StencilComp 등)만 다르게 준다.
// 덤불은 지형 나무라 잎이 바람에 조금 흔들려도 윤곽은 가만히 있는다(사본은 흔들리지 않음).
Shader "Hunting/Outline"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
        _Width ("Width (1080p 기준 픽셀)", Float) = 3
        _BaseMap ("Leaf mask (alpha)", 2D) = "white" {}
        _Cutoff ("Alpha cutoff", Range(0, 1)) = 0.5
        _Center ("Center (world)", Vector) = (0, 0, 0, 0)
        [Enum(UnityEngine.Rendering.CompareFunction)] _StencilComp ("Stencil compare", Float) = 8
        [Enum(UnityEngine.Rendering.StencilOp)] _StencilPass ("Stencil pass", Float) = 2
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("Z test", Float) = 4
        _ColorMask ("Color mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        ZTest [_ZTest]
        Cull Off
        ColorMask [_ColorMask]
        Stencil
        {
            Ref 77
            Comp [_StencilComp]
            Pass [_StencilPass]
        }

        Pass
        {
            Name "Outline"
            Tags { "LightMode"="SRPDefaultUnlit" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _Color;
                float _Width;
                float _Cutoff;
                float4 _Center;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float4 cs = TransformWorldToHClip(TransformObjectToWorld(v.positionOS.xyz));
                float4 center = TransformWorldToHClip(_Center.xyz);
                if (_Width > 0 && center.w > 1e-4 && cs.w > 1e-4)
                {
                    // 화면(픽셀)에서 가운데 → 이 점 방향으로 민다. 해상도가 달라도 1080p에서와 같은 굵기로 보이게.
                    float2 px = (cs.xy / cs.w - center.xy / center.w) * _ScreenParams.xy * 0.5;
                    float len = length(px);
                    float2 dir = len > 1e-4 ? px / len : float2(0, 0);
                    float width = _Width * _ScreenParams.y / 1080.0;
                    cs.xy += dir * width * 2.0 / _ScreenParams.xy * cs.w;
                }
                o.positionCS = cs;
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a;
                clip(alpha - _Cutoff);
                return _Color;
            }
            ENDHLSL
        }
    }
}

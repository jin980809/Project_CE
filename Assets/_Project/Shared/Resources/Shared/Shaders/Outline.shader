// 가리킨 상호작용 대상(덤불·열매·나무·바위 등)의 흰 아웃라인(12-10, Core OutlineMarker). 같은 모양을 두 번 그린다.
// 1) 가림막(큐 3049): 화면에 색은 쓰지 않고 그 모양 자리 스텐실에 표시만 한다(잎 텍스처 알파로 잎 모양을 잘라 냄).
// 2) 윤곽(큐 3050): 모양을 화면에서 표면 방향(노멀, 모자라면 가운데 _Center에서 바깥쪽)으로 _Width 픽셀만큼 부풀려 흰색으로 그리되, 가림막 자리는 건너뛴다.
// 둘레가 하얗게 밝은 대상(모닥불)은 2)를 검은 테(큐 3050)·흰 선(큐 3051) 두 번으로 나눠 그린다.
// 그래서 바깥 테두리만 남는다. 두 가지는 같은 셰이더에 재질 값(_StencilComp 등)만 다르게 준다.
// 사본은 바람에 흔들리지 않아, 잎이 흔들리는 나무·덤불은 윤곽이 조금 어긋나 보일 수 있다.
Shader "ProjectCE/Outline"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
        _Width ("Width (1080p 기준 픽셀)", Float) = 5
        _BaseMap ("Leaf mask (alpha)", 2D) = "white" {}
        _Cutoff ("Alpha cutoff", Range(0, 1)) = 0.5
        _Center ("Center (world)", Vector) = (0, 0, 0, 0)
        _Lift ("카메라 쪽으로 당기는 깊이 (m)", Float) = 0
        _PlantSway ("덤불처럼 지나갈 때 밀리는 정도", Float) = 0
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
                float _Lift;
                float _PlantSway;
            CBUFFER_END
            #include "Assets/_Project/Shared/Resources/Shared/Shaders/PlantSway.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                if (_PlantSway > 0) ws += CE_PlantSway(ws, GetObjectToWorldMatrix()._m13) * _PlantSway;
                float4 cs = TransformWorldToHClip(ws);
                float4 center = TransformWorldToHClip(_Center.xyz);
                if (_Width > 0 && center.w > 1e-4 && cs.w > 1e-4)
                {
                    // 화면(픽셀)에서 이 점의 표면 방향(노멀)으로 민다. 가운데에서 바깥 방향만 쓰면 키 큰 나무 줄기는 위아래로만 밀려
                    // 옆 테두리가 거의 안 보였다(12-11). 화면을 향한 잎 판처럼 노멀이 화면에서 짧으면 가운데 → 바깥 방향을 쓴다.
                    float2 here = cs.xy / cs.w;
                    float4 ns = TransformWorldToHClip(ws + TransformObjectToWorldNormal(v.normalOS) * 0.05);
                    float2 normalPx = (ns.w > 1e-4 ? ns.xy / ns.w - here : float2(0, 0)) * _ScreenParams.xy * 0.5;
                    float2 outPx = (here - center.xy / center.w) * _ScreenParams.xy * 0.5;
                    float outLen = length(outPx), normalLen = length(normalPx);
                    float2 outward = outLen > 1e-4 ? outPx / outLen : float2(0, 0);
                    float2 dir = normalLen > 0.05 ? normalPx / normalLen : outward;
                    // 바깥 방향을 조금 섞어 오목한 곳에서 테두리가 안쪽으로 접히지 않게 한다.
                    dir = dir + outward * 0.35;
                    float dirLen = length(dir);
                    dir = dirLen > 1e-4 ? dir / dirLen : float2(0, 0);
                    float width = _Width * _ScreenParams.y / 1080.0;
                    cs.xy += dir * width * 2.0 / _ScreenParams.xy * cs.w;
                }
                if (_Lift > 0)
                {
                    // 바닥에 붙은 물체의 아래쪽 선은 화면에서 밀린 만큼 앞쪽 땅보다 뒤에 있는 셈이라 땅에 가려진다. 깊이만 카메라 쪽으로 당긴다.
                    float4 lifted = TransformWorldToHClip(ws + normalize(_WorldSpaceCameraPos - ws) * _Lift);
                    if (lifted.w > 1e-4) cs.z = lifted.z / lifted.w * cs.w;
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

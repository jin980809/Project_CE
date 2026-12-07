// 출혈 핏자국: 바닥에 붙는 반투명 핏방울. 조명 없이 버텍스 컬러(알파 = 남은 진하기)로 그리고,
// UV 중심에서 멀어질수록 흐려져서 사각 판이 아니라 동그란 얼룩으로 보인다. 팀 프로젝트가 URP라서 HLSL로 썼다.
Shader "Hunting/BloodDrop"
{
    SubShader
    {
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" "IgnoreProjector"="True" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        // 바닥과 같은 깊이에서 깜빡이지 않게 조금 앞으로 당긴다.
        Offset -1, -1

        Pass
        {
            Name "BloodDrop"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv * 2 - 1;
                o.color = v.color;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                // 가장자리를 살짝 일그러뜨려 핏방울마다 모양이 조금씩 다르게 한다(color.b에 방울마다 다른 씨앗).
                float angle = atan2(i.uv.y, i.uv.x);
                float wobble = 1 + .12 * sin(angle * 5 + i.color.b * 40) + .06 * sin(angle * 9 + i.color.b * 17);
                float r = length(i.uv) * wobble;
                half edge = saturate((1 - r) * 6);
                // 가운데는 진하고 어둡게, 가장자리는 밝은 붉은색.
                half3 rgb = lerp(half3(.22, .01, .01), half3(.42, .03, .02), saturate(r));
                return half4(rgb, edge * i.color.a * .9);
            }
            ENDHLSL
        }
    }
}

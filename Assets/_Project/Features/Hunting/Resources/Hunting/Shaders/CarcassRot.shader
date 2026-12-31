// 썩어 가는 사체 위에 덧그리는 곱하기 색(CarcassRot). HitFlash처럼 같은 메시를 한 번 더 그려 원래 재질과 상관없이 어둡고 푸르죽죽하게 만든다.
Shader "Hunting/CarcassRot"
{
    Properties
    {
        _RotColor ("Color (alpha = 진하기)", Color) = (.36, .36, .24, 0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent-20" "RenderType"="Transparent" "IgnoreProjector"="True" "RenderPipeline"="UniversalPipeline" }
        Blend DstColor Zero
        ZWrite Off
        ZTest LEqual
        Cull Back

        Pass
        {
            Name "CarcassRot"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _RotColor;
            CBUFFER_END

            float4 Vert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }

            half4 Frag() : SV_Target { return half4(lerp(half3(1, 1, 1), _RotColor.rgb, _RotColor.a), 1); }
            ENDHLSL
        }
    }
}

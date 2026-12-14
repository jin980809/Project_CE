// 시설을 설치하는 동안 가이드 모델 안이 차오르는 모습(FacilityInstallView).
// 모델 크기는 그대로 두고, _FillPlane(방향 xyz, 높이 w)보다 위쪽을 잘라 보이지 않게 한다.
Shader "ProjectCE/InstallFill"
{
    Properties
    {
        _BaseColor("Color", Color) = (1,1,1,1)
        _BaseMap("Texture", 2D) = "white" {}
        _FillPlane("Fill plane (direction, height)", Vector) = (0,1,0,0)
        _EdgeColor("Fill edge color", Color) = (1,.82,.45,1)
        _EdgeWidth("Fill edge width (m)", Float) = .03
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            // 잘린 면으로 안쪽이 들여다보이므로 뒷면도 그린다.
            Cull Off
            // 같은 자리에 겹쳐 있는 가이드보다 앞에 그려 깜빡이지 않게 한다.
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor;
            float4 _BaseMap_ST;
            float4 _FillPlane;
            float4 _EdgeColor;
            float _EdgeWidth;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float2 uv : TEXCOORD2; float fog : TEXCOORD3; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 Frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                float below = _FillPlane.w - dot(i.positionWS, _FillPlane.xyz);
                clip(below);
                // 안쪽 면은 차오른 윗면처럼 보이게 채우는 방향의 빛을 받는다.
                half3 normal = front ? normalize(i.normalWS) : half3(_FillPlane.xyz);
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half3 lighting = SampleSH(normal) + light.color * saturate(dot(normal, light.direction)) * light.shadowAttenuation;
                half3 color = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb * max(lighting, .18);
                half edge = 1 - smoothstep(0, _EdgeWidth, below);
                color = lerp(color, _EdgeColor.rgb, edge * _EdgeColor.a);
                return half4(MixFog(color, i.fog), 1);
            }
            ENDHLSL
        }
    }
}

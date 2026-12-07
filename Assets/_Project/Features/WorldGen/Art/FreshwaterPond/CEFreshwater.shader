Shader "ProjectCE/WorldGen/Freshwater Pond"
{
    Properties
    {
        _Shallows ("Silt-tinted shallows", Color) = (0.36, 0.42, 0.26, 1)
        _Deep ("Deep freshwater", Color) = (0.055, 0.235, 0.205, 1)
        _SkyTint ("Sky reflection", Color) = (0.57, 0.69, 0.67, 1)
        _RippleStrength ("Ripple strength", Range(0, 0.12)) = 0.057
        [HideInInspector] _PondRadius ("Pond radius", Float) = 6
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Shallows;
                half4 _Deep;
                half4 _SkyTint;
                half _RippleStrength;
                float _PondRadius;
            CBUFFER_END
            struct A { float4 vertex : POSITION; };
            struct V { float4 clip : SV_POSITION; float3 world : TEXCOORD0; float2 local : TEXCOORD1; half fog : TEXCOORD2; };
            V Vert(A input)
            {
                V o;
                VertexPositionInputs p = GetVertexPositionInputs(input.vertex.xyz);
                o.clip = p.positionCS; o.world = p.positionWS; o.local = input.vertex.xz;
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }
            half4 Frag(V i) : SV_Target
            {
                float2 p = i.world.xz;
                float t = _Time.y;
                float bend = sin(p.x*.63 + p.y*.47) + .51*sin(p.x*1.61 - p.y*.90);
                float a = sin(dot(p, float2(2.0, 7.4)) + .72*t + 1.08*bend);
                float b = sin(dot(p, float2(-1.7, 6.1)) - .53*t + .71*sin(p.x*.63+p.y*.26));
                float c = sin(dot(p, float2(9.1, -3.0)) + .68*t);
                half3 n = normalize(half3(_RippleStrength * (a + .33*c), 1, _RippleStrength * (b - .25*c)));
                half3 view = SafeNormalize(GetWorldSpaceViewDir(i.world));
                float radius = length(i.local) / max(_PondRadius, .1);
                half bank = smoothstep(.43, .97, radius + .025 * sin(p.x * 1.5 + p.y));
                half fresnel = .07 + pow(1-saturate(dot(view,n)), 3) * .49;
                half3 color = lerp(lerp(_Deep.rgb, _Shallows.rgb, bank), _SkyTint.rgb, fresnel);
                half lightStreak = pow(saturate(a*.54+.46), 5.0) *
                    smoothstep(.14,.88,.52+.28*sin(p.x*.81+p.y*.41)+.20*sin(p.x*1.98-p.y*.53));
                Light sun = GetMainLight();
                half3 reflectedSun = reflect(-sun.direction,n);
                half specular = pow(saturate(dot(reflectedSun,view)), 70.0);
                color += (lightStreak*.016 + specular*.15) * sun.color * (.6+.4*bank);
                return half4(MixFog(color,i.fog),lerp(.95,.73,bank));
            }
            ENDHLSL
        }
    }
}

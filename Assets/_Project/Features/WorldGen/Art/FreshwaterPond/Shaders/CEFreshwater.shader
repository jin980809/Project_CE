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
            #pragma target 3.0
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
            struct A { float4 vertex : POSITION; float2 radial : TEXCOORD1; };
            struct V { float4 clip : SV_POSITION; float3 world : TEXCOORD0; float radius : TEXCOORD1; half fog : TEXCOORD2; };
            V Vert(A input)
            {
                V o;
                VertexPositionInputs p = GetVertexPositionInputs(input.vertex.xyz);
                o.clip = p.positionCS; o.world = p.positionWS;
                o.radius = input.radial.x > 0 ? input.radial.x : length(input.vertex.xz) / max(_PondRadius, .1);
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }
            half4 Frag(V i) : SV_Target
            {
                float2 p = i.world.xz;
                float t = _Time.y;
                float lake = smoothstep(20.0, 55.0, _PondRadius);
                float range = distance(_WorldSpaceCameraPos, i.world);
                float bend = sin(dot(p,float2(.12,.08)) + .07*t) + .45*sin(dot(p,float2(.23,-.15)));
                float a = sin(dot(p,float2(.31,.82)) - .68*t + .58*bend);
                float b = sin(dot(p,float2(-.52,1.16)) - .85*t + .42*bend);
                float c = sin(dot(p,float2(1.74,.83)) + .64*t) * (1.0 - smoothstep(7.0,32.0,range));
                float2 slope = float2(.35,.94)*a + float2(-.41,.91)*(.48*b) + float2(.90,.43)*(.13*c);
                float strength = _RippleStrength * lerp(.57,.15,smoothstep(12.0,85.0,range));
                half3 n = normalize(half3(slope.x * strength, 1, slope.y * strength));
                half3 view = SafeNormalize(GetWorldSpaceViewDir(i.world));
                float radius = i.radius;
                half bank = smoothstep(lerp(.43,.68,lake), .96, radius + .012*bend);
                half fresnel = .025 + pow(1-saturate(dot(view,n)), 4) * .78;
                float veil = .5 + .25*sin(dot(p,float2(.13,.21)) + .32*bend + .09*t)
                    + .25*sin(dot(p,float2(-.24,.08)) - .11*t);
                half3 jade = lerp(half3(.008,.55,.62), half3(.022,.83,.78), veil);
                half3 deep = lerp(_Deep.rgb, jade, lake);
                half3 reflectedDir = reflect(-view,n);
                half4 probe = SAMPLE_TEXTURECUBE_LOD(unity_SpecCube0, samplerunity_SpecCube0, reflectedDir, 1.6);
                half3 environment = DecodeHDREnvironment(probe, unity_SpecCube0_HDR);
                half3 reflection = lerp(_SkyTint.rgb, environment * .86 + half3(.008,.04,.055), lake);
                half3 water = lerp(lerp(_Deep.rgb, _Shallows.rgb, bank), jade, lake);
                half3 color = lerp(water, reflection, fresnel);
                half lightStreak = smoothstep(.64,1.0,a) * (.55 + .35*b);
                Light sun = GetMainLight();
                half daylight = saturate(sun.direction.y * 3.0);
                color *= lerp(1.0, .35 + .65*daylight, lake);
                color += lake * daylight * bank * half3(.018,.045,.04) * lightStreak;
                half3 reflectedSun = reflect(-sun.direction,n);
                half specular = pow(saturate(dot(reflectedSun,view)), 70.0);
                color += (lightStreak*.006 + specular*.09) * sun.color * (.6+.4*bank);
                if (view.y < 0)
                {
                    half window = smoothstep(.60, .74, dot(-view,n));
                    half3 underside = lerp(deep * .64, reflection, window * .81);
                    underside += sun.color * (.075 * lightStreak + .026 * (a+b));
                    return half4(MixFog(underside,i.fog), lerp(.97,lerp(.46,.24,lake),window));
                }
                half opacity = lerp(.79,.24,bank) + fresnel*.36;
                half lakeOpacity = lerp(.40,.32,bank) + fresnel*.40 + .025*(veil-.5);
                return half4(MixFog(color,i.fog),saturate(lerp(opacity,lakeOpacity,lake)));
            }
            ENDHLSL
        }
    }
}

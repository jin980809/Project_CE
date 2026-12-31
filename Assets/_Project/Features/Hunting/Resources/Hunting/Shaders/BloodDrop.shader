// 바닥에 튄 피(12-31 새 모양). 방울 하나 = 사각형 하나이고, 일그러진 얼룩과 둘레로 튄 작은 방울을 여기서 그린다.
// 버텍스 컬러: r = 마른 정도(선홍 → 갈색), g = 스며든 정도(1이면 다 사라짐, 가장자리와 작은 방울부터), b = 방울마다 다른 씨앗.
// 예전에는 조명을 받지 않아 밤에 피만 떠 보였다. 땅과 같은 빛(해·달, 모닥불·횃불)을 받게 한다.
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
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _FORWARD_PLUS _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
            CBUFFER_END

            // 사각형 가운데에서 끝까지의 거리. 큰 얼룩은 .6쯤이고 나머지는 튄 방울 자리다(BloodTrail.QuadScale과 짝).
            #define EXTENT 2.0
            #define SPECKS 8

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                half fog : TEXCOORD3;
                float4 color : COLOR;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = (v.uv * 2 - 1) * EXTENT;
                o.fog = ComputeFogFactor(o.positionCS.z);
                o.color = v.color;
                return o;
            }

            float Pick(float seed, float k) { return frac(abs(sin(seed * 91.7 + k * 37.3) * 4375.85)); }

            float Lattice(float2 p, float seed) { return frac(abs(sin(p.x * 127.1 + p.y * 311.7 + seed * 74.7) * 4375.85)); }

            float Noise(float2 p, float seed)
            {
                float2 cell = floor(p), f = p - cell;
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Lattice(cell, seed), Lattice(cell + float2(1, 0), seed), f.x),
                    lerp(Lattice(cell + float2(0, 1), seed), Lattice(cell + 1, seed), f.x), f.y);
            }

            // 두 모양의 거리를 부드럽게 잇는다(튄 방울이 얼룩에서 갈라져 나온 것처럼).
            float Join(float a, float b, float k)
            {
                float t = saturate(.5 + .5 * (b - a) / k);
                return lerp(b, a, t) - k * t * (1 - t);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float dry = saturate(i.color.r), soak = saturate(i.color.g), seed = i.color.b;
                float2 p = i.uv;
                float lumps = Noise(p * 2.3, seed), grain = Noise(p * 9, seed + 3);
                float shape = length(p) - (.62 + .5 * (lumps - .35));
                for (int k = 0; k < SPECKS; k++)
                {
                    float angle = TWO_PI * Pick(seed, k), away = .8 + .85 * Pick(seed, k + 11);
                    float size = Pick(seed, k + 23), stretch = 1 + 1.6 * Pick(seed, k + 31);
                    float2 way = float2(cos(angle), sin(angle));
                    // 튀어 나간 쪽으로 길쭉하다.
                    float2 local = float2(dot(p, way) - away, dot(p, float2(-way.y, way.x)));
                    shape = Join(shape, length(float2(local.x / stretch, local.y)) - (.05 + .13 * size * size), .12);
                }
                float edge = shape + soak * .8 + (grain - .5) * (.05 + .5 * soak);
                half cover = saturate(-edge * 14) * (1 - smoothstep(.85, 1, soak));
                clip(cover - .004);

                half rim = saturate(1 + shape * 4);
                half brown = saturate(dry * 1.3 - .3 * (1 - rim) + .3 * (grain - .5) * dry);
                half3 rgb = lerp(half3(.36, .010, .008), half3(.12, .042, .020), brown);
                rgb *= (1 - .35 * rim * (.4 + .6 * dry)) * (.85 + .3 * lumps);

                float3 normal = normalize(i.normalWS);
                // LIGHT_LOOP_BEGIN이 inputData라는 이름을 쓴다.
                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.normalWS = normal;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half3 sunlight = sun.color * (sun.distanceAttenuation * sun.shadowAttenuation);
                half3 light = SampleSH(normal) + sunlight * saturate(dot(normal, sun.direction));
            #if defined(_ADDITIONAL_LIGHTS)
                uint lightCount = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(lightCount)
                    Light lamp = GetAdditionalLight(lightIndex, i.positionWS, half4(1, 1, 1, 1));
                    light += lamp.color * (saturate(dot(normal, lamp.direction)) * lamp.distanceAttenuation * lamp.shadowAttenuation);
                LIGHT_LOOP_END
            #endif
                // 마르기 전에는 젖은 듯 살짝 번들거린다.
                float3 middle = SafeNormalize(sun.direction + GetWorldSpaceNormalizeViewDir(i.positionWS));
                half3 color = rgb * light + sunlight * (pow(saturate(dot(normal, middle)), 60) * .22 * (1 - brown));
                return half4(MixFog(color, i.fog), cover * (.92 - .35 * soak));
            }
            ENDHLSL
        }
    }
}

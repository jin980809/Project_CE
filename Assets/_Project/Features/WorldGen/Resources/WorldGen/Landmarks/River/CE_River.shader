Shader "ProjectCE/WorldGen/River"
{
    Properties
    {
        _Shallows ("Shallow water", Color) = (0.37, 0.48, 0.46, 1)
        _Deep ("Deep water", Color) = (0.06, 0.27, 0.27, 1)
        _Abyss ("Swimming depth", Color) = (0.05, 0.28, 0.4, 1)
        _Sea ("River mouth", Color) = (0.55, 0.8, 0.76, 1)
        _SkyTint ("Sky reflection", Color) = (0.62, 0.76, 0.78, 1)
        _Foam ("Foam", Color) = (0.93, 0.97, 0.97, 1)
        _Speed ("Flow speed (m/s)", Float) = 1.1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" }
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Shallows;
                half4 _Deep;
                half4 _Abyss;
                half4 _Sea;
                half4 _SkyTint;
                half4 _Foam;
                float _Speed;
            CBUFFER_END
            struct A { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; float4 extra : TEXCOORD1; half4 color : COLOR; };
            struct V { float4 clip : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; float4 flow : TEXCOORD2; half fog : TEXCOORD3; float3 depth : TEXCOORD4; };

            V Vert(A i)
            {
                V o;
                VertexPositionInputs p = GetVertexPositionInputs(i.vertex.xyz);
                o.clip = p.positionCS;
                o.world = p.positionWS;
                o.normal = TransformObjectToWorldNormal(i.normal);
                o.flow = float4(i.uv, i.extra.xy);
                o.depth = float3(i.extra.zw, i.color.r);
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            float Hash(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }

            half4 Frag(V i) : SV_Target
            {
                // flow = (흐른 거리 m, 옆 거리 m, 끝에서 옅어지는 정도, 경사), depth = (수심 m, 물가 안쪽으로 들어온 거리 m, 하류일수록 1).
                half murk = i.depth.z;
                float steep = saturate(i.flow.w * 1.5);
                float run = i.flow.x, side = i.flow.y * .75, depth = i.depth.x;
                // 빠르기를 자리마다 바꾸면 무늬가 시간이 갈수록 찢어지므로, 느린 무늬와 빠른 무늬를 경사로 섞는다.
                float slow = _Time.y * _Speed, fast = slow * 2.6;
                float calm = Noise(float2((run - slow) * .55, side)) * .6 + Noise(float2((run - slow * 1.15) * 1.5, side * 2.3 + 7)) * .4;
                // 물줄기가 옆으로 조금씩 휘어야 칸무늬가 드러나지 않는다.
                float bend = Noise(float2((run - fast) * .35, side)) * 2.4;
                float rush = Noise(float2((run - fast) * .8 + side, side * 2.1 + bend)) * .4
                    + Noise(float2((run - fast * 1.15) * 2.3 - side * .7, side * 4.7 + bend * 1.7 + 3)) * .35
                    + Noise(float2((run - fast * 1.3) * 5.7, side * 10.3 + bend * 2.6 + 11)) * .25;
                float wave = lerp(calm, rush, steep);
                half3 n = normalize(i.normal + half3((wave - .5) * .22, 0, (calm - .5) * .22));
                half3 view = SafeNormalize(GetWorldSpaceViewDir(i.world));
                float deep = smoothstep(.1, lerp(.85, .6, murk), depth + (calm - .5) * .12);
                // 헤엄쳐야 하는 깊은 물은 짙은 파랑이라 얕은 여울과 한눈에 갈린다(GDD 6-4). 헤엄치는 몸과 바닥은 은은하게 비친다.
                float abyss = smoothstep(1.05, 1.75, depth) * (1 - steep);
                // 하류에서는 깊은 물 둘레에 초록 띠가 생기지 않게 중간 깊이도 파랑으로 잇는다.
                half3 body = lerp(_Deep.rgb, lerp(_Abyss.rgb, _Shallows.rgb, .3), murk);
                half3 water = lerp(lerp(_Shallows.rgb, body, deep), _Abyss.rgb, abyss);
                // 바다로 나가면 얕은 바다 색으로 바뀌고, 물안개처럼 울퉁불퉁하게 흩어진다.
                water = lerp(water, _Sea.rgb, smoothstep(0, 1, 1 - i.flow.z) * .8);
                half leave = smoothstep(0, 1, saturate(i.flow.z * 1.3 - calm * .3));
                half fresnel = .03 + pow(1 - saturate(abs(dot(view, n))), 4) * .6;
                half3 color = lerp(water, _SkyTint.rgb, saturate(fresnel * (1 - .45 * abyss) + (wave - .5) * .12));
                Light sun = GetMainLight();
                half specular = pow(saturate(dot(reflect(-sun.direction, n), view)), 60);
                color += specular * .22 * sun.color;
                // 물거품: 급한 곳은 물줄기 전체, 얕은 여울은 잔물결, 물가는 끊어진 가는 선.
                float white = smoothstep(.56 - steep * .26, .86 - steep * .14, rush) * smoothstep(.05, .4, steep);
                float riffle = smoothstep(.6, .82, rush) * smoothstep(.42, .15, depth) * .35;
                float shore = smoothstep(.1, .03, depth) * smoothstep(.45, .7, calm) * .5;
                float foam = saturate(white * .88 + riffle + shore);
                half light = .45 + .55 * saturate(dot(n, sun.direction));
                color = lerp(color, _Foam.rgb * light * (.35 + .65 * sun.color), foam);
                // 얕을수록 바닥 자갈이 비치고(하류는 탁해서 덜 비친다), 물가에서는 턱 없이 사라진다.
                half cover = saturate(lerp(lerp(lerp(.3, .66, murk), lerp(.86, .74, murk), deep), .78, abyss) + fresnel * .3 + foam * .55);
                half alpha = smoothstep(0, .07, depth + steep * .05) * leave;
                // 물 띠는 물가보다 넓다. 폭포 옆처럼 가려 줄 둑이 없는 곳에서 허공에 뜨지 않게 강폭에 맞춰 끊는다.
                float spill = i.depth.y + .3 + (rush - .5) * 1.1 * saturate(steep * 4) - max(0, depth - 1) * .7 * saturate(steep * 4);
                alpha *= smoothstep(-.3, .2, spill);
                // 바다 수면이 하류 강물 밑까지 깔려 있어, 그냥 겹쳐 그리면 해변 물거품이 강 속에 흰 선으로 비친다.
                // 바다를 그리기 전의 화면(강바닥, 물고기, 몸)을 읽어 강물 밑에 직접 깐다.
                float2 screen = GetNormalizedScreenSpaceUV(i.clip) + (float2(wave, calm) - .5) * .012 * saturate(depth);
                // 물은 붉은빛부터 먹는다. 그대로 섞으면 모래 바닥이 보랏빛으로 보인다.
                half3 bottom = SampleSceneColor(screen) * lerp(half3(1, 1, 1), half3(.3, .85, .95), saturate(depth * .7));
                color = lerp(bottom, MixFog(color, i.fog), cover);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}

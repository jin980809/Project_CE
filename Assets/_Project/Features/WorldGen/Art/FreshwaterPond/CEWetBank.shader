Shader "ProjectCE/WorldGen/Wet Pond Bank"
{
    Properties
    {
        _Wet ("Wet silt", Color) = (0.245, 0.217, 0.137, 1)
        _Damp ("Damp soil", Color) = (0.40, 0.35, 0.22, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-25" }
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
                half4 _Wet;
                half4 _Damp;
            CBUFFER_END
            struct Input { float4 vertex : POSITION; half4 color : COLOR; };
            struct Output { float4 clip : SV_POSITION; float3 world : TEXCOORD0; half fog : TEXCOORD1; half4 color : COLOR; };
            Output Vert(Input input)
            {
                Output o;
                VertexPositionInputs p = GetVertexPositionInputs(input.vertex.xyz);
                o.clip = p.positionCS; o.world = p.positionWS; o.color = input.color;
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }
            float Noise(float2 p)
            {
                float2 cell = floor(p);
                float2 f = frac(p);
                f = f*f*(3.0-2.0*f);
                float4 seeds = dot(cell, float2(127.1,311.7)) + float4(0.0,127.1,311.7,438.8);
                float4 v = frac(sin(seeds) * 43758.5453);
                return lerp(lerp(v.x,v.y,f.x),lerp(v.z,v.w,f.x),f.y);
            }
            half4 Frag(Output input) : SV_Target
            {
                float2 p = input.world.xz;
                half variation = Noise(p * 2.3) * .56 + Noise(p * 13.0) * .30 + Noise(p * 43.0) * .14;
                half3 color = lerp(_Wet.rgb, _Damp.rgb, smoothstep(.22,.89,input.color.r));
                color *= .67 + variation * .61;
                Light sun = GetMainLight();
                color *= .80 + sun.color * saturate(sun.direction.y) * .27;
                return half4(MixFog(color,input.fog),input.color.a * smoothstep(.08,.61,variation));
            }
            ENDHLSL
        }
    }
}

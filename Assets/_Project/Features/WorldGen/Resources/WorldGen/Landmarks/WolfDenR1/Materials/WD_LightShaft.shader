Shader "CastEmber/WolfDen/Daylight"
{
    Properties
    {
        [HDR] _Tint("Shaft color",Color)=(1.0,0.69,0.31,0.12)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Name "Daylight"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off
            ZTest LEqual
            ZWrite Off
            Blend SrcAlpha One
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
            CBUFFER_END
            struct Attributes { float3 pos:POSITION; float2 uv:TEXCOORD0; };
            struct Varyings { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float3 wp:TEXCOORD1; };
            Varyings vert(Attributes a)
            {
                Varyings o;
                o.wp=TransformObjectToWorld(a.pos);
                o.pos=TransformWorldToHClip(o.wp);
                o.uv=a.uv;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float u=i.uv.x, h=i.uv.y;
                float rim=smoothstep(0,0.19,u)*smoothstep(0,0.225,1-u);
                float fade=smoothstep(0.0,0.25,h)*smoothstep(0,0.055,1-h);
                float dust=.70+.114*sin(u*68.5)+.114*sin(u*27.2+2.4)+.04*sin(u*139+0.9);
                float d=distance(GetCameraPositionWS(),i.wp);
                return half4(_Tint.rgb,_Tint.a*rim*fade*dust*(0.36+h)*smoothstep(0.25,1.3,d));
            }
            ENDHLSL
        }
    }
}

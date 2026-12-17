// 바다 수면은 섬 밑까지 한 장으로 깔려 있어, 강바닥이 해수면보다 낮은 하류에서는 강 속에 바다가 한 겹 더 보인다.
// 바다를 그리기 직전에 강 안쪽 화면의 깊이를 맨 앞으로 채워 바다를 막고(Hide), 바다를 그린 뒤 원래 깊이로 되돌린다(Restore).
Shader "ProjectCE/WorldGen/RiverSeaMask"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        // 뒷면만 그려야 카메라가 덩어리 안에 들어와도, 가까운 면이 잘려도 빈틈없이 가린다.
        Cull Front
        ColorMask 0
        ZWrite On
        ZTest Always
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        struct V { float4 clip : SV_POSITION; float3 world : TEXCOORD0; };
        // 해수면 위아래로 가리는 두께(m). 파도(±0.12m)를 덮되, 하구 끝의 바다까지 가리지 않게 카메라가 해수면에 가까울 때만 두껍게 한다.
        float Half() { return lerp(.5, .14, saturate((abs(GetCameraPositionWS().y) - .45) / .4)); }
        V Vert(float4 vertex : POSITION)
        {
            V o;
            o.world = TransformObjectToWorld(float3(vertex.x, 0, vertex.z));
            o.world.y += vertex.y * Half();
            o.clip = TransformWorldToHClip(o.world);
            return o;
        }
        // 덩어리에 닿기 전에 땅이나 나무에 가린 곳은 건드리지 않는다.
        float SceneDepth(V i)
        {
            float raw = SampleSceneDepth(GetNormalizedScreenSpaceUV(i.clip));
            float eye = abs(GetCameraPositionWS().y);
            float enter = saturate((eye - Half()) / max(1e-4, abs(GetCameraPositionWS().y - i.world.y)));
            clip(LinearEyeDepth(raw, _ZBufferParams) - LinearEyeDepth(i.clip.z, _ZBufferParams) * enter);
            return raw;
        }
        ENDHLSL
        Pass
        {
            Name "Hide"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(V i, out float depth : SV_Depth) : SV_Target
            {
                SceneDepth(i);
                depth = UNITY_NEAR_CLIP_VALUE;
                return 0;
            }
            ENDHLSL
        }
        Pass
        {
            Name "Restore"
            Tags { "LightMode"="SRPDefaultUnlit" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(V i, out float depth : SV_Depth) : SV_Target
            {
                depth = SceneDepth(i);
                return 0;
            }
            ENDHLSL
        }
    }
}

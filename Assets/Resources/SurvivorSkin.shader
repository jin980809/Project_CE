// Textured material for the survivor. The rest of the island uses vertex colors (IslandPaint).
Shader "Island/SurvivorSkin" {
    Properties {
        _MainTex ("Color", 2D) = "white" {}
        _BumpMap ("Normal", 2D) = "bump" {}
        _OrmMap ("Occlusion (R), roughness (G), metal (B)", 2D) = "white" {}
    }
    SubShader {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard addshadow fullforwardshadows
        #pragma target 3.0
        sampler2D _MainTex, _BumpMap, _OrmMap;
        struct Input { float2 uv_MainTex; };
        void surf(Input IN, inout SurfaceOutputStandard o) {
            fixed3 orm = tex2D(_OrmMap, IN.uv_MainTex).rgb;
            // A little darker, so the sunlit side keeps its colors under the bright island light.
            o.Albedo = tex2D(_MainTex, IN.uv_MainTex).rgb * .82;
            o.Normal = UnpackNormal(tex2D(_BumpMap, IN.uv_MainTex));
            o.Occlusion = orm.r;
            o.Smoothness = 1 - orm.g;
            o.Metallic = orm.b;
        }
        ENDCG
    }
    FallBack "Diffuse"
}

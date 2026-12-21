// 둥근 미니맵(인게임 시안 13). IMGUI는 그림을 원으로 자를 수 없어서, MapHud가 Graphics.DrawTexture로 이 재질을 써서
// 섬 지도 중 _UvRect 범위만 잘라 그리고 리소스 Map/Mask의 알파로 바깥을 지운다. 그 위에 Map/Bezel 테두리를 얹는다.
Shader "Hidden/ProjectCE/MinimapMask"
{
    Properties
    {
        _MainTex ("Map", 2D) = "white" {}
        _Mask ("Mask (alpha)", 2D) = "white" {}
        _UvRect ("Map UV (x, y, w, h)", Vector) = (0, 0, 1, 1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off
        ZWrite Off
        ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            sampler2D _Mask;
            float4 _UvRect;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            v2f vert(appdata_img v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // 그리는 네모 안 좌표(0~1)를 지도 그림의 잘라 낸 범위로 옮긴다. 마스크는 네모 기준 그대로.
                fixed4 c = tex2D(_MainTex, _UvRect.xy + i.uv * _UvRect.zw);
                c.a *= tex2D(_Mask, i.uv).a;
                return c;
            }
            ENDCG
        }
    }
}

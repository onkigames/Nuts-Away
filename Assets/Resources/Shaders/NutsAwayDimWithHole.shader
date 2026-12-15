// Full-screen UI dim that leaves holes where _MainTex has alpha (the extra slots rendered by LosePanel's slot camera).
// The real, post-processed slots show through the hole, so their colours match the game exactly.
Shader "NutsAway/UI/Dim With Hole"
{
    Properties
    {
        [PerRendererData] _MainTex ("Hole Mask (alpha)", 2D) = "black" {}
        _Color ("Tint", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };

            sampler2D _MainTex;
            fixed4 _Color;

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color * _Color;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                fixed hole = tex2D(_MainTex, i.uv).a;
                fixed4 c = i.color;
                c.a *= 1 - saturate(hole);
                return c;
            }
            ENDCG
        }
    }
}

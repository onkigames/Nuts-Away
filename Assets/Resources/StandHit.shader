Shader "NutsAway/Stand Hit"
{
    Properties
    {
        _MainTex ("Particle texture", 2D) = "white" {}
        _TintColor ("Tint", Color) = (1,1,1,1)
        _DstBlend ("Destination blend", Float) = 1
        _BehindGeometry ("Glow behind models", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+20" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend One [_DstBlend]
            ColorMask RGB
            Cull Off
            ZWrite Off
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _TintColor;
                float _BehindGeometry;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                // Soft glow belongs around the stand, underneath opaque models.
                if (_BehindGeometry > .5)
                {
                    #if UNITY_REVERSED_Z
                        output.positionCS.z = 0;
                    #else
                        output.positionCS.z = output.positionCS.w;
                    #endif
                }
                output.color = input.color * _TintColor;
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                half4 color = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv) * input.color;
                return half4(color.rgb * color.a, color.a);
            }
            ENDHLSL
        }
    }
}

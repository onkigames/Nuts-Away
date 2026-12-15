Shader "NutsAway/Pipe Ghost Unlit"
{
    Properties
    {
        _Tint ("Tint", Color) = (0.863, 0.906, 1, 1)
        _Period ("Dash period", Float) = 0.45
        _Dash ("Dash length", Float) = 0.3
        _HalfWidth ("Half width", Float) = 0.0275
        _Opacity ("Opacity", Range(0,1)) = 1
        _Shrink ("Width", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Name "PipeGhost"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                float _Period, _Dash, _HalfWidth, _Opacity, _Shrink;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                // Keep the projected contour, but let every gameplay surface occlude it.
                #if UNITY_REVERSED_Z
                    output.positionCS.z = 0;
                #else
                    output.positionCS.z = output.positionCS.w;
                #endif
                output.uv = input.uv;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float period = max(0.001, _Period);
                float phase = frac(input.uv.x / period) * period;
                float dashAA = max(fwidth(input.uv.x), 0.0001);
                float dash = smoothstep(0, dashAA, phase) * (1 - smoothstep(_Dash - dashAA, _Dash + dashAA, phase));
                float widthAA = max(fwidth(input.uv.y), 0.0001);
                float halfWidth = _HalfWidth * saturate(_Shrink);
                float width = 1 - smoothstep(halfWidth - widthAA, halfWidth + widthAA, abs(input.uv.y));
                half alpha = _Tint.a * saturate(_Opacity) * dash * width;
                clip(alpha - 0.001);
                return half4(_Tint.rgb, alpha);
            }
            ENDHLSL
        }
    }
}

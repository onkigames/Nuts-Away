Shader "NutsAway/Pipe Ghost Glow"
{
    Properties
    {
        _DistanceTex ("Distance field", 2D) = "white" {}
        _DistanceRange ("Distance range", Float) = 1
        _Tint ("Tint", Color) = (1,1,1,1)
        _Opacity ("Opacity", Range(0,1)) = 0
        _Radius ("Radius", Float) = 1
        _Width ("Width", Float) = .22
        _Inner ("Inner softness", Float) = 1
        _Outer ("Outer softness", Float) = .25
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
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
            TEXTURE2D(_DistanceTex); SAMPLER(sampler_DistanceTex);
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                float _DistanceRange, _Opacity, _Radius, _Width, _Inner, _Outer;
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
                float2 encoded = SAMPLE_TEXTURE2D(_DistanceTex, sampler_DistanceTex, input.uv).rg;
                float distance = dot(encoded, float2(65280.0/65535.0, 255.0/65535.0)) * _DistanceRange;
                float aa = max(fwidth(distance), .0001);
                float inner = smoothstep(_Radius - _Width, _Radius - _Width + max(aa, _Width * _Inner), distance);
                float outer = 1 - smoothstep(_Radius - max(aa, _Width * _Outer), _Radius + aa, distance);
                return half4(_Tint.rgb, _Tint.a * _Opacity * inner * outer);
            }
            ENDHLSL
        }
    }
}

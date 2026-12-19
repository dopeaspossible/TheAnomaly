Shader "TheAnomaly/CRTOverlay"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _ScanlineIntensity ("Scanline Intensity", Range(0.0, 0.5)) = 0.14
        _ScanlineCount ("Scanline Count", Range(120.0, 960.0)) = 420.0
        _VignetteIntensity ("Vignette Intensity", Range(0.0, 0.8)) = 0.24
        _GlitchIntensity ("Glitch Intensity", Range(0.0, 1.0)) = 0.0
        _GlitchTime ("Glitch Time", Float) = 0.0
        _PhosphorTint ("Phosphor Tint", Color) = (0.224, 1.0, 0.478, 1.0)
        _WarningTint ("Warning Tint", Color) = (1.0, 0.165, 0.235, 1.0)
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "CRTOverlayPass"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                half4 color       : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv          : TEXCOORD0;
                half4 color        : COLOR;
            };

            CBUFFER_START(UnityPerMaterial)
                half _ScanlineIntensity;
                half _ScanlineCount;
                half _VignetteIntensity;
                half _GlitchIntensity;
                float _GlitchTime;
                half4 _PhosphorTint;
                half4 _WarningTint;
            CBUFFER_END

            float hash11(float p)
            {
                p = frac(p * 0.1031);
                p *= p + 33.33;
                p *= p + p;
                return frac(p);
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;

                // Subtle horizontal CRT scanlines
                half scan = sin(uv.y * _ScanlineCount * 3.14159265h) * 0.5h + 0.5h;
                half scanDark = (1.0h - scan) * _ScanlineIntensity;

                // Faint corner vignette framing the 1999 CRT monitor
                float2 centered = uv * 2.0 - 1.0;
                half vig = saturate(dot(centered, centered) * 0.55h) * _VignetteIntensity;

                half3 col = half3(0.02h, 0.04h, 0.03h);
                half alpha = saturate(scanDark + vig);

                return half4(col, alpha * input.color.a);
            }
            ENDHLSL
        }
    }
}

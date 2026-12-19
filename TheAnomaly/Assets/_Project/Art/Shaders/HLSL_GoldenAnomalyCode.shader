Shader "TheAnomaly/GoldenAnomalyCode"
{
    Properties
    {
        _CoreColor ("Deep Core Color", Color) = (0.09, 0.04, 0.01, 1.0)
        _GoldColor ("Molten Gold Color", Color) = (1.0, 0.68, 0.14, 1.0)
        _HotColor ("White-Gold Hot Color", Color) = (1.0, 0.97, 0.84, 1.0)
        _CoronaExtrude ("Corona Extrude", Range(0.01, 0.12)) = 0.048
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry+5"
            "RenderPipeline" = "UniversalPipeline"
        }

        // Pass 1: Molten golden-fire source code + white-hot Fresnel rim on Neo's body
        Pass
        {
            Name "GoldenBody"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                float3 positionOS  : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _GoldColor;
                half4 _HotColor;
                half _CoronaExtrude;
            CBUFFER_END

            float hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float noise3(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);

                float n000 = hash31(i + float3(0, 0, 0));
                float n100 = hash31(i + float3(1, 0, 0));
                float n010 = hash31(i + float3(0, 1, 0));
                float n110 = hash31(i + float3(1, 1, 0));
                float n001 = hash31(i + float3(0, 0, 1));
                float n101 = hash31(i + float3(1, 0, 1));
                float n011 = hash31(i + float3(0, 1, 1));
                float n111 = hash31(i + float3(1, 1, 1));

                float nx00 = lerp(n000, n100, f.x);
                float nx10 = lerp(n010, n110, f.x);
                float nx01 = lerp(n001, n101, f.x);
                float nx11 = lerp(n011, n111, f.x);
                return lerp(lerp(nx00, nx10, f.y), lerp(nx01, nx11, f.y), f.z);
            }

            Varyings vert(Attributes input)
            {
                Varyings o;
                VertexPositionInputs pi = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs ni = GetVertexNormalInputs(input.normalOS);
                o.positionHCS = pi.positionCS;
                o.positionWS = pi.positionWS;
                o.normalWS = ni.normalWS;
                o.positionOS = input.positionOS.xyz;
                return o;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 posWS = input.positionWS;
                float3 nWS = normalize(input.normalWS);
                float3 viewDir = normalize(_WorldSpaceCameraPos.xyz - posWS);
                float t = _Time.y;

                // Domain-warped swirling golden energy filaments & crackling code veins
                float3 p = posWS * 7.5 + float3(0.0, -t * 1.4, 0.0);
                float n1 = noise3(p);
                float n2 = noise3(p * 2.2 + float3(n1 * 2.1, t * 2.2, -n1 * 1.7));
                float n3 = noise3(p * 4.8 + float3(-t * 1.8, n2 * 2.4, t * 1.3));

                // Sharp glowing ridge lines (like burning golden lightning / source code veins)
                float ridge1 = 1.0 - abs(n2 * 2.0 - 1.0);
                ridge1 = pow(saturate(ridge1), 3.2);
                float ridge2 = 1.0 - abs(n3 * 2.0 - 1.0);
                ridge2 = pow(saturate(ridge2), 4.0);

                // Sparkle micro-glyph shimmer
                float sparkle = pow(saturate(n3 * n2 * 1.65), 3.5);

                // Subtle glowing chest/heart energy bloom (matches the bright golden core in the photo)
                float chestDist = length(input.positionOS - float3(0.0, 1.25, 0.0));
                float chestGlow = exp(-chestDist * 2.6) * (0.65 + 0.15 * sin(t * 4.2));

                // Intense blazing white-gold Fresnel silhouette rim
                float ndotv = saturate(dot(nWS, viewDir));
                float rimWide = pow(1.0 - ndotv, 1.75);
                float rimHot = pow(1.0 - ndotv, 3.8);

                float goldIntensity = ridge1 * 1.25 + ridge2 * 0.85 + chestGlow * 0.75 + rimWide * 1.15;
                float hotIntensity = pow(ridge1 * ridge2, 0.9) * 1.35 + sparkle * 1.1 + chestGlow * 0.55 + rimHot * 1.85;

                half3 col = _CoreColor.rgb;
                col += _GoldColor.rgb * (half)goldIntensity;
                col += _HotColor.rgb * (half)hotIntensity;

                return half4(col, 1.0h);
            }
            ENDHLSL
        }

        // Pass 2: Spiky radiant white-gold solar corona hugging Neo's live silhouette
        Pass
        {
            Name "GoldenCorona"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            Cull Front
            ZWrite Off
            Blend One One

            HLSLPROGRAM
            #pragma vertex vertCorona
            #pragma fragment fragCorona
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                float  spike       : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _GoldColor;
                half4 _HotColor;
                half _CoronaExtrude;
            CBUFFER_END

            Varyings vertCorona(Attributes input)
            {
                Varyings o;
                float t = _Time.y;
                float3 nOS = normalize(input.normalOS);

                // Animated spiky radiant rays shooting out around the body contour
                float s1 = sin(input.positionOS.y * 42.0 + input.positionOS.x * 31.0 + t * 7.5);
                float s2 = cos(input.positionOS.z * 37.0 - input.positionOS.y * 29.0 - t * 5.2);
                float spike = saturate(0.5 + 0.5 * s1 * s2);
                float extrude = _CoronaExtrude * (0.65 + 1.15 * spike * spike);

                float3 displacedOS = input.positionOS.xyz + nOS * extrude;
                VertexPositionInputs pi = GetVertexPositionInputs(displacedOS);
                VertexNormalInputs ni = GetVertexNormalInputs(nOS);

                o.positionHCS = pi.positionCS;
                o.positionWS = pi.positionWS;
                o.normalWS = ni.normalWS;
                o.spike = spike;
                return o;
            }

            half4 fragCorona(Varyings input) : SV_Target
            {
                float3 nWS = normalize(input.normalWS);
                float3 viewDir = normalize(_WorldSpaceCameraPos.xyz - input.positionWS);
                // Because Cull Front draws backfaces, dot(-nWS, viewDir) is strongest near silhouette edge
                float rim = saturate(1.0 - abs(dot(nWS, viewDir)));
                float glow = pow(rim, 1.55) * (0.45 + 0.75 * input.spike);
                half3 col = lerp(_GoldColor.rgb, _HotColor.rgb, (half)saturate(rim * 1.15)) * (half)(glow * 0.82);
                return half4(col, 1.0h);
            }
            ENDHLSL
        }
    }
}

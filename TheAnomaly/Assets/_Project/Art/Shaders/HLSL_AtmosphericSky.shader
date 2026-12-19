Shader "TheAnomaly/AtmosphericSky"
{
    Properties
    {
        _ZenithColor ("Zenith Color", Color) = (0.16, 0.36, 0.58, 1.0)
        _MidSkyColor ("Mid Sky Color", Color) = (0.38, 0.58, 0.72, 1.0)
        _HorizonColor ("Horizon Color", Color) = (0.64, 0.75, 0.80, 1.0)
        _GroundColor ("Ground Color", Color) = (0.16, 0.20, 0.21, 1.0)

        _SunColor ("Sun Core Color", Color) = (1.0, 0.97, 0.88, 1.0)
        _SunHaloColor ("Sun Halo Color", Color) = (1.0, 0.86, 0.64, 1.0)
        _SunSize ("Sun Disc Size", Range(0.995, 0.9999)) = 0.9989
        _SunIntensity ("Sun Intensity", Range(0.5, 6.0)) = 3.2
        _HaloPower ("Halo Tightness", Range(4.0, 64.0)) = 18.0

        _CloudColorLit ("Cloud Lit Color", Color) = (0.98, 0.97, 0.94, 1.0)
        _CloudColorShadow ("Cloud Shadow Color", Color) = (0.48, 0.57, 0.64, 1.0)
        _CloudCoverage ("Cloud Coverage", Range(0.0, 1.0)) = 0.48
        _CloudSoftness ("Cloud Softness", Range(0.05, 0.5)) = 0.22
        _CloudScale ("Cloud Scale", Range(0.5, 4.0)) = 1.65
        _CloudSpeed ("Cloud Drift Speed", Range(0.0, 0.1)) = 0.012
        _CloudOpacity ("Cloud Opacity", Range(0.0, 1.0)) = 0.92
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Background"
            "RenderType" = "Background"
            "PreviewType" = "Skybox"
            "RenderPipeline" = "UniversalPipeline"
        }

        Cull Off
        ZWrite Off

        Pass
        {
            Name "AtmosphericSkyPass"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RealtimeLights.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 viewDirWS  : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor;
                half4 _MidSkyColor;
                half4 _HorizonColor;
                half4 _GroundColor;
                half4 _SunColor;
                half4 _SunHaloColor;
                float _SunSize;
                float _SunIntensity;
                float _HaloPower;
                half4 _CloudColorLit;
                half4 _CloudColorShadow;
                float _CloudCoverage;
                float _CloudSoftness;
                float _CloudScale;
                float _CloudSpeed;
                float _CloudOpacity;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);

                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));

                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            // Lightweight 3-octave FBM (WebGL 2.0 / integrated GPU friendly)
            float Fbm3(float2 p)
            {
                float2x2 rot = float2x2(0.80, -0.60, 0.60, 0.80);
                float v = 0.50 * ValueNoise(p);
                p = mul(rot, p) * 2.03 + float2(17.1, 31.7);
                v += 0.28 * ValueNoise(p);
                p = mul(rot, p) * 2.03 + float2(17.1, 31.7);
                v += 0.16 * ValueNoise(p);
                return v;
            }

            float Fbm2(float2 p)
            {
                float2x2 rot = float2x2(0.80, -0.60, 0.60, 0.80);
                float v = 0.62 * ValueNoise(p);
                p = mul(rot, p) * 2.05 + float2(17.1, 31.7);
                v += 0.32 * ValueNoise(p);
                return v;
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.viewDirWS = input.positionOS.xyz;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 dir = normalize(input.viewDirWS);
                float3 sunDir = normalize(_MainLightPosition.xyz);

                // Smooth atmospheric gradient (horizon -> mid -> zenith)
                float up = dir.y;
                half3 sky;
                if (up >= 0.0)
                {
                    float t1 = smoothstep(0.0, 0.28, up);
                    float t2 = smoothstep(0.22, 0.88, up);
                    sky = lerp(_HorizonColor.rgb, _MidSkyColor.rgb, t1);
                    sky = lerp(sky, _ZenithColor.rgb, t2);
                }
                else
                {
                    float tg = smoothstep(0.0, -0.35, up);
                    sky = lerp(_HorizonColor.rgb, _GroundColor.rgb, tg);
                }

                // Sun atmospheric scatter (Mie glow + warm horizon band toward sun)
                float sunDot = saturate(dot(dir, sunDir));
                float wideScatter = pow(sunDot, 3.0) * (1.0 - saturate(up * 1.4)) * 0.32;
                float halo = pow(sunDot, _HaloPower) * 0.55;
                float sunDisc = smoothstep(_SunSize - 0.0005, _SunSize + 0.0002, sunDot);
                sky += _SunHaloColor.rgb * (wideScatter + halo);

                // Procedural layered drifting clouds on upper hemisphere
                float cloudMask = 0.0;
                if (up > 0.005)
                {
                    float2 wind = float2(_CloudSpeed, _CloudSpeed * 0.38) * _Time.y;

                    // Curved projection avoids stretching near the horizon
                    float2 cloudUV = (dir.xz / (up + 0.16)) * _CloudScale + wind;
                    float density = Fbm3(cloudUV);

                    float threshold = 1.0 - _CloudCoverage;
                    float cumulus = smoothstep(threshold, threshold + _CloudSoftness, density);

                    // Subtle directional self-shadowing toward the sun (cheap 2-octave sample)
                    float2 sunOffset = sunDir.xz / (max(sunDir.y, 0.2) + 0.5) * 0.18;
                    float nSun = Fbm2(cloudUV + sunOffset);
                    float lit = saturate(0.55 + (density - nSun) * 2.4 + pow(sunDot, 5.0) * 0.45);
                    half3 cloudCol = lerp(_CloudColorShadow.rgb, _CloudColorLit.rgb, lit);
                    // Subtle warm silver lining when passing near the sun
                    cloudCol += _SunHaloColor.rgb * pow(sunDot, 12.0) * (1.0 - cumulus * 0.65) * 0.45;

                    // High wispy cirrus layer (single octave for high FPS)
                    float2 cirrusUV = (dir.xz / (up + 0.24)) * (_CloudScale * 2.8) + wind * 0.45;
                    float cirrus = smoothstep(0.62, 0.88, ValueNoise(cirrusUV)) * 0.24;

                    // Fade clouds smoothly into horizon haze
                    float horizonFade = smoothstep(0.01, 0.20, up);
                    float totalCloud = saturate(max(cumulus * _CloudOpacity, cirrus)) * horizonFade;
                    cloudMask = cumulus * horizonFade;

                    sky = lerp(sky, cloudCol, totalCloud);
                }

                // Draw crisp glowing sun disc occluded softly by thick cumulus
                float sunVis = (1.0 - saturate(cloudMask * 1.35)) * smoothstep(-0.02, 0.04, up);
                sky += _SunColor.rgb * sunDisc * _SunIntensity * sunVis;

                return half4(sky, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}

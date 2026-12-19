Shader "TheAnomaly/BarycentricWireframe"
{
    Properties
    {
        _WireColor ("Code Color", Color) = (0.14, 1.0, 0.42, 1.0)
        _FillColor ("Void Color", Color) = (0.0, 0.012, 0.006, 1.0)
        _WireThickness ("Code Density", Range(0.5, 4.0)) = 1.35
        _Alpha ("Alpha", Range(0.0, 1.0)) = 1.0
        _GlowBoost ("Character Hologram Boost", Range(0.5, 3.0)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "MatrixCodeVision"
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
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _WireColor;
                half4 _FillColor;
                half _WireThickness;
                half _Alpha;
                half _GlowBoost;
            CBUFFER_END

            float hash12(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            // Crisp procedural 5x5 Matrix katakana-like digital glyph inside a cell UV [0..1]
            float matrixGlyph(float2 cellUV, float seed)
            {
                // Margin around each glyph so columns & rows read cleanly
                if (cellUV.x < 0.14 || cellUV.x > 0.86 || cellUV.y < 0.10 || cellUV.y > 0.90)
                    return 0.0;

                float2 g = floor(float2((cellUV.x - 0.14) / 0.72 * 4.0, (cellUV.y - 0.10) / 0.80 * 5.0));
                float n = hash12(g + floor(seed * 19.0) * 7.13);
                // Bias strokes to look like crisp vertical/horizontal digital glyphs
                float stroke = step(0.46, n);
                return stroke;
            }

            // Evaluates cascading Matrix code rain on a 2D plane (x = column, y = vertical flow)
            float2 evalCodePlane(float2 uv, float scale, float timeVal)
            {
                float2 p = uv * scale;
                float2 cellId = floor(p);
                float2 cellUV = frac(p);

                float colHash = hash12(float2(cellId.x, 17.3));
                float colHash2 = hash12(float2(cellId.x, 91.7));

                // Variable fall speed & stream length per column
                float speed = lerp(2.2, 6.2, colHash);
                float streamLen = lerp(7.0, 18.0, colHash2);
                float flow = p.y + timeVal * speed + colHash * 40.0;
                float dropPhase = frac(flow / streamLen);

                // Bright leading head at dropPhase near 0, decaying tail upward
                float tail = pow(1.0 - dropPhase, 2.6);
                float head = pow(saturate(1.0 - dropPhase * 9.5), 3.0);

                // Sporadic column dimming so some columns are darker like the movie
                float colActive = step(0.18, hash12(float2(cellId.x, floor(flow / streamLen))));

                // Rapidly mutating glyph seed per cell
                float charRate = floor(timeVal * lerp(4.0, 11.0, colHash2) + hash12(cellId) * 23.0);
                float glyph = matrixGlyph(cellUV, hash12(cellId + charRate * 0.37));

                float body = glyph * tail * colActive;
                float spark = glyph * head * colActive;
                return float2(body, spark);
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS);
                output.positionHCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS = normInputs.normalWS;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 posWS = input.positionWS;
                float3 nWS = normalize(input.normalWS);
                float3 viewDir = normalize(_WorldSpaceCameraPos.xyz - posWS);

                // Triplanar blend weights so buildings, roads, cars, and characters all get crisp code streams
                float3 blend = abs(nWS);
                blend = pow(blend, 4.0);
                blend /= max(dot(blend, float3(1.0, 1.0, 1.0)), 0.0001);

                float t = _Time.y;
                float density = lerp(3.4, 5.2, saturate((_GlowBoost - 1.0) * 0.8));

                // Walls (XY and ZY): vertical rain streaming downward
                float2 codeX = evalCodePlane(float2(posWS.z, posWS.y), density, t);
                float2 codeZ = evalCodePlane(float2(posWS.x, posWS.y), density, t);
                // Floors / roads (XZ): luminous code streams flowing along the street/corridor
                float2 codeY = evalCodePlane(float2(posWS.x * 1.15, posWS.z * 0.85), density * 0.85, t * 0.75);

                float2 code = codeX * blend.x + codeY * blend.y + codeZ * blend.z;

                // Secondary finer micro-code layer for rich Matrix depth
                float2 microX = evalCodePlane(float2(posWS.z, posWS.y), density * 2.1, t * 1.35 + 11.0);
                float2 microZ = evalCodePlane(float2(posWS.x, posWS.y), density * 2.1, t * 1.35 + 11.0);
                float2 microY = evalCodePlane(float2(posWS.x, posWS.z), density * 1.8, t * 1.05 + 11.0);
                float2 micro = microX * blend.x + microY * blend.y + microZ * blend.z;

                // Holographic Fresnel rim + subtle vertical shading so silhouettes (especially Agents) pop cleanly
                float ndotv = saturate(dot(nWS, viewDir));
                float fresnel = pow(1.0 - ndotv, 2.1);
                float topRim = saturate(nWS.y * 0.35 + 0.65);

                // Subtle architectural grid lines on large flat walls/roads so city geometry stays legible
                float3 gFrac = abs(frac(posWS * 0.5) - 0.5);
                float gridLine = (1.0 - smoothstep(0.0, 0.025, min(min(gFrac.x, gFrac.y), gFrac.z))) * 0.14;

                float codeGlow = (code.x * 0.95 + micro.x * 0.42) * topRim;
                float whiteHot = (code.y * 1.15 + micro.y * 0.45);

                // Boost glowing character holograms (Agents / Neo / Peds) like the iconic Matrix hallway scene
                float charFactor = saturate(_GlowBoost - 1.0);
                float holoCore = charFactor * (0.28 + fresnel * 1.05 + code.x * 0.75);
                float envRim = fresnel * (0.32 + charFactor * 0.75);

                half3 baseGreen = _WireColor.rgb;
                half3 deepGreen = baseGreen * 0.14h + _FillColor.rgb;
                half3 hotWhite = lerp(baseGreen, half3(0.92h, 1.0h, 0.96h), 0.78h);

                half3 col = deepGreen * (0.22h + (half)gridLine + (half)(charFactor * 0.35));
                col += baseGreen * (half)(codeGlow * (0.85 + charFactor * 0.65) + envRim + holoCore * 0.65);
                col += hotWhite * (half)(whiteHot * (0.70 + charFactor * 0.55) + fresnel * charFactor * 0.65);

                // Atmospheric depth fade into Matrix void for distant skyline
                float dist = length(_WorldSpaceCameraPos.xyz - posWS);
                float depthFade = exp(-dist * 0.0115);
                col = lerp(half3(0.0h, 0.012h, 0.006h), col, (half)saturate(depthFade + charFactor * 0.25));

                return half4(col, _Alpha);
            }
            ENDHLSL
        }
    }
}

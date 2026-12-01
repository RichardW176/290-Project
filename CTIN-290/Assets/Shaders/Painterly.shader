// The painterly look: a generalized Kuwahara filter (eight overlapping sectors with polynomial weights, after
// Kyprianidis et al., "Image and Video Abstraction by Anisotropic Kuwahara Filtering"): each pixel takes the colour
// of whichever neighbouring sector is most even, so flat areas turn into brush-stroke patches while edges stay.
// On top: a little ink where the picture changes sharply, the weave of a canvas, and a touch of saturation.
// Run as a full-screen pass after post-processing (the "Painterly" renderer feature); driven by the Painterly
// override on a Volume, through globals set each frame (PainterlyLook.cs). Intensity 0 passes the picture through.
Shader "Hidden/Dinner/Painterly"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off Cull Off ZTest Always

        Pass
        {
            Name "Painterly"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"

            float _PainterlyIntensity;   // 0..1: how much of the painted picture shows
            float _PainterlyRadius;      // brush size, in pixels at 1080p
            float _PainterlySharpness;   // how strongly the most even sector wins (q)
            float _PainterlyHardness;    // how quickly a sector counts as uneven
            float _PainterlyPaper;       // canvas weave, 0..1
            float _PainterlyInk;         // darkening along sharp edges, 0..1
            float _PainterlySaturation;  // 1 = unchanged
            float _PainterlyStrokes;     // 0..1: wobbly, hand-drawn edges and the streaks of a brush
            float _PainterlyOutline;     // 0..1: ink outlines round the shapes of things (where depth or the surface's direction jumps)

            float3 Source(float2 uv) { return saturate(SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb); }
            float Luma(float3 c) { return dot(c, float3(0.299, 0.587, 0.114)); }
            float EyeDepth(float2 uv) { return LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams); }

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), u.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), u.x), u.y);
            }

            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float3 original = Source(uv);
                if (_PainterlyIntensity <= 0.001) return float4(original, 1.0);

                float2 screen = _ScaledScreenParams.xy;
                float2 texel = 1.0 / screen;
                // the brush keeps its size on screen whatever the resolution
                int r = clamp((int)round(_PainterlyRadius * screen.y / 1080.0), 1, 12);
                float2 px = uv * screen * (1080.0 / screen.y);   // pixels at 1080p, for everything drawn on the canvas

                // a hand never paints a ruler-straight edge: the brush wanders a few pixels off where it's aimed
                float2 wander = float2(Noise(px * 0.045), Noise(px * 0.045 + 31.7)) - 0.5;
                uv += wander * texel * (screen.y / 1080.0) * 7.0 * _PainterlyStrokes;

                // --- generalized Kuwahara, 8 sectors, polynomial weights
                const float zeroCross = 0.58;
                float zeta = 2.0 / r;
                float sinZ = sin(zeroCross);
                float eta = (zeta + cos(zeroCross)) / (sinZ * sinZ);
                float4 m[8];
                float3 s[8];
                [unroll] for (int k = 0; k < 8; k++) { m[k] = 0; s[k] = 0; }

                [loop] for (int y = -r; y <= r; y++)
                {
                    [loop] for (int x = -r; x <= r; x++)
                    {
                        float2 v = float2(x, y) / r;
                        float3 c = Source(uv + float2(x, y) * texel);
                        float w[8];
                        float sum = 0, z, vxx, vyy;
                        vxx = zeta - eta * v.x * v.x;
                        vyy = zeta - eta * v.y * v.y;
                        z = max(0, v.y + vxx);  w[0] = z * z; sum += w[0];
                        z = max(0, -v.x + vyy); w[2] = z * z; sum += w[2];
                        z = max(0, -v.y + vxx); w[4] = z * z; sum += w[4];
                        z = max(0, v.x + vyy);  w[6] = z * z; sum += w[6];
                        v = 0.70710678 * float2(v.x - v.y, v.x + v.y);
                        vxx = zeta - eta * v.x * v.x;
                        vyy = zeta - eta * v.y * v.y;
                        z = max(0, v.y + vxx);  w[1] = z * z; sum += w[1];
                        z = max(0, -v.x + vyy); w[3] = z * z; sum += w[3];
                        z = max(0, -v.y + vxx); w[5] = z * z; sum += w[5];
                        z = max(0, v.x + vyy);  w[7] = z * z; sum += w[7];
                        float g = exp(-3.125 * dot(v, v)) / max(sum, 1e-5);
                        [unroll] for (int j = 0; j < 8; j++)
                        {
                            float wk = w[j] * g;
                            m[j] += float4(c * wk, wk);
                            s[j] += c * c * wk;
                        }
                    }
                }

                float4 painted = 0;
                [unroll] for (int n = 0; n < 8; n++)
                {
                    float3 mean = m[n].rgb / max(m[n].w, 1e-5);
                    float3 var = abs(s[n] / max(m[n].w, 1e-5) - mean * mean);
                    float sigma2 = var.r + var.g + var.b;
                    float wn = 1.0 / (1.0 + pow(_PainterlyHardness * 1000.0 * sigma2, 0.5 * _PainterlySharpness));
                    painted += float4(mean * wn, wn);
                }
                float3 col = saturate(painted.rgb / max(painted.w, 1e-5));

                // --- a little ink where the picture changes sharply (the source's luminance gradient)
                float2 o = texel * 1.5;
                float gx = Luma(Source(uv + float2(o.x, 0))) - Luma(Source(uv - float2(o.x, 0)));
                float gy = Luma(Source(uv + float2(0, o.y))) - Luma(Source(uv - float2(0, o.y)));
                float edge = smoothstep(0.06, 0.32, sqrt(gx * gx + gy * gy));
                col *= 1.0 - _PainterlyInk * 0.45 * edge;

                // --- ink outlines, as a drawing has: round each shape's silhouette (depth jumps) and along its creases
                // (the surface turns sharply), so an arm reads against a body of the same colour
                if (_PainterlyOutline > 0.001)
                {
                    float2 e = texel * 1.4 * (screen.y / 1080.0);
                    float d0 = EyeDepth(uv);
                    float dA = EyeDepth(uv + e), dB = EyeDepth(uv - e);
                    float dC = EyeDepth(uv + float2(-e.x, e.y)), dD = EyeDepth(uv + float2(e.x, -e.y));
                    // second difference: flat on a receding floor or wall, large at a step
                    float lap = (abs(dA + dB - 2.0 * d0) + abs(dC + dD - 2.0 * d0)) / max(d0, 0.05);
                    float depthEdge = smoothstep(0.012, 0.035, lap);
                    float3 nA = SampleSceneNormals(uv + e), nB = SampleSceneNormals(uv - e);
                    float3 nC = SampleSceneNormals(uv + float2(-e.x, e.y)), nD = SampleSceneNormals(uv + float2(e.x, -e.y));
                    // (only sharp creases, a box's edges: the facets of a low-poly ball or pan are left unlined)
                    float normalEdge = smoothstep(1.25, 1.9, length(nA - nB) + length(nC - nD));
                    float line_ = saturate(max(depthEdge, normalEdge)) * _PainterlyOutline;
                    col = lerp(col, col * float3(0.16, 0.12, 0.11), line_);
                }

                // --- colour, a little richer
                float l = Luma(col);
                col = saturate(lerp(l.xxx, col, _PainterlySaturation));

                // --- the streaks a brush leaves: noise stretched along a slanted stroke direction
                float2 along = float2(0.8, 0.6), across = float2(-0.6, 0.8);
                float streak = Noise(float2(dot(px, along) * 0.05, dot(px, across) * 0.55)) * 0.65 + Noise(float2(dot(px, along) * 0.11, dot(px, across) * 1.1)) * 0.35;
                col *= 1.0 + (streak - 0.5) * 0.13 * _PainterlyStrokes;

                // --- the weave of a canvas: fine grain and a faint cross-hatch, in screen space at 1080p scale
                float grain = Noise(px * 0.9) * 0.6 + Noise(px * 0.23) * 0.4;
                float weave = sin(px.x * 1.7) * sin(px.y * 1.7);
                col *= 1.0 + _PainterlyPaper * ((grain - 0.5) * 0.11 + weave * 0.018);

                return float4(lerp(original, saturate(col), _PainterlyIntensity), 1.0);
            }
            ENDHLSL
        }
    }
}

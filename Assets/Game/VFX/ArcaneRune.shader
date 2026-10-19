// JuegoTI arcane floor runes. One unlit additive overlay material = one rune cluster.
//
// Every moving term is driven from _Time inside the fragment stage, so a cluster that covers many
// glyphs still costs a single draw call and no CPU. Nothing here writes depth or reads lighting:
// the runes read as light lying on the floor rather than as geometry, which keeps them legible in
// both the day and the night phase of DayNightCycle without touching the scene's lighting.
//
// Output is premultiplied ("Blend One OneMinusSrcAlpha") exactly like JuegoTI/PortalVortex, so
// overlapping clusters stack additively instead of one fading over another.
//
// Shapes are procedural and built in normalized quad space, so the disc and quad meshes share this
// shader and the material alone decides ring count, glyph count, band radius and fade.
Shader "JuegoTI/ArcaneRune"
{
    Properties
    {
        [HDR] _RuneColor ("Rune Color", Color) = (0.52, 0.24, 1, 1)
        [HDR] _GlowColor ("Glow Color", Color) = (0.55, 0.85, 1, 1)

        _Intensity ("Intensity", Float) = 1.6
        _Opacity ("Opacity", Range(0, 1)) = 1
        _Reveal ("Reveal", Range(0, 1)) = 1

        _RingCount ("Ring Count", Range(1, 24)) = 5
        _RingSharp ("Ring Sharpness", Range(0.002, 0.2)) = 0.03
        _SpinSpeed ("Spin Speed (negative reverses)", Float) = 0.08

        _TickCount ("Tick Count", Range(1, 128)) = 24
        _TickSharp ("Tick Sharpness", Range(0.002, 0.2)) = 0.04
        _TickInner ("Tick Inner Radius", Range(0, 1)) = 0.34
        _TickOuter ("Tick Outer Radius", Range(0, 1)) = 0.46

        _GlyphCount ("Glyph Count", Range(1, 64)) = 18
        _GlyphBand ("Glyph Band Radius", Range(0, 1)) = 0.66
        _GlyphBandWidth ("Glyph Band Width", Range(0.02, 0.5)) = 0.16

        _SeqSpeed ("Sequence Speed", Float) = 1.1
        _SeqStep ("Sequence Stagger", Float) = 0.55
        _PulseSpeed ("Pulse Speed", Float) = 0.9
        _PulseDepth ("Pulse Depth", Range(0, 1)) = 0.28

        _WaveSpeed ("Outward Wave Speed", Float) = 0.12
        _WaveWidth ("Outward Wave Width", Float) = 1.4

        _Fade ("Outer Fade Start", Range(0.1, 1)) = 0.78
        _CutInner ("Inner Cut Radius", Range(0, 0.99)) = 0

        _NoiseScale ("Noise Scale", Float) = 3.2
        _Wind ("Noise Wind Speed", Float) = 0.05
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
            "RenderPipeline" = "UniversalPipeline"
        }

        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "ArcaneRune"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _RuneColor;
                half4 _GlowColor;
                float _Intensity;
                float _Opacity;
                float _Reveal;
                float _RingCount;
                float _RingSharp;
                float _SpinSpeed;
                float _TickCount;
                float _TickSharp;
                float _TickInner;
                float _TickOuter;
                float _GlyphCount;
                float _GlyphBand;
                float _GlyphBandWidth;
                float _SeqSpeed;
                float _SeqStep;
                float _PulseSpeed;
                float _PulseDepth;
                float _WaveSpeed;
                float _WaveWidth;
                float _Fade;
                float _CutInner;
                float _NoiseScale;
                float _Wind;
            CBUFFER_END

            float Hash11(float x)
            {
                float v = frac(x * 0.1031);
                v *= v + 33.33;
                v *= v + v;
                return frac(v);
            }

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.23);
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

            float Fbm2(float2 p)
            {
                return ValueNoise(p) * 0.7 + ValueNoise(p * 2.11 + 7.7) * 0.3;
            }

            // Thin band centred on every integer of x; halfWidth is in the same units as x.
            // abs(frac(x) - 0.5) runs 0 at the middle of a period and 0.5 at every integer, so the
            // band is exactly the last halfWidth around each integer - not the whole period.
            float Stripe(float x, float halfWidth)
            {
                float d = abs(frac(x) - 0.5);
                return smoothstep(0.5 - halfWidth, 0.5, d);
            }

            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.uv = input.uv;
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float t = _Time.y;

                // Normalized planar coordinates: 0..1 over the mesh becomes -1..1 around its centre.
                float2 p = input.uv * 2.0 - 1.0;
                float r = max(length(p), 1e-4);
                float ang = atan2(p.y, p.x);

                // A single slow rotation phase shared by rings, ticks and glyphs. A negative
                // _SpinSpeed reverses all of them at once, which is how neighbouring clusters
                // counter-rotate.
                float spin = t * _SpinSpeed;
                float a = ang + spin;

                // ---------------------------------------------------------------- concentric rings
                float rings = Stripe(r * _RingCount + spin * 0.6, _RingSharp);

                // ---------------------------------------------------------------- radial tick marks
                float tickPhase = (a / 6.2831853) * _TickCount;
                float tickRadial = smoothstep(_TickInner, _TickInner + 0.03, r) *
                                   (1.0 - smoothstep(_TickOuter - 0.03, _TickOuter, r));
                float ticks = Stripe(tickPhase, _TickSharp) * tickRadial;

                // ---------------------------------------------------------------- glyph band
                // Each angular cell is one glyph. The cell index feeds both the shape pick and the
                // activation phase, so glyphs light up in sequence around the ring instead of
                // breathing in unison.
                float ga = (a / 6.2831853) * _GlyphCount;
                float cellIdx = floor(ga);
                float cellF = frac(ga);
                float h = Hash11(cellIdx + 1.0);

                // Band-local vertical coordinate, -1 at the inner edge and +1 at the outer edge.
                float ly = saturate((r - (_GlyphBand - _GlyphBandWidth)) / max(_GlyphBandWidth * 2.0, 1e-3));
                ly = ly * 2.0 - 1.0;
                float inBand = 1.0 - smoothstep(0.85, 1.05, abs(ly));

                float vertical = (1.0 - smoothstep(0.07, 0.13, abs(cellF - 0.5))) *
                                 (1.0 - smoothstep(0.62, 0.76, abs(ly)));
                float topBar = (1.0 - smoothstep(0.07, 0.13, abs(ly - 0.46))) *
                               (1.0 - smoothstep(0.24, 0.34, abs(cellF - 0.5)));
                float bottomBar = (1.0 - smoothstep(0.07, 0.13, abs(ly + 0.46))) *
                                  (1.0 - smoothstep(0.24, 0.34, abs(cellF - 0.5)));
                float diagonal = (1.0 - smoothstep(0.06, 0.12, abs((cellF - 0.5) - ly * 0.5))) *
                                 (1.0 - smoothstep(0.5, 0.66, abs(ly)));
                float dot0 = 1.0 - smoothstep(0.12, 0.2, length(float2(cellF - 0.5, ly * 0.9)));

                float glyph = vertical;
                glyph += topBar * step(0.34, h);
                glyph += bottomBar * step(0.58, h);
                glyph += diagonal * step(0.72, h);
                glyph += dot0 * step(0.86, h);
                glyph = saturate(glyph) * inBand;

                float activation = 0.35 + 0.65 * (0.5 + 0.5 * sin(t * _SeqSpeed - cellIdx * _SeqStep));

                // ---------------------------------------------------------------- outward pulse wave
                // A ring sweeps outward from the arena centre across every cluster at once, so the
                // whole floor shares one travelling event without any CPU coordination.
                float worldR = length(input.positionWS.xz);
                float wavePos = frac(t * _WaveSpeed) * 26.0;
                float waveDelta = (worldR - wavePos) / max(_WaveWidth, 0.05);
                float wave = exp(-waveDelta * waveDelta);

                // ---------------------------------------------------------------- modulation
                float wind = Fbm2(p * _NoiseScale + float2(t * _Wind, -t * _Wind * 0.73));
                float pulse = 1.0 + _PulseDepth * sin(t * _PulseSpeed + r * 2.3);

                float energy = (rings * 0.95 + ticks * 0.8 + glyph * activation * 1.3) * (0.72 + 0.56 * wind);
                energy = (energy + wave * 0.75) * pulse;

                // Circular mask: the mesh silhouette never shows because both terms reach zero
                // before the quad border.
                float mask = 1.0 - smoothstep(_Fade, 1.0, r);
                mask *= smoothstep(_CutInner, _CutInner + 0.05, r);

                float reveal = saturate(_Reveal);
                float3 color = lerp(_RuneColor.rgb, _GlowColor.rgb, saturate(glyph * activation + wave * 0.7));

                float3 outColor = color * energy * mask * _Intensity * reveal;
                float outAlpha = saturate(energy * mask * _Opacity * reveal);
                return half4(outColor, outAlpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}

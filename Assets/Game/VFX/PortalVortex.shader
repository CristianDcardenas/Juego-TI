// JuegoTI portal interior energy. One shader, four authored layers.
//
// Everything that moves inside the portal is driven from _Time inside this fragment stage, so the
// continuous rotation costs no CPU and cannot touch the portal frame's Transform. Each layer is a
// separate material with its own spin speed (the sign selects the direction), arm count, tightness
// and palette, so the layers read as independent volumes at different depths instead of one flat
// rotating texture.
//
// Output is premultiplied ("Blend One OneMinusSrcAlpha"): a layer with alpha 0 is pure additive
// glow, a layer with alpha 1 occludes what is behind it. That lets the background layer seal the
// opening while the spiral, foreground and core layers stack light on top of it.
Shader "JuegoTI/PortalVortex"
{
    Properties
    {
        [HDR] _OuterColor ("Outer Color", Color) = (0.3, 0.08, 0.62, 1)
        [HDR] _InnerColor ("Inner Color", Color) = (0.62, 0.35, 1, 1)
        [HDR] _CoreColor ("Core Color", Color) = (0.95, 0.9, 1, 1)

        _SpinSpeed ("Spin Speed (negative reverses)", Float) = 0.35
        _Arms ("Spiral Arms", Float) = 3
        _SpiralTightness ("Spiral Tightness", Float) = 2.6
        _NebulaMix ("Nebula Mix (0 = arms, 1 = cloud)", Range(0, 1)) = 0.2
        _NoiseScale ("Noise Scale", Float) = 2.2
        _Swirl ("Swirl Distortion", Range(0, 2)) = 0.55
        _DriftSpeed ("Noise Drift Speed", Float) = 0.06

        _RadialPower ("Radial Falloff Power", Float) = 1.6
        _FalloffStart ("Falloff Start Radius", Range(0, 1)) = 0.35
        _CoreSize ("Core Radius", Range(0.001, 1)) = 0.26
        _CorePower ("Core Power", Float) = 3
        _RimWidth ("Rim Width", Range(0.001, 1)) = 0.14
        _RimStrength ("Rim Strength", Float) = 0.9

        _PulseSpeed ("Pulse Speed", Float) = 1.6
        _PulseDepth ("Pulse Depth", Range(0, 1)) = 0.22

        _RectShape ("Rect Shape (0 = radial, 1 = fills the quad)", Range(0, 1)) = 0
        _RectFade ("Rect Fade", Range(0.001, 0.9)) = 0.1

        _Intensity ("Intensity", Float) = 1
        _Opacity ("Opacity", Range(0, 1)) = 1
        _Reveal ("Reveal", Range(0, 1)) = 1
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
            Name "PortalVortex"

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
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _OuterColor;
                half4 _InnerColor;
                half4 _CoreColor;
                float _SpinSpeed;
                float _Arms;
                float _SpiralTightness;
                float _NebulaMix;
                float _NoiseScale;
                float _Swirl;
                float _DriftSpeed;
                float _RadialPower;
                float _FalloffStart;
                float _CoreSize;
                float _CorePower;
                float _RimWidth;
                float _RimStrength;
                float _PulseSpeed;
                float _PulseDepth;
                float _RectShape;
                float _RectFade;
                float _Intensity;
                float _Opacity;
                float _Reveal;
            CBUFFER_END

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

            // Two octaves: enough to break the analytic spiral into something organic without paying
            // for a full fbm on every pixel of every layer.
            float Fbm2(float2 p)
            {
                return ValueNoise(p) * 0.68 + ValueNoise(p * 2.07 + 11.3) * 0.32;
            }

            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.uv = input.uv;
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float t = _Time.y;
                float2 p = input.uv * 2.0 - 1.0;

                // Rotation phase shared by every moving term in this layer. A negative _SpinSpeed
                // reverses every one of them, which is how adjacent layers counter-rotate.
                float drift = t * _SpinSpeed;
                float cs = cos(drift);
                float sn = sin(drift);

                // Cloud term: the plane itself is rotated before sampling, so the whole nebula turns.
                float2 turned = float2(p.x * cs - p.y * sn, p.x * sn + p.y * cs);
                float2 driftOffset = float2(t * _DriftSpeed, -t * _DriftSpeed * 0.73);
                float nebula = Fbm2(turned * _NoiseScale + driftOffset);

                // Swirl term: the spiral is built on a domain-warped copy of the plane so the arms
                // bend and breathe instead of staying a perfect pinwheel.
                float2 warp = float2(
                    Fbm2(p * _NoiseScale * 1.6 + float2(0.0, t * 0.21)),
                    Fbm2(p * _NoiseScale * 1.6 + float2(t * 0.19, 0.0))) - 0.5;
                float2 q = p + warp * _Swirl * 0.42;

                float qr = max(length(q), 1e-4);
                float qa = atan2(q.y, q.x);

                // Logarithmic spiral arms turning with the layer.
                float phase = _Arms * (qa - drift * 1.4) + log(qr) * _SpiralTightness;
                float arms = pow(saturate(sin(phase) * 0.5 + 0.5), 2.0);

                // A tighter harmonic turning the other way inside the same layer gives the arm
                // structure a second, faster cross-current.
                float phase2 = (_Arms + 2.0) * (qa + drift * 2.1) - log(qr) * _SpiralTightness * 1.6;
                float arms2 = pow(saturate(sin(phase2) * 0.5 + 0.5), 5.0);

                float detail = lerp(arms * 0.65 + arms2 * 0.35, nebula, _NebulaMix);

                // Radial falloff, hot core, and a thin gaussian ring at the aperture rim.
                float falloff = pow(saturate((1.0 - qr) / max(1.0 - _FalloffStart, 1e-3)), _RadialPower);
                float core = pow(saturate(1.0 - qr / _CoreSize), _CorePower);
                float rimDelta = (qr - 0.965) / _RimWidth;
                float rim = exp(-rimDelta * rimDelta);

                float pulse = 1.0 + _PulseDepth * sin(t * _PulseSpeed + qr * 4.0);
                float energy = (detail * (0.55 + 0.45 * falloff) + core * 1.35 + rim * _RimStrength * 0.6) * pulse;

                float3 color = lerp(_OuterColor.rgb, _InnerColor.rgb, saturate(detail * 0.55 + core));
                color = color * energy + _CoreColor.rgb * core * 0.9;

                // Edge mask: a circular aperture, or a rectangle that seals the whole opening. Both
                // reach zero exactly at the quad border so the mesh silhouette never shows.
                float radialMask = smoothstep(1.0, 0.82, qr);
                float2 ap = abs(p);
                float rectMask = (1.0 - smoothstep(1.0 - _RectFade, 1.0, ap.x)) *
                                 (1.0 - smoothstep(1.0 - _RectFade, 1.0, ap.y));
                float shape = lerp(radialMask, rectMask, _RectShape);

                float reveal = saturate(_Reveal);
                float3 outColor = color * shape * reveal * _Intensity;
                float outAlpha = saturate((detail * 0.75 + core) * _Opacity * reveal) * shape;

                return half4(outColor, outAlpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}

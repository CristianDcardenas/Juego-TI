// JuegoTI ground energy flow. Two authoring modes in one unlit additive shader:
//
//   _Mode 0 - a strip of flowing energy: lanes of light travelling along the strip's length, each
//             lane on its own speed and phase so the flow never reads as one sliding texture.
//   _Mode 1 - an expanding ring that grows, fades and restarts, for circular ground pulses.
//
// Like JuegoTI/PortalVortex and JuegoTI/ArcaneRune, everything moves from _Time in the fragment
// stage: no transforms, no CPU work, no per-frame material writes. Output is premultiplied so
// overlapping strips add light instead of one masking the other.
Shader "JuegoTI/GroundEnergyFlow"
{
    Properties
    {
        [HDR] _FlowColor ("Flow Color", Color) = (0.42, 0.24, 1, 1)
        [HDR] _HotColor ("Hot Core Color", Color) = (0.7, 0.95, 1, 1)

        _Intensity ("Intensity", Float) = 1.4
        _Opacity ("Opacity", Range(0, 1)) = 1
        _Reveal ("Reveal", Range(0, 1)) = 1

        _Mode ("Mode (0 = strip, 1 = ring)", Range(0, 1)) = 0

        _Lanes ("Lane Count", Range(1, 12)) = 3
        _LaneWidth ("Lane Width", Range(0.01, 0.3)) = 0.06
        _Wobble ("Lane Wobble", Range(0, 0.4)) = 0.12
        _FlowSpeed ("Flow Speed", Float) = 0.22
        _PacketDensity ("Packet Density", Range(0.5, 8)) = 2.2
        _BaseGlow ("Base Glow", Range(0, 1)) = 0.22
        _NoiseScale ("Noise Scale", Float) = 2.6

        _EndFade ("End Fade", Range(0.001, 0.5)) = 0.12

        _RingSpeed ("Ring Speed", Float) = 0.16
        _RingWidth ("Ring Width", Range(0.01, 0.5)) = 0.09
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
            Name "GroundEnergyFlow"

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
                half4 _FlowColor;
                half4 _HotColor;
                float _Intensity;
                float _Opacity;
                float _Reveal;
                float _Mode;
                float _Lanes;
                float _LaneWidth;
                float _Wobble;
                float _FlowSpeed;
                float _PacketDensity;
                float _BaseGlow;
                float _NoiseScale;
                float _EndFade;
                float _RingSpeed;
                float _RingWidth;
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
                float2 uv = input.uv;

                // ---------------------------------------------------------------- strip mode
                // uv.x runs across the strip and uv.y along it. Dividing the width into lanes and
                // giving every lane its own speed, phase and wobble is what turns a single quad into
                // a set of independent flows.
                float lanePhase = uv.x * _Lanes;
                float laneId = floor(lanePhase);
                float laneF = frac(lanePhase);
                float laneHash = Hash11(laneId + 1.0);

                float wobble = (ValueNoise(float2(uv.y * _NoiseScale + laneId * 5.7, laneId * 11.3)) - 0.5) * _Wobble;
                float laneCentre = 0.5 + wobble;
                float laneMask = 1.0 - smoothstep(_LaneWidth, _LaneWidth * 2.2, abs(laneF - laneCentre));

                float speed = _FlowSpeed * (0.55 + 0.9 * laneHash);
                float packetPhase = uv.y * _PacketDensity - t * speed + laneHash * 3.7;
                float packet = pow(saturate(1.0 - abs(frac(packetPhase) - 0.5) * 2.0), 3.0);

                float grain = ValueNoise(float2(uv.y * _NoiseScale * 3.0 - t * speed * 2.0, laneId * 3.1));
                float stripEnergy = laneMask * (packet * (0.55 + 0.85 * grain) + _BaseGlow * (0.35 + 0.65 * grain));

                float ends = smoothstep(0.0, _EndFade, uv.y) * (1.0 - smoothstep(1.0 - _EndFade, 1.0, uv.y));
                float stripAlpha = saturate(stripEnergy * ends);

                // ---------------------------------------------------------------- ring mode
                float2 p = uv * 2.0 - 1.0;
                float r = max(length(p), 1e-4);
                float phase = frac(t * _RingSpeed);
                float delta = (r - phase) / max(_RingWidth, 1e-3);
                float ring = exp(-delta * delta) * (1.0 - phase) * (1.0 - phase);
                float ringMask = 1.0 - smoothstep(0.9, 1.0, r);
                float ringAlpha = saturate(ring * ringMask);

                float alpha = lerp(stripAlpha, ringAlpha, _Mode);
                float core = lerp(stripEnergy * ends, ring * ringMask, _Mode);

                float3 color = lerp(_FlowColor.rgb, _HotColor.rgb, saturate(core));
                float reveal = saturate(_Reveal);
                return half4(color * alpha * _Intensity * reveal, alpha * _Opacity * reveal);
            }
            ENDHLSL
        }
    }

    Fallback Off
}

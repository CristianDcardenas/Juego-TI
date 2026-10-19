// JuegoTI ground engraving. A multiply-blended overlay that carves stone joints, a crack network
// and worn grime into whatever floor lies beneath it, without touching the floor's own material.
//
// Because it multiplies instead of lighting, it adds surface detail in both the day and the night
// phase and it never brightens the arena - which keeps it from competing with the additive rune and
// energy layers drawn after it (this material renders in Transparent-20, ahead of them).
//
// Fully static: no _Time, so the cost is one cheap fragment pass over the floor and nothing else.
Shader "JuegoTI/GroundEngraving"
{
    Properties
    {
        _Strength ("Overall Strength", Range(0, 1)) = 0.75

        _TileScale ("Stone Tile Scale", Float) = 0.42
        _JointWidth ("Joint Width", Range(0.001, 0.1)) = 0.012
        _JointStrength ("Joint Strength", Range(0, 1)) = 0.55

        _CrackScale ("Crack Scale", Float) = 0.9
        _CrackWarp ("Crack Warp", Range(0, 2)) = 0.7
        _CrackSharp ("Crack Sharpness", Range(0.5, 0.995)) = 0.9
        _CrackStrength ("Crack Strength", Range(0, 1)) = 0.8

        _GrimeScale ("Grime Scale", Float) = 0.16
        _Grime ("Grime Strength", Range(0, 1)) = 0.18

        _EdgeFade ("Edge Fade Start", Range(0.5, 0.99)) = 0.9
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent-20"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
            "RenderPipeline" = "UniversalPipeline"
        }

        Blend DstColor Zero
        ZWrite Off
        Cull Off

        Pass
        {
            Name "GroundEngraving"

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
                float _Strength;
                float _TileScale;
                float _JointWidth;
                float _JointStrength;
                float _CrackScale;
                float _CrackWarp;
                float _CrackSharp;
                float _CrackStrength;
                float _GrimeScale;
                float _Grime;
                float _EdgeFade;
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

            float Fbm2(float2 p)
            {
                return ValueNoise(p) * 0.68 + ValueNoise(p * 2.07 + 11.3) * 0.32;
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
                float2 wp = input.positionWS.xz;

                // ---------------------------------------------------------------- stone joints
                // Cells of a grid, but every cell boundary is measured in its own local space so the
                // joints read as laid slabs rather than as a texture grid.
                float2 cell = wp * _TileScale;
                float2 fracCell = frac(cell);
                float2 toBorder = min(fracCell, 1.0 - fracCell) / max(_TileScale, 1e-4);
                float joints = 1.0 - smoothstep(0.0, _JointWidth, min(toBorder.x, toBorder.y));

                // Per-slab tilt: alternate slabs darken slightly so the floor reads as separate stones.
                float slab = Hash21(floor(cell));
                float slabTone = (slab - 0.5) * 0.22;

                // ---------------------------------------------------------------- crack network
                // Warping the domain before sampling keeps the cracks organic; the ridged read turns
                // the noise into thin filaments instead of blobs.
                float2 warp = float2(Fbm2(wp * _CrackScale * 0.4), Fbm2(wp * _CrackScale * 0.4 + 19.7)) - 0.5;
                float n = Fbm2(wp * _CrackScale + warp * _CrackWarp);
                float ridge = 1.0 - abs(n * 2.0 - 1.0);
                float cracks = smoothstep(_CrackSharp, 1.0, ridge);

                // A second, finer fracture pass so the large cracks have hairline branches.
                float n2 = Fbm2(wp * _CrackScale * 2.6 + warp * _CrackWarp * 1.7 + 4.1);
                float ridge2 = 1.0 - abs(n2 * 2.0 - 1.0);
                float hairline = smoothstep(0.965, 1.0, ridge2) * 0.55;

                // ---------------------------------------------------------------- grime and wear
                float grime = Fbm2(wp * _GrimeScale) * _Grime;

                float darken = joints * _JointStrength + max(cracks, hairline) * _CrackStrength + grime + slabTone;
                darken = saturate(darken * _Strength);

                // Keep the quad's own border invisible: the multiplier returns to 1 at the edge.
                float2 p = input.uv * 2.0 - 1.0;
                float r = max(length(p), 1e-4);
                float mask = 1.0 - smoothstep(_EdgeFade, 1.0, r);

                float3 multiplier = 1.0 - darken * mask;
                return half4(multiplier, 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}

// JuegoTI arcane mote. Additive point sprite for the drifting floor and atmosphere particles.
//
// A dedicated shader rather than URP's Particles/Unlit so the blend mode needs no keyword setup and
// the vertex colour stream the ParticleSystem writes is honoured directly. One texture fetch, no
// lighting, no depth write.
Shader "JuegoTI/ArcaneMote"
{
    Properties
    {
        _MainTex ("Mote Texture", 2D) = "white" {}
        [HDR] _Tint ("Tint", Color) = (0.6, 0.4, 1, 1)
        _Intensity ("Intensity", Float) = 1.2
        _Softness ("Softness", Range(0.01, 1)) = 0.55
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

        Blend SrcAlpha One
        ZWrite Off
        Cull Off

        Pass
        {
            Name "ArcaneMote"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Tint;
                float _Intensity;
                float _Softness;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.uv = TRANSFORM_TEX(input.uv, _MainTex);
                o.color = input.color;
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                half falloff = pow(saturate(tex.a), max(_Softness, 0.01));
                half alpha = falloff * input.color.a * _Tint.a;
                half3 color = _Tint.rgb * tex.rgb * input.color.rgb * _Intensity;
                return half4(color * alpha, alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}

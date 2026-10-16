Shader "JuegoTI/GrayboxSky"
{
    Properties
    {
        _ZenithColor ("Zenith", Color) = (.16,.41,.68,1)
        _HorizonColor ("Horizon", Color) = (.65,.78,.81,1)
        _GroundColor ("Ground", Color) = (.22,.25,.2,1)
        _Exposure ("Exposure", Float) = 1
        _SunDirection ("Sun Direction", Vector) = (0,1,0,0)
        _SunColor ("Sun Color", Color) = (1,.95,.8,1)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 direction : TEXCOORD0; };
            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor, _HorizonColor, _GroundColor, _SunColor;
                float4 _SunDirection;
                float _Exposure;
            CBUFFER_END
            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.direction = input.positionOS.xyz;
                return o;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float3 d = normalize(input.direction);
                half3 color = lerp(_HorizonColor.rgb, _ZenithColor.rgb, pow(saturate(d.y), .55));
                color = lerp(color, _GroundColor.rgb, saturate(-d.y * 6));
                float disc = smoothstep(.99965, .9999, dot(d, normalize(_SunDirection.xyz)));
                color += disc * _SunColor.rgb * 1.8;
                return half4(color * _Exposure, 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}

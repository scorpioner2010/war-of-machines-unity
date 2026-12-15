Shader "Hidden/RAV/GrassInteractionStamp"
{
    Properties
    {
        _MainTex ("Source", 2D) = "black" {}
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            ZTest Always
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            float4 _StampFieldBounds;
            float4 _StampWorldToLocalRow0;
            float4 _StampWorldToLocalRow1;
            float4 _StampWorldToLocalRow2;
            float4 _StampLocalCenter;
            float4 _StampHalfExtents;
            float _StampPlaneY;
            float _StampStrength;
            float4 _StampDirection;
            float _Decay;

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                return output;
            }

            float BoxInfluence(float2 uv)
            {
                float2 worldXZ = _StampFieldBounds.xy + uv * _StampFieldBounds.zw;
                float3 worldPosition = float3(worldXZ.x, _StampPlaneY, worldXZ.y);
                float4 worldPositionWithW = float4(worldPosition, 1.0f);
                float3 localPosition = float3(
                    dot(worldPositionWithW, _StampWorldToLocalRow0),
                    dot(worldPositionWithW, _StampWorldToLocalRow1),
                    dot(worldPositionWithW, _StampWorldToLocalRow2));
                float3 localDelta = abs(localPosition - _StampLocalCenter.xyz);
                return localDelta.x <= _StampHalfExtents.x
                    && localDelta.y <= _StampHalfExtents.y
                    && localDelta.z <= _StampHalfExtents.z
                    ? 1.0f
                    : 0.0f;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float4 previous = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                float pressure = max(0.0f, previous.r - _Decay);
                float2 direction = previous.gb * 2.0f - 1.0f;
                float influence = BoxInfluence(input.uv);
                float stampedPressure = saturate(_StampStrength * influence);
                if (stampedPressure > pressure)
                {
                    pressure = stampedPressure;
                    direction = normalize(lerp(direction, _StampDirection.xy, influence));
                }

                return float4(
                    pressure,
                    direction.x * 0.5f + 0.5f,
                    direction.y * 0.5f + 0.5f,
                    1.0f);
            }
            ENDHLSL
        }
    }
}

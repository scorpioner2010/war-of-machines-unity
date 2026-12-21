Shader "RAV/Map/Woodland"
{
    Properties
    {
        _BaseMap("Two pine silhouettes", 2D) = "white" {}
        _Cutoff("Needle coverage", Range(0,1)) = .38
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Cull Off
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float _Cutoff;
            CBUFFER_END
            struct Attributes
            {
                float3 root : POSITION;
                float2 offset : TEXCOORD0;
                float2 uv : TEXCOORD1;
                half4 tint : COLOR;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 lightFog : TEXCOORD1;
            };
            Varyings Vert(Attributes input)
            {
                float3 root = TransformObjectToWorld(input.root);
                float3 right = normalize(float3(UNITY_MATRIX_V[0].x, 0, UNITY_MATRIX_V[0].z));
                float3 p = root + right * input.offset.x;
                p.y += input.offset.y;
                half side = sign(input.offset.x) * dot(right, _MainLightPosition.xyz);
                half canopy = input.tint.a * (.68h + .29h * side);
                Varyings o;
                o.positionCS = TransformWorldToHClip(p);
                o.uv = input.uv;
                o.lightFog.rgb = input.tint.rgb * (half3(.34,.44,.57) + _MainLightColor.rgb * canopy);
                o.lightFog.a = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                half4 pine = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                clip(pine.a - _Cutoff);
                half3 color = pine.rgb * input.lightFog.rgb;
                return half4(MixFog(color, input.lightFog.a), 1);
            }
            ENDHLSL
        }
    }
}

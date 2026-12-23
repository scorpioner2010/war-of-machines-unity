Shader "RAV/Map/Far Grass"
{
    Properties
    {
        _BaseMap("Grass atlas", 2D) = "white" {}
        _Cutoff("Alpha cutoff", Range(0,1)) = .29
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Cull Off
        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma shader_feature_local _BANK_REEDS
            #pragma target 4.5 _BANK_REEDS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #if defined(_BANK_REEDS)
                #include "Assets/Game/Shaders/TerrainGrassInteraction.hlsl"
            #else
                float _RAV_MapVeryHigh;
            #endif
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float _Cutoff;
            CBUFFER_END
            struct Attributes { float3 positionOS : POSITION; float4 color : COLOR; float4 pivot : TEXCOORD0; float2 uv : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; half3 color : COLOR; half fog : TEXCOORD0; float2 uv : TEXCOORD1; };
            Varyings Vert(Attributes input)
            {
                Varyings o;
                float3 root = TransformObjectToWorld(input.pivot.xyz);
                float distanceToCamera = distance(root, _WorldSpaceCameraPos);
                float seed = input.pivot.w;
                float3 offset = input.positionOS - input.pivot.xyz;
                #if defined(_BANK_REEDS)
                float coverage = 1 - smoothstep(155 + seed*22, 215 + seed*22, distanceToCamera);
                float pressure = 0;
                float3 bend = 0;
                if (_RAV_MapGrassFieldEnabled > .5 && coverage > 0)
                    bend = RAV_ReadMapField(root, pressure);
                float gust = sin(_Time.y * 1.8 + dot(input.pivot.xz,float2(.48,.19)));
                offset.xz += (gust * float2(.081,.031) * (1-pressure) + bend.xz * pressure * .82) * offset.y;
                offset.y *= 1 - .95 * pressure;
                o.color = input.color.rgb * lerp(.63,1.58,saturate((input.positionOS.y-input.pivot.y)*1.1));
                o.color *= 1 - _RAV_MapGrassDarkening.x * pow(pressure, max(.25, _RAV_MapGrassDarkening.y));
                #else
                // Move both ends of the transition with the longer Terrain grass range.
                float4 band = lerp(float4(110,150,210,255), float4(142,192,276,332), _RAV_MapVeryHigh);
                float coverage = smoothstep(band.x + seed*22, band.y + seed*12, distanceToCamera)
                    * (1 - smoothstep(band.z + seed*12, band.w + seed*8, distanceToCamera));
                offset.xz *= 1.22;
                o.color = lerp(half3(.98,1.06,.89), half3(1.18,1.06,.75), saturate((input.color.r-input.color.g)*12));
                #endif
                float3 p = root + TransformObjectToWorldDir(offset, false)*coverage;
                o.positionCS = TransformWorldToHClip(p);
                half3 lighting = max(SampleSH(half3(0,1,0)),half3(.13,.13,.10)) + _MainLightColor.rgb * .36h;
                o.color *= lighting;
                o.uv = input.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                half4 grass = SAMPLE_TEXTURE2D_BIAS(_BaseMap,sampler_BaseMap,input.uv,-.5);
                clip(grass.a - _Cutoff);
                return half4(MixFog(max(grass.rgb, half3(.052,.059,.022)) * input.color, input.fog),1);
            }
            ENDHLSL
        }
    }
}

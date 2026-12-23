Shader "Hidden/RAV/Map/Sunlit Air"
{
    Properties
    {
        _Extinction ("Extinction per metre", Range(0, 0.002)) = 0.00044
        _Reach ("Integration distance", Range(30, 260)) = 210
        _Forward ("Forward scattering", Range(0, 0.85)) = 0.62
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Sunlit Air"
            Cull Off ZWrite Off ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float _RAV_MapVeryHigh;
            CBUFFER_START(UnityPerMaterial)
                float _Extinction, _Reach, _Forward;
            CBUFFER_END

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                if (_RAV_MapVeryHigh < .5 || unity_OrthoParams.w > .5) return 0;
                float2 uv = GetNormalizedScreenSpaceUV(input.positionCS);
                float depth = SampleSceneDepth(uv);
                #if !UNITY_REVERSED_Z
                    depth = lerp(UNITY_NEAR_CLIP_VALUE, 1, depth);
                #endif
                float3 endPoint = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
                float3 delta = endPoint - _WorldSpaceCameraPos;
                float dist = max(length(delta), .001);
                float3 dir = delta / dist;
                float range = min(dist, _Reach);

                // Stratified samples integrate light only up to the nearest opaque surface.
                // One hardware shadow lookup per step, without surface PCF kernels.
                const int steps = 24;
                float jitter = frac(52.9829189 * frac(dot(input.positionCS.xy, float2(.06711056,.00583715))));
                half visibility = 0;
                [loop] for (int i = 0; i < steps; i++)
                {
                    float3 p = _WorldSpaceCameraPos + dir * ((i + jitter) * (range / steps));
                    half lit = MainLightRealtimeShadow(TransformWorldToShadowCoord(p));
                    #if defined(_LIGHT_COOKIES)
                        lit *= SampleMainLightCookie(p).r;
                    #endif
                    visibility += lit;
                }
                Light sun = GetMainLight();
                float g = _Forward;
                float d = max(.02, 1 + g*g - 2*g*dot(dir, sun.direction));
                float phase = (1-g*g) * rsqrt(d) / d;
                half3 scatter = half3(.115,.156,.21) + sun.color * (visibility / steps) * (.073 + .10 * phase);
                return half4(scatter, 1-exp(-_Extinction * range));
            }
            ENDHLSL
        }
    }
}

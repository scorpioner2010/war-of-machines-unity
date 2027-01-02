Shader "RAV/Map/River"
{
    Properties
    {
        [Normal] _Normal_Map ("Ripples", 2D) = "bump" {}
        _Deep_Water_Color ("Deep water", Color) = (.14,.31,.32,1)
        _Shallow_Water_Color ("Shallows", Color) = (.38,.49,.36,1)
        _Normal_Strength ("Ripple amplitude", Range(0, .2)) = .08
        _Sky ("Sky", Cube) = "" {}
        _SkyRotation ("Sky rotation", Float) = 0
        _Exposure ("Sky exposure", Float) = .0035
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-50" }
        Pass
        {
            Name "River"
            Tags { "LightMode"="UniversalForwardOnly" }
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            TEXTURE2D(_Normal_Map);
            SAMPLER(sampler_Normal_Map);
            #include "MapHorizon.hlsl"
            TEXTURECUBE(_Sky);
            SAMPLER(sampler_Sky);
            CBUFFER_START(UnityPerMaterial)
                half4 _Deep_Water_Color;
                half4 _Shallow_Water_Color;
                half _Normal_Strength;
                float _Exposure;
                float _SkyRotation;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv : TEXCOORD1;
                half fog : TEXCOORD2;
            };

            Varyings Vert(float3 positionOS : POSITION)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(positionOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = (o.positionWS.xz - GetObjectToWorldMatrix()._m03_m23) * .071;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float _RAV_MapVeryHigh;

            float SceneDepth(float2 uv)
            {
                return LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
            }

            // March only on visible river pixels. Fade to sky at the screen edge
            // and reject hits with a large depth discontinuity in front of the ray.
            half3 ReflectedBank(float3 origin, float3 direction, half3 sky)
            {
                bool fine = _RAV_MapVeryHigh > .5;
                float stepSize = fine ? .31 : .75;
                int steps = fine ? 26 : 12;
                float travel = 0;
                float2 hit = 0;
                half weight = 0;
                [loop] for (int i = 0; i < steps; i++)
                {
                    travel += stepSize;
                    float4 clip = TransformWorldToHClip(origin + direction * travel);
                    if (clip.w <= 0) break;
                    float2 uv = clip.xy * float2(.5, .5 * _ProjectionParams.x) / clip.w + .5;
                    if (any(abs(uv - .5) >= .5)) break;
                    float gap = clip.w - SceneDepth(uv);
                    if (gap > 0)
                    {
                        float2 border = min(uv,1-uv);
                        weight = saturate(min(border.x,border.y) * 11) * (1 - smoothstep(stepSize, stepSize * 2.5, gap));
                        hit = uv;
                        break;
                    }
                    stepSize *= fine ? 1.18 : 1.39;
                }
                return lerp(sky, SampleSceneColor(hit), weight);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = GetNormalizedScreenSpaceUV(input.positionCS);
                float3 toEye = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float eyeDepth = LinearEyeDepth(input.positionCS.z, _ZBufferParams);
                float depth = max(0, SceneDepth(uv) - eyeDepth);
                float2 flow = _Time.y * float2(.007, .014);
                half2 a = UnpackNormal(SAMPLE_TEXTURE2D(_Normal_Map, sampler_Normal_Map, input.uv + flow)).xy;
                half2 b = UnpackNormal(SAMPLE_TEXTURE2D(_Normal_Map, sampler_Normal_Map, input.uv.yx * 2.31 - flow)).yx;
                half2 slope = (a + b * .48h) * _Normal_Strength;
                if (_RAV_MapVeryHigh > .5)
                {
                    half2 ripple = UnpackNormal(SAMPLE_TEXTURE2D(_Normal_Map, sampler_Normal_Map,
                        input.uv * 5.13 - flow.yx * 2.4)).xy;
                    slope += ripple * _Normal_Strength * .26h * (1 - smoothstep(16, 68, eyeDepth));
                }
                half3 normal = normalize(half3(slope.x, 1, slope.y));
                float2 refracted = uv + slope * min(.08, depth * .08);
                if (SceneDepth(refracted) < eyeDepth) refracted = uv;
                half3 bed = SampleSceneColor(refracted);
                half3 body = lerp(_Shallow_Water_Color.rgb, _Deep_Water_Color.rgb, saturate(depth * .45));
                Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half illumination = .42h + .58h * sun.shadowAttenuation;
                half3 water = lerp(body * illumination, bed, exp2(-depth * half3(1.24,.83,.85)));

                float3 ray = reflect(-toEye, normal);
                ray.y = max(ray.y, .01);
                float sn, cs;
                sincos(radians(_SkyRotation),sn,cs);
                float3 skyRay = float3(cs*ray.x+sn*ray.z, ray.y, -sn*ray.x+cs*ray.z);
                half3 sky = SAMPLE_TEXTURECUBE_LOD(_Sky,sampler_Sky,skyRay,3).rgb * _Exposure;
                sky = MapDaylight(sky, skyRay.y);
                sky = sky / (.9h + sky) * half3(.54h,.69h,.8h);
                half3 reflection = ReflectedBank(input.positionWS, ray, sky);
                half fresnel = .04h + .72h * pow(1 - saturate(dot(toEye, normal)), 4);
                half3 color = lerp(water, reflection, fresnel);
                half glint = pow(saturate(dot(ray,sun.direction)), 540);
                color += sun.color * sun.shadowAttenuation * glint * 2.4h;
                return half4(MixFog(color, input.fog), saturate(depth * 5));
            }
            ENDHLSL
        }
    }
}

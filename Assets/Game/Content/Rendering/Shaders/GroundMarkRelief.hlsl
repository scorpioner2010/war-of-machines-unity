#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

TEXTURE2D(_MainTex);
SAMPLER(sampler_MainTex);
TEXTURE2D(_SoleMap);
SAMPLER(sampler_SoleMap);
TEXTURE2D(_BumpMap);
SAMPLER(sampler_BumpMap);
CBUFFER_START(UnityPerMaterial)
    float4 _MainTex_ST;
    half4 _Color;
    float _Pressure;
    float _Depth;
CBUFFER_END

struct MarkVaryings
{
    float4 positionCS : SV_POSITION;
    float3 world : TEXCOORD0;
    float2 uv : TEXCOORD1;
    half fade : TEXCOORD2;
};

MarkVaryings GroundMarkVert(float3 positionOS : POSITION, float2 uv : TEXCOORD0, float2 timing : TEXCOORD1)
{
    MarkVaryings o;
    o.world = TransformObjectToWorld(positionOS);
    o.positionCS = TransformWorldToHClip(o.world);
    o.uv = TRANSFORM_TEX(uv, _MainTex);
    // UV1 stores birth time and lifetime. Static trails can fade without a CPU mesh upload.
    o.fade = (1.0 - smoothstep(0.0, timing.y, _Time.y - timing.x)) * _Color.a;
    return o;
}

// Sample wear in world space so the same sole never repeats the same broken edge.
float SoilGrain(float2 p)
{
    float2 cell = floor(p);
    float2 t = frac(p);
    t = t * t * (3.0 - 2.0 * t);
    float4 h = frac((cell.x + float4(0,1,0,1)) * .1031 + (cell.y + float4(0,0,1,1)) * .1679);
    h = frac(h * (h + 19.19) * (h + 4.23));
    return lerp(lerp(h.x, h.y, t.x), lerp(h.z, h.w, t.x), t.y) - .5;
}

half4 GroundMarkFrag(MarkVaryings i) : SV_Target
{
    float3 dx = ddx(i.world);
    float3 dy = ddy(i.world);
    float detail = 1.0 - smoothstep(.015, .075, max(length(dx), length(dy)));
    float grain = SoilGrain(i.world.xz * 9.7) + detail * .6 * SoilGrain(i.world.xz * 38.0);
    float wear = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a;
    float2 sole = SAMPLE_TEXTURE2D(_SoleMap, sampler_SoleMap, i.uv).rg;
    float3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv));

    // WalkerFootMarkBaker encodes height derivatives for a 1 m square at 2 cm depth.
    // Convert back to world slopes using the rotated, per-robot sole dimensions.
    float2 gradient = -normalTS.xy / max(normalTS.z, .1) * (_Depth / .02);
    float dhx = dot(gradient, ddx(i.uv));
    float dhy = dot(gradient, ddy(i.uv));
    float3 area = cross(dx, dy);
    float3 up = area * (area.y < 0 ? -1 : 1) * rsqrt(max(dot(area, area), 1e-20));
    float3 slope = dhx * cross(dy, up) + dhy * cross(up, dx);
    slope *= sign(area.y) / max(abs(dot(area, up)), 1e-10);

    float3 sun = _MainLightPosition.xyz;
    float light = saturate(dot(SafeNormalize(up - slope), sun)) - saturate(dot(up, sun));
    float compact = sole.r * _Pressure * (.88 + .12 * wear + grain * .48);
    float3 shade = float3(.89, .98, 1.06) * compact;
    float relief = light * detail * 2.1 * saturate(20.0 * (sole.r + sole.g)) + sole.g * .24;
    // Neutral multiplier outside the print and at the end of its lifetime.
    return half4(1.0 + i.fade * clamp(relief - shade, -1.45, .78) * _Color.rgb, 1);
}

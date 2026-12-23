#ifndef RAV_MAP_TERRAIN_VARIATION_INCLUDED
#define RAV_MAP_TERRAIN_VARIATION_INCLUDED
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
float4 _RAV_MapGrassGrid;
TEXTURE2D(_RAV_GroundShade);
SAMPLER(sampler_RAV_GroundShade);
float4 _RAV_ShadeBounds;
float _RAV_MapVeryHigh;
float RAV_TerrainHash(float2 p)
{
    return frac(52.9829189 * frac(dot(p, float2(0.06711056,0.00583715))));
}
float RAV_TerrainNoise(float2 p)
{
    float2 i=floor(p), f=frac(p);
    f=f*f*(3-2*f);
    return lerp(lerp(RAV_TerrainHash(i),RAV_TerrainHash(i+float2(1,0)),f.x),
                lerp(RAV_TerrainHash(i+float2(0,1)),RAV_TerrainHash(i+1),f.x),f.y);
}
half4 RAV_TerrainPBR(InputData data, half3 albedo, half metallic, half3 specular, half smoothness, half occlusion, half3 emission, half alpha)
{
    float2 local = data.positionWS.xz - _RAV_MapGrassGrid.xy;
    float2 uv = (local - _RAV_ShadeBounds.xy) * _RAV_ShadeBounds.zw;
    half2 shade = SAMPLE_TEXTURE2D(_RAV_GroundShade, sampler_RAV_GroundShade, uv).rg;
    half meadow = RAV_TerrainNoise(local * .033);
    half flecks = RAV_TerrainNoise(local * .42);
    half broad = RAV_TerrainNoise(local * .0085);
    half cover = smoothstep(.015, .26, (albedo.g - albedo.b) / max(albedo.g, .04h));
    half lush = smoothstep(.17, .79, meadow * .8h + flecks * .2h);
    half3 grassTint = lerp(half3(.935,.96,.86), half3(.64,.89,.985), lush);
    half3 tint = lerp(half3(.92,.96,1.02), grassTint, cover);
    tint *= .82h + broad * .29h + (flecks - .5h) * .12h;
    // Dry soil below the canopy, then extend the tree shadows into the distance.
    tint *= lerp(half3(1,1,1), half3(.49,.43,.47), shade.r);
    float range = distance(data.positionWS, _WorldSpaceCameraPos);
    half farWeight = smoothstep(143, 183, range - 60 * _RAV_MapVeryHigh);
    if (_RAV_MapVeryHigh > .5)
    {
        // Derive a small surface gradient from the soil, fading before subpixel frequencies.
        float2 footprint = fwidth(local);
        half detail = (1 - smoothstep(.022, .095, max(footprint.x, footprint.y))) * (1 - cover * .6h);
        float grit = RAV_TerrainNoise(local * 8.4 + flecks * .38);
        float height = grit * .016 + RAV_TerrainNoise(local * 3.1) * .026;
        float3 dx = ddx(data.positionWS), dy = ddy(data.positionWS);
        float3 u = cross(dy, data.normalWS), v = cross(data.normalWS, dx);
        float det = dot(dx, u);
        float3 gradient = (u * ddx(height) + v * ddy(height)) * sign(det) / max(abs(det), 1e-7);
        data.normalWS = normalize(data.normalWS - gradient * detail);
        tint *= 1 + detail * (grit - .5) * .32;
        smoothness += detail * (.09h - .12h * grit);
    }
    tint *= 1 - shade.g * farWeight * half3(.56,.51,.40);
    return UniversalFragmentPBR(data, albedo * tint, metallic, specular,
        min(smoothness, .34h), occlusion, emission, alpha);
}
#define UniversalFragmentPBR RAV_TerrainPBR
#endif

#ifndef RAV_TERRAIN_GRASS_INTERACTION_INCLUDED
#define RAV_TERRAIN_GRASS_INTERACTION_INCLUDED

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/SpaceTransforms.hlsl"

#define RAV_TERRAIN_GRASS_MAX_INTERACTIONS 32

float4 _RAV_GrassInteractionPoints[RAV_TERRAIN_GRASS_MAX_INTERACTIONS];
float4 _RAV_GrassInteractionData[RAV_TERRAIN_GRASS_MAX_INTERACTIONS];
float _RAV_GrassInteractionCount;
float _RAV_GrassInteractionBendDistance;
float _RAV_GrassInteractionBendStrength;
float _RAV_GrassInteractionFlattenAmount;
float _RAV_GrassInteractionGrassHeight;
float _RAV_GrassVariantMode;

TEXTURE2D(_RAV_RT_Field);
SAMPLER(sampler_RAV_RT_Field);
float4 _RAV_RT_Bounds;

TEXTURE2D(_RAV_CS_Field);
SAMPLER(sampler_RAV_CS_Field);
float4 _RAV_CS_Bounds;

TEXTURE2D(_RAV_CPU_Field);
SAMPLER(sampler_RAV_CPU_Field);
float4 _RAV_CPU_Bounds;

StructuredBuffer<int> _RAV_MapGrassPages;
StructuredBuffer<float2> _RAV_MapGrassField;
float4 _RAV_MapGrassGrid;
float2 _RAV_MapGrassRamp;
float _RAV_MapGrassFieldEnabled;
float4 _RAV_MapGrassDarkening;
float _RAV_MapGrassRange;
float _RAV_MapVeryHigh;
float4 _RAV_MapGrassFade;
float4 _RAV_CS_Darkening;
float _RAV_MapGrassResolution;

struct RAV_GrassStructuredZone
{
    float4 worldToLocalRow0;
    float4 worldToLocalRow1;
    float4 worldToLocalRow2;
    float4 worldToLocalRow3;
    float4 boxLocalCenterPlaneY;
    float4 boxLocalHalfExtents;
    float4 directionPressure;
};

StructuredBuffer<RAV_GrassStructuredZone> _RAV_SB_Zones;
float _RAV_SB_Count;

float3 RAV_NormalizeDirection(float3 direction)
{
    direction.y = 0.0f;
    float lengthSquared = dot(direction, direction);
    return lengthSquared > 0.0001f
        ? direction * rsqrt(lengthSquared)
        : float3(0.0f, 0.0f, 1.0f);
}

float RAV_BoxInfluence(float3 worldPosition, RAV_GrassStructuredZone zone)
{
    float3 contactPosition = float3(worldPosition.x, zone.boxLocalCenterPlaneY.w, worldPosition.z);
    float3 localPosition = float3(
        dot(float4(contactPosition, 1.0f), zone.worldToLocalRow0),
        dot(float4(contactPosition, 1.0f), zone.worldToLocalRow1),
        dot(float4(contactPosition, 1.0f), zone.worldToLocalRow2));
    float3 localDelta = abs(localPosition - zone.boxLocalCenterPlaneY.xyz);
    return localDelta.x <= zone.boxLocalHalfExtents.x
        && localDelta.z <= zone.boxLocalHalfExtents.z
        ? 1.0f
        : 0.0f;
}

float3 RAV_ReadField(TEXTURE2D_PARAM(fieldTexture, fieldSampler), float4 bounds, float3 worldPosition, out float pressure)
{
    float2 uv = (worldPosition.xz - bounds.xy) / max(bounds.zw, float2(0.001f, 0.001f));
    float4 field = SAMPLE_TEXTURE2D_LOD(fieldTexture, fieldSampler, saturate(uv), 0.0f);
    pressure = saturate(field.r);
    return RAV_NormalizeDirection(float3(field.g * 2.0f - 1.0f, 0.0f, field.b * 2.0f - 1.0f));
}

float3 RAV_ReadMapField(float3 worldPosition, out float pressure)
{
    pressure = 0;
    float2 metres = worldPosition.xz - _RAV_MapGrassGrid.xy;
    int2 page = (int2)floor(metres / 8.0);
    int side = (int)_RAV_MapGrassGrid.z;
    if (any(page < 0) || any(page >= side))
        return 0;

    int slot = _RAV_MapGrassPages[page.y * side + page.x] - 1;
    if (slot < 0)
        return 0;

    int resolution = (int)_RAV_MapGrassResolution;
    int2 cell = (int2)floor(metres * (resolution / 8.0)) - page * resolution;
    float2 state = _RAV_MapGrassField[(slot * resolution + cell.y) * resolution + cell.x];
    float remaining = state.x - _RAV_MapGrassGrid.w;
    float peak = _RAV_MapGrassRamp.x;
    pressure = saturate(min(remaining, peak - max(0.0, remaining - peak) * _RAV_MapGrassRamp.y));
    return float3(cos(state.y), 0, sin(state.y));
}

float3 RAV_ReadVariantInteraction(float3 worldPosition, out float pressure)
{
    pressure = 0.0f;
    int mode = (int)round(_RAV_GrassVariantMode);
    if (mode == 1)
    {
        return RAV_ReadField(TEXTURE2D_ARGS(_RAV_RT_Field, sampler_RAV_RT_Field), _RAV_RT_Bounds, worldPosition, pressure);
    }

    if (mode == 2)
    {
        return RAV_ReadField(TEXTURE2D_ARGS(_RAV_CS_Field, sampler_RAV_CS_Field), _RAV_CS_Bounds, worldPosition, pressure);
    }

    if (mode == 4)
    {
        return RAV_ReadField(TEXTURE2D_ARGS(_RAV_CPU_Field, sampler_RAV_CPU_Field), _RAV_CPU_Bounds, worldPosition, pressure);
    }

    if (mode == 3)
    {
        int zoneCount = min((int)_RAV_SB_Count, RAV_TERRAIN_GRASS_MAX_INTERACTIONS);
        float3 totalDirection = 0.0f;
        float strongestPressure = 0.0f;
        for (int zoneIndex = 0; zoneIndex < RAV_TERRAIN_GRASS_MAX_INTERACTIONS; zoneIndex++)
        {
            if (zoneIndex >= zoneCount)
            {
                break;
            }

            RAV_GrassStructuredZone zone = _RAV_SB_Zones[zoneIndex];
            float influence = RAV_BoxInfluence(worldPosition, zone);
            float zonePressure = saturate(zone.directionPressure.w * influence);
            strongestPressure = max(strongestPressure, zonePressure);
            totalDirection += RAV_NormalizeDirection(zone.directionPressure.xyz) * zonePressure;
        }

        pressure = strongestPressure;
        return RAV_NormalizeDirection(totalDirection);
    }

    return float3(0.0f, 0.0f, 1.0f);
}

void RAV_ApplyTerrainGrassInteraction_float(
    float3 basePositionOS,
    float3 finalPositionOS,
    out float3 outputPositionOS,
    out float colorMultiplier)
{
    float3 worldPosition = TransformObjectToWorld(basePositionOS);
    float3 finalWorldPosition = TransformObjectToWorld(finalPositionOS);
    float3 totalWorldOffset = 0.0f;
    float totalFlattenInfluence = 0.0f;
    bool useMapField = _RAV_MapGrassFieldEnabled > 0.5f;
    float grassHeight = useMapField ? 1.9f : max(_RAV_GrassInteractionGrassHeight, 0.001f);
    float vertexHeight = saturate(basePositionOS.y / grassHeight);
    int variantMode = (int)round(_RAV_GrassVariantMode);
    colorMultiplier = 1.0f;
    if (useMapField)
    {
        // Sample once per instance position so a blade crossing a cell boundary
        // cannot have its tip flattened while its neighbours on the same card stand.
        float3 root = TransformObjectToWorld(float3(0, 0, 0));
        float3 mapDirection = RAV_ReadMapField(root, totalFlattenInfluence);
        totalWorldOffset = mapDirection * totalFlattenInfluence * 0.85f;
    }
    else if (variantMode >= 1 && variantMode <= 4)
    {
        float variantPressure;
        float3 variantDirection = RAV_ReadVariantInteraction(worldPosition, variantPressure);
        totalFlattenInfluence = variantPressure;
        totalWorldOffset = variantDirection * variantPressure * max(_RAV_GrassInteractionBendStrength, 0.0f);
    }

    int interactionCount = min((int)_RAV_GrassInteractionCount, RAV_TERRAIN_GRASS_MAX_INTERACTIONS);

    for (int interactionIndex = 0; interactionIndex < RAV_TERRAIN_GRASS_MAX_INTERACTIONS; interactionIndex++)
    {
        if (useMapField || (variantMode >= 1 && variantMode <= 4))
        {
            break;
        }

        if (interactionIndex >= interactionCount)
        {
            break;
        }

        float4 interactionPoint = _RAV_GrassInteractionPoints[interactionIndex];
        float4 interactionData = _RAV_GrassInteractionData[interactionIndex];
        float3 horizontalOffset = worldPosition - interactionPoint.xyz;
        horizontalOffset.y = 0.0f;
        float radius = max(interactionPoint.w, 0.001f);
        float influence = length(horizontalOffset) <= radius ? 1.0f : 0.0f;
        totalFlattenInfluence = max(totalFlattenInfluence, interactionData.w * influence);

        float3 bendDirection = interactionData.xyz;
        bendDirection.y = 0.0f;
        float directionLength = length(bendDirection);
        bendDirection = directionLength > 0.001f ? bendDirection / directionLength : float3(0.0f, 0.0f, 1.0f);
        totalWorldOffset += bendDirection * (interactionData.w * influence * max(_RAV_GrassInteractionBendStrength, 0.0f));
    }

    float flattenStrength = useMapField ? 0.95f : saturate(max(_RAV_GrassInteractionFlattenAmount, 0.0f));
    float flattenAmount = saturate(totalFlattenInfluence) * flattenStrength;
    float maximumBend = (useMapField ? 0.95f : min(max(_RAV_GrassInteractionBendDistance, 0.0f), grassHeight)) * vertexHeight * flattenAmount;
    float offsetLength = length(totalWorldOffset);
    if (offsetLength > maximumBend && offsetLength > 0.001f)
    {
        totalWorldOffset *= maximumBend / offsetLength;
    }

    float3 deformedPositionOS = TransformWorldToObject(finalWorldPosition + totalWorldOffset);
    deformedPositionOS.y = lerp(finalPositionOS.y, basePositionOS.y * (1.0f - flattenAmount), flattenAmount);
    // Reuse the deformation sample. The default curve needs only a linear multiply.
    if (useMapField || variantMode == 2)
    {
        float2 settings = useMapField ? _RAV_MapGrassDarkening.xy : _RAV_CS_Darkening.xy;
        float weight = saturate(totalFlattenInfluence);
        if (settings.y != 1.0f && weight > 0.0f)
            weight = pow(weight, max(settings.y, 0.25f));
        colorMultiplier = 1.0f - saturate(settings.x) * weight;
    }
    // Fade each clump around its own pivot before Terrain discards the patch.
    // Stable offsets prevent a moving ring of equally short grass.
    if (useMapField && _RAV_MapGrassRange > 0.0)
    {
        float3 pivot = TransformObjectToWorld(float3(0, 0, 0));
        float2 cell = floor((pivot.xz - _RAV_MapGrassGrid.xy) * 8.0);
        float jitter = frac(52.9829189 * frac(dot(cell, float2(0.06711056, 0.00583715))));
        float range = distance(pivot, _WorldSpaceCameraPos) / _RAV_MapGrassRange;
        float4 bands = _RAV_MapGrassFade.w > 0 ? _RAV_MapGrassFade : float4(0.48, 0.64, 0.87, 0.96);
        float fade = smoothstep(lerp(bands.x, bands.y, jitter), lerp(bands.z, bands.w, jitter), range);
        deformedPositionOS *= 1.0 - fade;
        // Stable, map-relative variation. Keep the existing pressure multiplier and wind.
        if (_RAV_MapVeryHigh > .5)
        {
            float2 local = pivot.xz - _RAV_MapGrassGrid.xy;
            float patchLight = sin(dot(local, float2(.29, .14))) * sin(dot(local, float2(-.12, .37)));
            float canopy = .76 + .26 * smoothstep(.04, .57, vertexHeight);
            colorMultiplier *= canopy * (.95 + patchLight * .095 + (jitter - .5) * .07);
        }
    }
    outputPositionOS = deformedPositionOS;
}

#endif

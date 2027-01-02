#ifndef RAV_MAP_HORIZON
#define RAV_MAP_HORIZON
// Match the air at the terrain silhouette. Keep the upper cloud detail.
half3 MapDaylight(half3 sky, float elevation)
{
    half haze = 1 - smoothstep(-.045, .23, elevation);
    half3 air = half3(.32, .46, .61);
    half luminance = dot(sky, half3(.2126,.7152,.0722));
    half3 daylight = lerp(sky, luminance.xxx, .18h);
    return lerp(daylight, air, haze * .88h);
}
#endif

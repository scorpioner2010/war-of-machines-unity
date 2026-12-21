#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

TEXTURE2D(_MainTex);
SAMPLER(sampler_MainTex);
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

// Sample wear in world space so the same link never repeats the same broken edge.
float SoilGrain(float2 p)
{
    float2 cell = floor(p);
    float2 t = frac(p);
    t = t * t * (3.0 - 2.0 * t);
    float4 h = frac((cell.x + float4(0,1,0,1)) * .1031 + (cell.y + float4(0,0,1,1)) * .1679);
    h = frac(h * (h + 19.19) * (h + 4.23));
    return lerp(lerp(h.x, h.y, t.x), lerp(h.z, h.w, t.x), t.y) - .5;
}

// Signed distance to a steel pad with clipped corners.
float Pad(float2 p, float2 extent, float bevel)
{
    float2 d = abs(p) - extent;
    return max(max(d.x, d.y), (d.x + d.y + bevel) * .7071);
}

half4 GroundMarkFrag(MarkVaryings i) : SV_Target
{
    float2 dx = ddx(i.world.xz);
    float2 dy = ddy(i.world.xz);
    float pixel = max(length(dx), length(dy));
    float detail = 1.0 - smoothstep(.018, .09, pixel);
    float grain = SoilGrain(i.world.xz * 9.7) + detail * .6 * SoilGrain(i.world.xz * 38.0);
    float wear = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a;
    float2 p = i.uv * 2.0 - 1.0;
    float edge, groove, envelope;
    #if defined(WALKER_SOLE)
        // Four load-bearing toes, split tread blocks and a recessed central plate.
        float2 q = abs(p);
        float toe = Pad(q - float2(0, .65), float2(.32, .25), .105);
        float wing = Pad(q - float2(.62, 0), float2(.28, .21), .09);
        float hub = Pad(p, float2(.38, .35), .16);
        float slots = max(.038 - abs(q.y - .64 + q.x * .23), .035 - abs(q.x - .62));
        edge = min(min(toe, wing), hub);
        groove = min(max(toe, .035 - abs(q.y - .64 + q.x * .23)),
                     min(max(wing, slots), max(hub, .14 - length(p))));
        envelope = 1.0 - smoothstep(.88, 1.0, max(q.x, q.y));
    #else
        // U is accumulated travel for this side, V is the transverse coordinate.
        float y = abs(p.y);
        float x = frac(i.uv.x + y * .155) * 2.0 - 1.0;
        float pad = Pad(float2(x, y - .32), float2(.68, .28), .13);
        float lug = Pad(float2(x, y - .785), float2(.83, .11), .07);
        float cleat = abs(x + .17) - .145;
        groove = min(max(pad, -cleat), lug);
        edge = y - .87;
        envelope = 1.0 - smoothstep(.84, 1.0, y);
    #endif
    float aa = min(.21, .034 + pixel * 2.2);
    edge += grain * .115;
    groove += grain * .064;
    float bed = 1.0 - smoothstep(-aa, aa + .08, edge);
    float block = 1.0 - smoothstep(-aa, aa, groove);
    float bank = smoothstep(-.055, .026, edge) * (1.0 - smoothstep(.026, .115, edge));
    float compaction = (.30 * bed + .70 * block) * (.92 + .15 * wear + grain * .39);
    float height = _Depth * (bank * .29 - compaction);

    // Recover the sun-facing slope from the height gradient in metres, independent of UV orientation.
    float det = dx.x * dy.y - dx.y * dy.x;
    float2 slope = (ddx(height) * float2(dy.y, -dy.x) + ddy(height) * float2(-dx.y, dx.x))
                   * sign(det) / max(abs(det), 1e-9);
    float relief = clamp(-dot(slope, _MainLightPosition.xz), -.62, .78) * detail;
    float press = saturate(i.fade * _Pressure) * envelope;
    float3 shade = float3(.89, .98, 1.06) * compaction;
    // Multiply the lit surface, preserving its texture, shadows and local colour.
    return half4(max(.19, 1.0 + press * (relief + bank * .15 - shade) * _Color.rgb), 1);
}

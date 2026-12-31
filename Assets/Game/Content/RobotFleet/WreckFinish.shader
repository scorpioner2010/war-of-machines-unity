Shader "RAV/WreckFinish"
{
 Properties
 {
  _BaseMap("Armor",2D)="white"{}
  _BaseColor("Tint",Color)=(1,1,1,1)
  _BumpMap("Relief",2D)="bump"{}
  _BumpScale("Normal strength",Float)=1
  _MetallicGlossMap("Surface",2D)="white"{}
  _Metallic("Metal",Float)=0
  _Smoothness("Smoothness",Float)=0.4
  _OcclusionMap("AO",2D)="white"{}
  _OcclusionStrength("Occlusion",Float)=1
  _AshMap("Burned steel",2D)="gray"{}
  _ScorchMap("Scorch, cracks, grit",2D)="white"{}
  _Burn("Burn",Range(0,1))=0
  [HideInInspector] _Cull("Cull",Float)=2
  [HideInInspector] _Cutoff("Cutoff",Float)=0.5
  [HideInInspector] _ZWrite("Write depth",Float)=1
  [HideInInspector] _Surface("Surface",Float)=0
  [HideInInspector] _AlphaToMask("Coverage",Float)=0
 }
 SubShader
 {
  Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
  Pass
  {
   Name "ForwardLit"
   Tags {"LightMode"="UniversalForwardOnly"}
   Cull [_Cull]
   HLSLPROGRAM
   #pragma target 3.5
   #pragma vertex LitPassVertex
   #pragma fragment LitPassFragment
   #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
   #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
   #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
   #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
   #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
   #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
   #pragma multi_compile_fog
   #define _NORMALMAP 1
   #define _OCCLUSIONMAP 1
   #define _METALLICSPECGLOSSMAP 1
   #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
   TEXTURE2D(_AshMap);
   TEXTURE2D(_ScorchMap);
   half _Burn;
   void WreckSurface(float2 uv, out SurfaceData s)
   {
     InitializeStandardLitSurfaceData(uv,s);
     float2 tile = uv * 4.0;
     half3 m = SAMPLE_TEXTURE2D(_ScorchMap,sampler_BaseMap,tile).rgb;
     half3 ash = SAMPLE_TEXTURE2D(_AshMap,sampler_BaseMap,tile).rgb;
     half front = _Burn * 1.55h - .25h - m.r;
     half charred = smoothstep(-.24h,.24h,front);
     half lightness = dot(s.albedo,half3(.24h,.68h,.08h));
     half3 burned = ash * (.52h + sqrt(lightness)) + .075h * s.albedo;
     s.albedo = lerp(s.albedo,burned,charred);
     s.metallic = lerp(s.metallic,s.metallic * .38h,charred);
     s.smoothness = lerp(s.smoothness,.09h + m.b*.17h,charred);
     half hot = saturate(1.0h-abs(front)*4.0h);
     s.emission += half3(1.0h,.135h,.012h)*hot*hot*(.045h+m.g*2.4h);
   }
   #define InitializeStandardLitSurfaceData WreckSurface
   #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
   ENDHLSL
  }
  UsePass "Universal Render Pipeline/Lit/ShadowCaster"
  UsePass "Universal Render Pipeline/Lit/DepthOnly"
  UsePass "Universal Render Pipeline/Lit/DepthNormals"
 }
}

Shader "RAV/WreckFlame"
{
 Properties { _MainTex("Flow noise",2D)="gray"{} }
 SubShader
 {
  Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+5" "RenderType"="Transparent" }
  Pass
  {
   ZWrite Off Cull Off Blend One OneMinusSrcAlpha
   HLSLPROGRAM
   #pragma vertex Vert
   #pragma fragment Frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
   struct V {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;half4 color:COLOR;};
   V Vert(float3 pos:POSITION,float2 uv:TEXCOORD0,half4 color:COLOR)
   {
     V o; o.pos=TransformObjectToHClip(pos);o.uv=uv;o.color=color;return o;
   }
   half4 Frag(V i):SV_Target
   {
     float2 uv=i.uv;
     float t=_Time.y+i.color.r*7.13;
     half3 n=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,uv*float2(.83,.47)+float2(.08,-.54)*t).rgb;
     float h=uv.y;
     float x=2*uv.x-1+(n.r-.5)*(.55+h);
     half3 fine=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,float2(.46*x,.36*h)+float2(-.12,-.77)*t).rgb;
     float d=1.07-abs(x)*1.42-h*1.04+(n.r-.5)*.83+(fine.r-.5)*.92+(fine.b-.5)*.24;
     float mask=smoothstep(.04,.31,d)*smoothstep(.0,.24,h)*(1-smoothstep(.68,.98,h));
     mask*=smoothstep(.0,.12,min(uv.x,1-uv.x));
     half3 flame=lerp(half3(.64,.024,.003),half3(2.5,.39,.012),smoothstep(.1,.54,d));
     flame=lerp(flame,half3(3.7,1.62,.22),smoothstep(.52,.94,d));
     half a=mask*i.color.a;
     return half4(flame*a,.83*a);
   }
   ENDHLSL
  }
 }
}

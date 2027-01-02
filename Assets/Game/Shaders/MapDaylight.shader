Shader "RAV/Map/Daylight"
{
    Properties
    {
        [NoScaleOffset] _Tex ("Sky", Cube) = "" {}
        _Rotation ("Rotation", Range(0,360)) = 244
        _Exposure ("Exposure", Range(0,4)) = 1
        _Tint ("Tint", Color) = (.5,.5,.5,1)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "MapHorizon.hlsl"
            samplerCUBE _Tex;
            half4 _Tex_HDR, _Tint;
            float _Rotation, _Exposure;
            struct Varyings { float4 pos : SV_POSITION; float3 ray : TEXCOORD0; };
            Varyings vert(float4 vertex : POSITION)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(vertex);
                float s,c;
                sincos(radians(_Rotation),s,c);
                o.ray = float3(c*vertex.x+s*vertex.z,vertex.y,-s*vertex.x+c*vertex.z);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half3 sky = DecodeHDR(texCUBE(_Tex,i.ray), _Tex_HDR);
                sky *= _Tint.rgb * unity_ColorSpaceDouble.rgb * _Exposure;
                return half4(MapDaylight(sky,normalize(i.ray).y),1);
            }
            ENDCG
        }
    }
}

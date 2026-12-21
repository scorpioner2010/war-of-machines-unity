Shader "RAV/Tracked Track Marks"
{
    Properties
    {
        _MainTex ("Mark Texture", 2D) = "white" {}
        _Color ("Color", Color) = (1, 1, 1, 1)
        _Pressure ("Soil compression", Range(0, 2)) = 1.28
        _Depth ("Imprint depth (m)", Range(0, 0.05)) = 0.035
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Off
            ZWrite Off
            ColorMask RGB
            Blend DstColor Zero
            HLSLPROGRAM
            #pragma vertex GroundMarkVert
            #pragma fragment GroundMarkFrag
            #pragma target 3.0
            #include "GroundMarkRelief.hlsl"
            ENDHLSL
        }
    }
}

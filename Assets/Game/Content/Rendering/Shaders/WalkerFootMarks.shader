Shader "RAV/Walker Foot Marks"
{
    Properties
    {
        _MainTex ("Footprint Texture", 2D) = "white" {}
        _Color ("Color", Color) = (1, 1, 1, 1)
        _Pressure ("Soil compression", Range(0, 2)) = 1.42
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
            #define WALKER_SOLE
            #include "GroundMarkRelief.hlsl"
            ENDHLSL
        }
    }
}

Shader "RAV/Walker Foot Marks"
{
    Properties
    {
        _MainTex ("Footprint Texture", 2D) = "white" {}
        [NoScaleOffset] _SoleMap ("Pressure (R) and rim (G)", 2D) = "black" {}
        [Normal] [NoScaleOffset] _BumpMap ("Sole normal", 2D) = "bump" {}
        _Color ("Color", Color) = (1, 1, 1, 1)
        _Pressure ("Soil compression", Range(0, 2)) = 1.04
        _Depth ("Imprint depth (m)", Range(0, 0.05)) = 0.045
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

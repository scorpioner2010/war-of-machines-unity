Shader "RAV/Tracked Track Marks"
{
    Properties
    {
        _MainTex ("Mark Texture", 2D) = "white" {}
        _Color ("Color", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha

            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 2.0

            #include "UnityCG.cginc"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 timing : TEXCOORD1;
                float2 texcoord : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                fixed4 color : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            sampler2D _MainTex;
            fixed4 _Color;
            float4 _MainTex_ST;

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = UnityObjectToClipPos(input.positionOS);
                output.texcoord = TRANSFORM_TEX(input.texcoord, _MainTex);
                // UV1 holds birth time and lifetime. Match EvaluateFadeAlpha without per-frame uploads.
                float age = max(0.0, _Time.y - input.timing.x);
                output.color = _Color;
                output.color.a *= 1.0 - smoothstep(0.0, input.timing.y, age);
                return output;
            }

            fixed4 Frag(Varyings input) : SV_Target
            {
                fixed4 sampledMark = tex2D(_MainTex, input.texcoord);
                float edgeDistance = 1.0 - abs(input.texcoord.y * 2.0 - 1.0);
                float edgeFade = smoothstep(0.0, 0.2, edgeDistance);
                sampledMark.a *= input.color.a * edgeFade;
                return sampledMark;
            }
            ENDCG
        }
    }
}

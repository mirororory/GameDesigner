Shader "Hidden/BladeLab/WorkbenchRotationBall"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
    }
    SubShader
    {
        Pass
        {
            ZTest LEqual
            ZWrite On
            Cull Back

            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"

            fixed4 _Color;

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 normal : TEXCOORD0;
            };

            Varyings Vert(appdata_base input)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(input.vertex);
                output.normal = mul((float3x3)UNITY_MATRIX_IT_MV, input.normal);
                return output;
            }

            fixed4 Frag(Varyings input) : SV_Target
            {
                float3 normal = normalize(input.normal);
                const float3 view = float3(0, 0, 1);
                float3 light = normalize(float3(-.45, .6, .72));
                float3 halfway = normalize(light + view);
                float diffuse = saturate(dot(normal, light));
                float sparkle = pow(saturate(dot(normal, halfway)), 48);
                float sheen = pow(saturate(dot(normal, halfway)), 9);
                float rim = pow(1 - saturate(dot(normal, view)), 3);
                float3 color = _Color.rgb * (.64 + .53 * diffuse) + .85 * sparkle + .17 * sheen + .11 * rim;
                return fixed4(saturate(color), 1);
            }
            ENDCG
        }
    }
    Fallback Off
}

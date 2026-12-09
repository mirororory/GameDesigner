Shader "BladeLab/MotionTrace"
{
    SubShader
    {
        Tags { "Queue"="Transparent+8" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct Varyings
            {
                float4 position : SV_POSITION;
                fixed4 tint : COLOR;
            };

            Varyings vert(float4 vertex : POSITION, fixed4 tint : COLOR)
            {
                Varyings sample;
                sample.position = UnityObjectToClipPos(vertex);
                sample.tint = tint;
                return sample;
            }

            fixed4 frag(Varyings sample) : SV_Target { return sample.tint; }
            ENDCG
        }
    }
}

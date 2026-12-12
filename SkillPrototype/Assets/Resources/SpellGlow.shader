Shader "Blade Lab/Spell Glow"
{
    Properties { _Color ("Energy", Color) = (1,0.18,0.02,1) }
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" }
        Cull Off ZWrite Off Blend One One
        Pass
        {
            CGPROGRAM
            #pragma vertex vertex
            #pragma fragment fragment
            #include "UnityCG.cginc"
            struct Vertex { float4 position : POSITION; float2 uv : TEXCOORD0; };
            struct Pixel { float4 position : SV_POSITION; float2 uv : TEXCOORD0; };
            float4 _Color;
            Pixel vertex(Vertex v)
            {
                Pixel o;
                o.uv = v.uv * 2 - 1;
                float3 center = UnityObjectToViewPos(float3(0,0,0));
                float size = length(mul((float3x3)unity_ObjectToWorld,float3(1,0,0)));
                center.xy += o.uv * size;
                o.position = mul(UNITY_MATRIX_P, float4(center,1));
                return o;
            }
            half4 fragment(Pixel p) : SV_Target
            {
                float r = length(p.uv);
                float a = atan2(p.uv.y,p.uv.x);
                float ripple = sin(9*a + 14*r - _Time.y*6) * sin(4*a - 19*r + _Time.y*3);
                float fringe = saturate(1-r*(2.1 + 0.5*ripple));
                float bloom = pow(saturate(1-r), 3);
                float hot = saturate(1-r*3.8);
                return half4(_Color.rgb*(bloom+fringe*.9) + float3(1,.82,.47)*hot*1.8,0);
            }
            ENDCG
        }
    }
}

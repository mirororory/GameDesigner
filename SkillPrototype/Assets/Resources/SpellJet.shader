Shader "Blade Lab/Spell Jet"
{
    Properties
    {
        _Color ("Energy", Color) = (1,.25,.01,.7)
        _Age ("Age", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off ZWrite Off Blend One One
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Varying { float4 position : SV_POSITION; float3 local : TEXCOORD0; };
            float4 _Color;
            float _Age;
            Varying vert(float4 v : POSITION)
            {
                Varying o;
                o.position = UnityObjectToClipPos(v);
                o.local = v.xyz;
                return o;
            }
            half4 frag(Varying p) : SV_Target
            {
                float h=saturate(p.local.y+.5);
                float a=atan2(p.local.z,p.local.x);
                float y=h*8-_Age*12;
                float waves=sin(a*13+sin(3*a+y)*1.3+y*.6)*.22+sin(a*9-y*.38)*.18+sin(a*27+y)*.10;
                float plume=saturate(.7+waves-h*.8);
                float light=plume*plume+.48*pow(1-h,4);
                float rim=saturate(1-abs(length(p.local.xz)-.46)*11);
                float3 tint=_Color.rgb+float3(1,.82,.44)*saturate(light-.48);
                return half4(tint*light*(.28+rim)*_Color.a*1.7,0);
            }
            ENDCG
        }
    }
}

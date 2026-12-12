Shader "Hidden/BladeLab/Player Silhouette"
{
    SubShader
    {
        CGINCLUDE
        #include "UnityCG.cginc"
        float4 body(float4 pos : POSITION) : SV_POSITION { return UnityObjectToClipPos(pos); }
        float4 outline(appdata_base v) : SV_POSITION
        {
            float4 p = UnityObjectToClipPos(v.vertex);
            float2 n = mul((float3x3)UNITY_MATRIX_V, UnityObjectToWorldNormal(v.normal)).xy;
            p.xy += n * (4.5 / _ScreenParams.xy) * p.w;
            return p;
        }
        half4 fill() : SV_Target { return half4(.04,.62,.82,.55); }
        half4 edge() : SV_Target { return half4(.015,.11,.17,.96); }
        ENDCG
        ZWrite Off
        // Mark visible skin first, so the far side of the body cannot reveal itself.
        Pass
        {
            ColorMask 0
            ZTest LEqual
            Stencil { Ref 1 WriteMask 1 Comp Always Pass Replace }
            CGPROGRAM
            #pragma vertex body
            #pragma fragment fill
            ENDCG
        }
        Pass
        {
            ZTest Greater
            Blend SrcAlpha OneMinusSrcAlpha
            Stencil { Ref 1 ReadMask 1 WriteMask 1 Comp NotEqual Pass Replace }
            CGPROGRAM
            #pragma vertex body
            #pragma fragment fill
            ENDCG
        }
        Pass
        {
            ZTest Greater
            Blend SrcAlpha OneMinusSrcAlpha
            Stencil { Ref 1 ReadMask 1 WriteMask 1 Comp NotEqual Pass Replace }
            CGPROGRAM
            #pragma vertex outline
            #pragma fragment edge
            ENDCG
        }
    }
}

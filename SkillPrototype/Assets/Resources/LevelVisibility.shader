Shader "BladeLab/Level Visibility"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _SurfaceCut ("Cutaway", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows exclude_path:deferred
        #pragma target 3.0
        #include "LevelVisibility.cginc"
        struct Input { float3 worldPos; float4 screenPos; float facing : VFACE; };
        fixed4 _Color;
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            applyVisibility(IN.worldPos, IN.screenPos.xy / IN.screenPos.w * _ScreenParams.xy);
            o.Albedo = _Color.rgb * (IN.facing > 0 ? 1 : .32);
            o.Smoothness = .5;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Standard"
}

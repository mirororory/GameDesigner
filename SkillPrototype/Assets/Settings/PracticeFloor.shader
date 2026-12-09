Shader "BladeLab/Practice Floor"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Lambert addshadow
        #pragma target 3.0
        struct Input { float3 worldPos; };

        float rule(float distanceToLine, float halfWidth)
        {
            float aa = max(fwidth(distanceToLine) * 0.72, 0.001);
            return 1.0 - smoothstep(halfWidth - aa, halfWidth + aa, abs(distanceToLine));
        }

        void surf(Input input, inout SurfaceOutput surface)
        {
            float2 p = input.worldPos.xz;
            float radius = length(p);
            float2 grid = abs(frac(p + 0.5) - 0.5);
            float lines = rule(min(grid.x, grid.y), 0.007);
            float crosshair = max(rule(grid.x, 0.013) * step(grid.y, 0.075),
                                  rule(grid.y, 0.013) * step(grid.x, 0.075));
            float falloff = 1.0 - smoothstep(4.3, 9.0, radius);
            float3 base = lerp(float3(.085,.13,.15), float3(.15,.235,.24), falloff);
            base += lines * float3(.025,.050,.052) + crosshair * float3(.023,.04,.041);
            float angle = atan2(p.y,p.x);
            float ticks = rule(sin(angle * 36) * radius / 36, 0.013);
            float tickBand = step(4.31,radius) * step(radius,4.44);
            float rim = max(rule(radius - 4.46,0.016), rule(radius - 4.30,0.008) * 0.60);
            float ring = saturate(rim + ticks * tickBand * 0.84);
            base = lerp(base,float3(.44,.47,.36),ring * .67);
            surface.Albedo = base;
            surface.Alpha = 1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}

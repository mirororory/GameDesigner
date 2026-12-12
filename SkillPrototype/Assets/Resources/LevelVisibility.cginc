#ifndef BLADE_VISIBILITY
#define BLADE_VISIBILITY
// World metres, orthographic projection. Keep in sync with OcclusionController.HiddenAt.
float _SightOn;
float4 _SightA, _SightB, _SightStep, _SightDirection;
float4 _SurfaceCut; // room fade, height of cut, local exemption, minimum step clearance

float sightDistance(float3 p, float3 a, float3 b, float radius)
{
    float3 d = _SightDirection.xyz;
    float3 segment = b-a;
    float3 axis = segment - d * dot(segment,d);
    float t = saturate(dot(p-a,axis) / max(.00001,dot(axis,axis)));
    float3 offset = p - (a + t*segment);
    float z = dot(offset,d);
    return z < -.015 ? length(offset - d*z) - radius : 10;
}

void applyVisibility(float3 p, float2 pixel)
{
    if (_SightOn < .5) return;
    float amount = p.y > _SurfaceCut.y ? _SurfaceCut.x : 0;
    if (_SurfaceCut.z < .5)
    {
        float dist = 10;
        if (p.y > _SightB.w + _SurfaceCut.w)
            dist = sightDistance(p, _SightA.xyz, _SightB.xyz, _SightA.w);
        if (p.y > max(_SightB.w + _SurfaceCut.w, _SightStep.y + .32))
            dist = min(dist, sightDistance(p, _SightStep.xyz, _SightStep.xyz, _SightStep.w));
        amount = max(amount, saturate(.5 - dist * 5));
    }
    // Stable screen-door edge, independent of temporal antialiasing.
    float noise = frac(52.982 * frac(dot(floor(pixel), float2(.06711056,.00583715))));
    clip(.99999 - amount - noise * .99998);
}
#endif

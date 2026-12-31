#ifndef PORT_COMMON_INCLUDED
#define PORT_COMMON_INCLUDED
#include "UnityCG.cginc"

float _Xray;
float _PortTime;
float4 _HazeColor;

float3 PortLinear(float3 c)
{
#ifdef UNITY_COLORSPACE_GAMMA
    return c;
#else
    return GammaToLinearSpace(c);
#endif
}

// Distance haze, then the x-ray dimming of everything that is not highlighted (lit = 0).
float3 PortFinish(float3 color, float3 worldPos, float lit)
{
    float d = distance(_WorldSpaceCameraPos, worldPos);
    float keep = exp(-d * 0.35e-4 - pow(d * 1.4e-4, 2));
    color = lerp(PortLinear(_HazeColor.rgb), color, keep);
    float lum = dot(color, float3(0.2126, 0.7152, 0.0722));
    float3 dim = lerp(PortLinear(float3(0.07, 0.15, 0.20)), PortLinear(float3(0.33, 0.47, 0.55)), saturate(lum * 1.4));
    return lerp(color, dim, _Xray * (1 - saturate(lit)));
}
#endif

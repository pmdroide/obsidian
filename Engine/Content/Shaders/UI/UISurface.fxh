// The parameters every shader surface gets (ShaderSurface in Vista/Components/Effects.cs).
#include "UICommon.fxh"

float Time;
float2 Size;
float2 Mouse;
float4 ColorA, ColorB, ColorC;
float Intensity;
float4 Radii;

float4 UIOutput(UIPixel input, float3 color, float alpha)
{
    alpha = saturate(alpha) * UICover(UIBoxDistance(input.UV * Size, Size, Radii));
    return float4(color * alpha, alpha) * input.Color;
}

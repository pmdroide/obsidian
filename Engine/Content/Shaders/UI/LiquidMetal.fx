// Flowing chrome bands, for small areas such as a badge.
#include "UISurface.fxh"

float4 Main(UIPixel input) : SV_TARGET
{
    float2 p = input.UV * float2(Size.x / Size.y, 1);
    float t = Time * 0.35;
    float n = UIFbm(p * 1.5 + float2(t * 0.5, -t * 0.3));
    float bands = sin((p.x * 2.4 + p.y * 1.6 + n * 5 + (Mouse.x - 0.5) - t) * 3.14159);
    float shine = pow(saturate(bands), 14);
    float3 color = lerp(ColorA.rgb, ColorB.rgb, smoothstep(-0.7, 0.9, bands));
    color = lerp(color, ColorC.rgb, smoothstep(0.62, 0.92, n));
    color += shine * 0.3;
    return UIOutput(input, color * Intensity, 1);
}

UI_TECHNIQUE

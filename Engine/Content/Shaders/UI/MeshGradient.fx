// Slowly folding silk-like colour blobs.
#include "UISurface.fxh"

float4 Main(UIPixel input) : SV_TARGET
{
    float2 p = input.UV * float2(Size.x / Size.y, 1) * 1.6;
    float t = Time * 0.09;
    float2 warp = float2(UIFbm(p + float2(t, -t * 0.6)), UIFbm(p + float2(5.2 - t * 0.8, 1.3 + t)));
    float2 q = p + warp * 1.8 + (Mouse - 0.5) * 0.5;
    float a = UIFbm(q * 0.9 + t);
    float b = UIFbm(q * 1.3 - t * 1.4 + 9.1);
    float3 color = lerp(ColorA.rgb, ColorB.rgb, smoothstep(0.3, 0.68, a));
    color = lerp(color, ColorC.rgb, smoothstep(0.42, 0.74, b));
    // Folds catch the light.
    color += pow(saturate(1 - abs(a - b) * 6), 3) * 0.16;
    return UIOutput(input, color * Intensity, 1);
}

UI_TECHNIQUE

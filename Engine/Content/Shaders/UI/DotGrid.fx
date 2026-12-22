// Dots that grow and light up around the mouse.
#include "UISurface.fxh"

float4 Main(UIPixel input) : SV_TARGET
{
    const float spacing = 30;
    float2 p = input.UV * Size;
    float2 cell = floor(p / spacing);
    float2 centre = (cell + 0.5) * spacing;
    float near = saturate(1 - distance(centre, Mouse * Size) / 240);
    near *= near;
    float wave = 0.5 + 0.5 * sin(Time * 1.4 - (cell.x + cell.y) * 0.35);
    float radius = 1.3 + near * 3.6 + wave * 0.6;
    float dot_ = saturate(radius - distance(p, centre) + 0.5);
    float3 color = lerp(ColorA.rgb, lerp(ColorB.rgb, ColorC.rgb, near), saturate(near * 2 + wave * 0.15));
    return UIOutput(input, color, dot_ * (0.45 + near * 0.55) * Intensity);
}

UI_TECHNIQUE

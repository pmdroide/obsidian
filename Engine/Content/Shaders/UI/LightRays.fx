// Rays from above that lean towards the mouse.
#include "UISurface.fxh"

float4 Main(UIPixel input) : SV_TARGET
{
    float aspect = Size.x / Size.y;
    float2 source = float2((0.5 + (Mouse.x - 0.5) * 0.45) * aspect, -0.25);
    float2 d = input.UV * float2(aspect, 1) - source;
    float angle = atan2(d.x, d.y);
    float t = Time * 0.18;
    float rays = UINoise(float2(angle * 9 + t * 2, t)) * UINoise(float2(angle * 23 - t * 3, 4.2 + t));
    rays = smoothstep(0.08, 0.7, rays);
    float fade = exp(-length(d) * 1.5);
    float cone = smoothstep(1.25, 0.1, abs(angle));
    float3 color = lerp(ColorA.rgb, ColorB.rgb, saturate(angle * 0.8 + 0.5));
    color = lerp(color, ColorC.rgb, fade * fade);
    return UIOutput(input, color, (rays * 2.2 + 0.25) * fade * cone * Intensity * 1.6);
}

UI_TECHNIQUE

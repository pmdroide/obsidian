// Faint film grain that hides banding in gradients.
#include "UISurface.fxh"

float4 Main(UIPixel input) : SV_TARGET
{
    // Hashed with integers: a float hash turns into stripes (or nothing) once its input gets large.
    uint3 n = uint3(input.Position.xy, fmod(floor(Time * 24), 1024));
    n = n * 1664525u + 1013904223u;
    n.x += n.y * n.z;
    n.y += n.z * n.x;
    n.z += n.x * n.y;
    n ^= n >> 16;
    n.x += n.y * n.z;
    float grain = (n.x >> 8) / 16777215.0;
    // Both lighter and darker specks around nothing.
    float alpha = abs(grain - 0.5) * 0.07 * Intensity;
    float value = step(0.5, grain);
    return float4(value * alpha, value * alpha, value * alpha, alpha) * input.Color;
}

UI_TECHNIQUE

// Soft vertical light curtains.
#include "UISurface.fxh"

float4 Main(UIPixel input) : SV_TARGET
{
    float2 uv = input.UV;
    float x = uv.x * Size.x / Size.y;
    float3 color = 0;
    float total = 0;
    float4 colors[3] = { ColorA, ColorB, ColorC };
    for (int i = 0; i < 3; i++)
    {
        float t = Time * (0.12 + 0.03 * i);
        float wave = UIFbm(float2(x * (1.1 + 0.3 * i) + t + i * 7.3, t * 0.7)) - 0.5;
        float ridge = 0.22 + 0.16 * i + wave * 0.55 + (Mouse.x - 0.5) * 0.08 * (i - 1);
        float below = uv.y - ridge;
        // A sharp lower edge with a long tail upwards, broken into vertical streaks.
        float curtain = below > 0 ? exp(-below * below * 90) : exp(below * 3.2);
        float streak = 0.55 + 0.45 * UINoise(float2(x * 14 + wave * 9 + i * 31, t * 3));
        float light = curtain * streak * (1 - uv.y * 0.55);
        color += colors[i].rgb * light;
        total += light;
    }
    color *= Intensity * 0.75;
    return UIOutput(input, color / max(1, total * 0.6), total * Intensity * 0.6);
}

UI_TECHNIQUE

// Lights inside a rounded box: a spot at Center (0), a ring of radius Range (1), a light running round the border (2).
#include "UICommon.fxh"

float2 Size, Center;
float4 Radii;
float Mode, Range, Phase;

float4 Main(UIPixel input) : SV_TARGET
{
    float2 p = input.UV * Size;
    float edge = UIBoxDistance(p, Size, Radii);
    float d = distance(p, Center);
    float light;
    if (Mode < 0.5)
        light = pow(saturate(1 - d / max(Range, 1)), 2);
    else if (Mode < 1.5)
        light = exp(-pow((d - Range) / 9, 2)) + saturate(1 - d / max(Range, 1)) * 0.25;
    else
    {
        float2 q = (p - Size * 0.5) / Size;
        float turn = frac(atan2(q.y, q.x) / 6.28318 - Phase);
        float head = pow(saturate(1 - turn * 2.6), 2) + pow(saturate(1 - frac(turn + 0.5) * 2.6), 2) * 0.6;
        float line_ = 1 - UICover(edge + Range);
        light = head * (line_ + exp(edge / 9) * 0.35);
    }
    return input.Color * light * UICover(edge);
}

UI_TECHNIQUE

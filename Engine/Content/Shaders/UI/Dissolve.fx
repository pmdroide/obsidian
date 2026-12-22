// Page transition: covers the screen (Progress 0..1), then uncovers it (1..2).
#include "UICommon.fxh"

float Progress;
float2 Size;
float4 ColorA, ColorB;

float4 Main(UIPixel input) : SV_TARGET
{
    float2 p = input.UV * float2(Size.x / Size.y, 1);
    float n = UIFbm(p * 4.5) * 0.45 + input.UV.x * 0.55;
    float step_ = Progress <= 1 ? Progress : Progress - 1;
    float front = step_ * 1.2 - 0.1;
    float covered = smoothstep(n - 0.02, n + 0.02, front);
    if (Progress > 1) covered = 1 - covered;
    float edge = exp(-abs(front - n) * 26) * saturate(step_ * 8) * saturate((1 - step_) * 8);
    float alpha = saturate(covered + edge);
    float3 color = lerp(ColorA.rgb, ColorB.rgb, edge);
    return float4(color * alpha, alpha) * input.Color;
}

UI_TECHNIQUE

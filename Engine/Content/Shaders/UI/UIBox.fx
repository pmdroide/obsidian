// Rounded boxes: fill (flat, gradient or a picture), border, outer and inner shadow.
#include "UICommon.fxh"

Texture2D Sprite : register(t0);
SamplerState SpriteS : register(s0);

float2 UVMin, UVSize, QuadSize, BoxSize, Offset;
float Pad, Mode, BorderWidth, Blur, Spread;
float4 Radii;

float4 Main(UIPixel input) : SV_TARGET
{
    float2 local = (input.UV - UVMin) / UVSize;
    float2 p = local * QuadSize - Pad;
    float distance_ = UIBoxDistance(p, BoxSize, Radii);
    float cover = UICover(distance_);
    // The picture is stretched over the box, not over the padded quad.
    float4 picture = Sprite.Sample(SpriteS, UVMin + saturate(p / BoxSize) * UVSize);

    float alpha = cover;
    if (Mode > 2.5)
    {
        float inner = UIBoxDistance(p - Offset - Spread, max(BoxSize - 2 * Spread, 0), Radii);
        float soft = max(Blur, 1);
        alpha = cover * smoothstep(-soft, soft * 0.5, inner);
    }
    else if (Mode > 1.5)
    {
        float shadow = UIBoxDistance(p - Offset + Spread, BoxSize + 2 * Spread, Radii + max(Spread, 0));
        float soft = max(Blur, 1);
        alpha = (1 - smoothstep(-soft, soft, shadow)) * (1 - cover);
    }
    else if (Mode > 0.5)
    {
        alpha = cover * (1 - UICover(distance_ + BorderWidth));
    }
    return picture * input.Color * alpha;
}

UI_TECHNIQUE

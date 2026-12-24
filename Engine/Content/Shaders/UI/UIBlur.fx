// One direction of a Gaussian blur; Step is the blur radius in texture coordinates.
#include "UICommon.fxh"

Texture2D Sprite : register(t0);
SamplerState SpriteS : register(s0);
float2 Step;

float4 Main(UIPixel input) : SV_TARGET
{
    float4 sum = 0;
    float total = 0;
    [unroll] for (int i = -8; i <= 8; i++)
    {
        float weight = exp(-i * i / 20.0);
        sum += Sprite.Sample(SpriteS, input.UV + Step * (i / 4.0)) * weight;
        total += weight;
    }
    return sum / total * input.Color;
}

UI_TECHNIQUE

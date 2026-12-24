// Paints glyphs with a gradient laid over the element (background-clip: text).
#include "UICommon.fxh"

Texture2D Sprite : register(t0);
SamplerState SpriteS : register(s0);
// Up to six colour stops.
float4 Stops[6];
float Positions[6];

float4 Sample_(float t)
{
    float4 color = Stops[0];
    [unroll] for (int i = 1; i < 6; i++)
        color = lerp(color, Stops[i], saturate((t - Positions[i - 1]) / max(Positions[i] - Positions[i - 1], 0.0001)));
    return color;
}

float4 Area;        // the element in viewport pixels
float2 Direction;
float Offset;
float3 Shine;       // position, width, strength

float4 Main(UIPixel input) : SV_TARGET
{
    float2 at = (input.Position.xy - Area.xy) / max(Area.zw, 1) - 0.5;
    float t = dot(at, Direction) + 0.5;
    // A moving gradient goes forth and back so it never jumps.
    if (Offset != 0) t = abs(frac((t + Offset) * 0.5) * 2 - 1);
    float4 color = Sample_(saturate(t));
    color.rgb *= color.a;
    if (Shine.z > 0) color.rgb += saturate(1 - abs(at.x + 0.5 - Shine.x) / max(Shine.y, 0.001)) * Shine.z * color.a;
    return color * Sprite.Sample(SpriteS, input.UV).a * input.Color.a;
}

UI_TECHNIQUE

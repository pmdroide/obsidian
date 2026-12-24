// Shared by the Vista UI shaders: pixel shaders run on a SpriteBatch quad. Output is premultiplied.

#include "../Common/Platform.fxh"
struct UIPixel
{
    float4 Position : SV_Position;
    float4 Color : COLOR0;
    float2 UV : TEXCOORD0;
};

// Signed distance to a box of `size` with its top left at 0; radii: top left, top right, bottom right, bottom left.
float UIBoxDistance(float2 p, float2 size, float4 radii)
{
    float2 half_ = size * 0.5;
    float2 q = p - half_;
    float r = q.x < 0 ? (q.y < 0 ? radii.x : radii.w) : (q.y < 0 ? radii.y : radii.z);
    float2 d = abs(q) - half_ + r;
    return length(max(d, 0)) + min(max(d.x, d.y), 0) - r;
}

float UICover(float distance)
{
    return saturate(0.5 - distance / max(fwidth(distance), 0.0001));
}

float UIHash(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

float UINoise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3 - 2 * f);
    return lerp(lerp(UIHash(i), UIHash(i + float2(1, 0)), f.x),
                lerp(UIHash(i + float2(0, 1)), UIHash(i + float2(1, 1)), f.x), f.y);
}

float UIFbm(float2 p)
{
    float sum = 0, amplitude = 0.5;
    for (int i = 0; i < 4; i++)
    {
        sum += UINoise(p) * amplitude;
        p = p * 2.03 + float2(11.7, 3.1);
        amplitude *= 0.5;
    }
    return sum;
}

#define UI_TECHNIQUE technique UI { pass P0 { PixelShader = compile PS_40 Main(); } }

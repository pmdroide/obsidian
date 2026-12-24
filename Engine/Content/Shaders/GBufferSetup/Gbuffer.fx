////////////////////////////////////////////////////////////////////////////////////////////////////////////
//  GBuffer creation

////////////////////////////////////////////////////////////////////////////////////////////////////////////
//  VARIABLES
////////////////////////////////////////////////////////////////////////////////////////////////////////////

//#define TESTNORMALENCODING

#include "../Common/Platform.fxh"
#include "../Common/helper.fx"

float4x4  World;
float4x4  View;
float4x4  WorldView;
float4x4  WorldViewProj;
float3x3  WorldViewIT; //Inverse Transposed
// Only used by gameobjects with the Foliage Wind component, which move their vertices in world space
float4x4  ViewProjection;

float3 Camera;
float2 Resolution;

//Motion vectors for TAA (Source 2 look, phase 1.6): this frame's and last frame's world * unjittered view projection
float4x4  CurrentWorldViewProj;
float4x4  PreviousWorldViewProj;
float FarClip = 200;

float Roughness = 0.3f;
float Metallic = 0;
int MaterialType = 0;

const float CLIP_VALUE = 0.49;

float4 DiffuseColor = float4(0.8f, 0.8f, 0.8f, 1);
// Component instances tint imported albedo and override scalar surface values.
bool OverrideSurface = false;
float3 SurfaceTint = float3(1, 1, 1);
float2 ComponentSurface;
bool ComponentRoughnessMap = false;
bool ComponentMetallicMap = false;
// Texture repeats across the mesh UVs.
float2 TextureTiling = float2(1, 1);

// Wet Surface material type (see WriteBuffers)
bool WetSurface = false;
// x: wetness (material + weather), y: puddle amount, z: 1 / puddle size in metres,
// w: 1 = puddle height from DisplacementMap, 0 = from the albedo brightness
float4 WetParams = float4(0, 0.5, 0.33, 0);
// Raindrop ripples in the puddles (0 = still water)
float Ripples = 0;
// Raindrops on any material (see ApplyRainDrops): 0 = dry .. 1 = covered (eased, lingers after the rain)
float RainDrops = 0;
// (Time, the ripple clock, is declared in helper.fx)

#include "../Common/FoliageWind.fx"

Texture2D<float4> Texture;

Texture2D<float4> NormalMap;

Texture2D<float4> MetallicMap;

Texture2D<float4> RoughnessMap;

Texture2D<float4> DisplacementMap;

Texture2D<float4> Mask;

//Material ambient occlusion (red channel) into albedo alpha: the environment pass darkens indirect light with it
bool UseAoMap = false;
Texture2D<float4> AoMap;

sampler TextureSampler
{
	Texture = (Texture);
	Filter = Anisotropic;
	MaxAnisotropy = 8;
	MipLODBias = -0.5f;
	AddressU = Wrap;
	AddressV = Wrap;
};

sampler TextureSamplerTrilinear
{
	Texture = (NormalMap);
	MagFilter = LINEAR;
	MinFilter = LINEAR;
	Mipfilter = LINEAR;
	MipLODBias = -0.5f;
	AddressU = Wrap;
	AddressV = Wrap;
};

////////////////////////////////////////////////////////////////////////////////////////////////////////////
//  STRUCT DEFINITIONS

struct DrawBasic_VSIn
{
	float4 Position : POSITION0;
	float3 Normal   : NORMAL0;
	float2 TexCoord : TEXCOORD0;
};

struct DrawBasic_VSOut
{
    float4 Position : SV_POSITION;
    float3 Normal : NORMAL0;
    float2 TexCoord : TEXCOORD1;
    float Depth : TEXCOORD2;
    float3 WorldPos : TEXCOORD6;
    float4 CurrentClip : TEXCOORD7;
    float4 PreviousClip : TEXCOORD8;
};

struct DrawNormals_VSIn
{
    float4 Position : POSITION0;
    float3 Normal : NORMAL0;
    float3 Binormal : BINORMAL0;
    float3 Tangent : TANGENT0;
    float2 TexCoord : TEXCOORD0;
};

struct DrawNormals_VSOut
{
    float4 Position : SV_POSITION;
    float3x3 WorldToTangentSpace : TEXCOORD3;
    float2 TexCoord : TEXCOORD1;
    float Depth : TEXCOORD0;
    float3 WorldPos : TEXCOORD6;
    float4 CurrentClip : TEXCOORD7;
    float4 PreviousClip : TEXCOORD8;
};

struct Render_IN
{
    float4 Position : SV_POSITION;
    float4 Color : SV_Target0;
    float3 Normal : TEXCOORD0;
    float2 Depth : DEPTH;
    float Metallic : TEXCOORD1;
    float roughness : TEXCOORD2;
    float3 WorldPos : TEXCOORD3;
    // Interpolated mesh normal (view space) before normal mapping
    float3 GeoNormal : TEXCOORD4;
    // Screen motion since last frame in UV units (this frame - last frame)
    float2 Velocity : TEXCOORD5;
};

struct PixelShaderOutput
{
    float4 Color : SV_Target0;
    float4 Normal : SV_Target1;
    float4 Depth : SV_Target2;
    float4 Velocity : SV_Target3;
};

float2 ScreenVelocity(float4 currentClip, float4 previousClip)
{
    float2 current = currentClip.xy / currentClip.w;
    float2 previous = previousClip.xy / previousClip.w;
    return (current - previous) * float2(0.5f, -0.5f);
}


////////////////////////////////////////////////////////////////////////////////////////////////////////////
//  FUNCTION DEFINITIONS

DrawBasic_VSOut DrawBasic_VertexShader(DrawBasic_VSIn input)
{
    DrawBasic_VSOut Output;
    Output.Position = mul(input.Position, WorldViewProj);
	Output.Normal = mul(input.Normal, WorldViewIT);//mul(float4(input.Normal, 0), World).xyz;
    Output.TexCoord = input.TexCoord * TextureTiling;
    Output.WorldPos = mul(input.Position, World).xyz;
    Output.CurrentClip = mul(input.Position, CurrentWorldViewProj);
    Output.PreviousClip = mul(input.Position, PreviousWorldViewProj);

	//Linear Depth buffer instead of Z / W
	Output.Depth = mul(input.Position, WorldView).z / -FarClip;//float2(Output.Position.z, Output.Position.w);

    [branch]
    if (WindEnabled)
    {
        float3 tilt;
        float3 worldPos = FoliageWorldPosition(input.Position, input.Normal, input.TexCoord, tilt);
        Output.Position = mul(float4(worldPos, 1), ViewProjection);
        Output.WorldPos = worldPos;
        Output.Depth = mul(float4(worldPos, 1), View).z / -FarClip;
        Output.Normal = normalize(Output.Normal) + mul(tilt, (float3x3)View);
    }
    return Output;
}

DrawNormals_VSOut DrawNormals_VertexShader(DrawNormals_VSIn input)
{
    DrawNormals_VSOut Output;
    Output.Position = mul(input.Position, WorldViewProj);
    Output.CurrentClip = mul(input.Position, CurrentWorldViewProj);
    Output.PreviousClip = mul(input.Position, PreviousWorldViewProj);
	Output.WorldToTangentSpace[0] = mul(input.Tangent, WorldViewIT);//mul(normalize(float4(input.Tangent, 0)), World).xyz;
    Output.WorldToTangentSpace[1] = mul(input.Binormal, WorldViewIT);//mul(normalize(float4(input.Binormal, 0)), World).xyz;
    Output.WorldToTangentSpace[2] = mul(input.Normal, WorldViewIT);//mul(normalize(float4(input.Normal, 0)), World).xyz;
    Output.TexCoord = input.TexCoord * TextureTiling;
    Output.WorldPos = mul(input.Position, World).xyz;

	//Linear Depth buffer instead of Z / W
	Output.Depth = mul(input.Position, WorldView).z / -FarClip;//float2(Output.Position.z, Output.Position.w);

    [branch]
    if (WindEnabled)
    {
        float3 tilt;
        float3 worldPos = FoliageWorldPosition(input.Position, input.Normal, input.TexCoord, tilt);
        Output.Position = mul(float4(worldPos, 1), ViewProjection);
        Output.WorldPos = worldPos;
        Output.Depth = mul(float4(worldPos, 1), View).z / -FarClip;
        Output.WorldToTangentSpace[2] = normalize(Output.WorldToTangentSpace[2]) + mul(tilt, (float3x3)View);
    }
    return Output;
}

float3 GetNormalMap(float2 TexCoord)
{
	//This gets normalized anyways, so it doesn't matter that it's technically only half the length
	return NormalMap.Sample(TextureSamplerTrilinear, TexCoord).rgb - float3(0.5f, 0.5f, 0.5f);
}

////////////////////////////////////////////////////////////////////////////////////////////////////////////
//  WET SURFACE

float WetHash(float2 p)
{
    float3 p3 = frac(p.xyx * 0.1031f);
    p3 += dot(p3, p3.yzx + 33.33f);
    return frac((p3.x + p3.y) * p3.z);
}

float WetNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * (3 - 2 * f);
    return lerp(lerp(WetHash(i), WetHash(i + float2(1, 0)), u.x),
                lerp(WetHash(i + float2(0, 1)), WetHash(i + float2(1, 1)), u.x), u.y);
}

// 0..1, centred on 0.5
float WetFbm(float2 p)
{
    float value = 0;
    float amplitude = 0.5f;
    [unroll]
    for (int i = 0; i < 4; i++)
    {
        value += amplitude * WetNoise(p);
        // Rotate each octave so the value-noise grid does not show
        p = mul(p, float2x2(1.6f, 1.2f, -1.2f, 1.6f)) + 7.31f;
        amplitude *= 0.5f;
    }
    return value / 0.9375f;
}

// One layer of raindrop rings, one drop per cell (p in cells). Returns the water slope (world XY).
float2 RippleLayer(float2 p, float time, float density)
{
    float2 cell = floor(p);
    float seed = WetHash(cell);
    float cycle = time * 1.3f + seed;
    float phase = frac(cycle);
    // Every cycle the cell's drop lands somewhere else, or not at all in light rain
    float2 rnd = float2(WetHash(cell + floor(cycle) * 7.13f), WetHash(cell + floor(cycle) * 3.71f + 19.1f));
    float alive = step(WetHash(cell + floor(cycle) * 5.31f + 41.7f), density);
    float2 delta = frac(p) - 0.25f - rnd * 0.5f;
    float d = length(delta) + 0.0001f;
    float x = d - phase * 0.3f;
    // A few rings travelling outwards that fade as they grow
    float envelope = saturate(1 - abs(x + 0.05f) * 10) * (1 - phase) * (1 - phase);
    float slope = sin(x * 70) * envelope;
    return delta / d * slope * alive;
}

void ApplyWetSurface(inout Render_IN input, float2 texCoord)
{
    float wetness = WetParams.x;
    float3 viewUp = normalize(mul(float3(0, 0, 1), (float3x3)View));
    float3 geoNormal = normalize(input.GeoNormal);
    // Water only pools on faces that look up; walls just get damp
    float upFacing = smoothstep(0.75f, 0.95f, dot(geoNormal, viewUp));

    // 0 = cavity (mortar, gaps between stones) .. 1 = top of a brick or stone
    float height = WetParams.w > 0.5f
        ? DisplacementMap.Sample(TextureSampler, texCoord).r
        : saturate(dot(input.Color.rgb, float3(0.3f, 0.59f, 0.11f)) * 2);

    // Puddles fill the low parts of a world-space noise field, cavities first
    float field = lerp(WetFbm(input.WorldPos.xy * WetParams.z), height, 0.3f);
    float coverage = WetParams.y * saturate(wetness * 2 - 1);
    float level = coverage > 0 ? lerp(0.3f, 0.65f, coverage) : -1;
    float puddle = saturate((level - field) / 0.03f) * upFacing;
    float rim = saturate((level + 0.06f - field) / 0.06f) * upFacing;

    // Porous surfaces darken and their micro surface fills with water; cavities soak first
    float damp = saturate(max(wetness * (1.4f - 0.6f * height) * lerp(0.6f, 1, upFacing), rim));

    input.Color.rgb *= lerp(1, 0.45f, damp);
    input.Color.rgb *= lerp(1, 0.6f, puddle);
    input.roughness = lerp(input.roughness, 0.25f, damp * 0.8f);
    // Not lower: the sun's highlight on a sharper mirror overflows the half-float light buffer
    input.roughness = lerp(input.roughness, 0.06f, puddle);
    input.Metallic = lerp(input.Metallic, 0, puddle);

    // A water film softens the normal map; puddles have a flat (rippling) water surface
    float3 normal = normalize(lerp(input.Normal, geoNormal, damp * 0.3f));
    float3 waterNormal = viewUp;
    float distance = input.Depth.x * FarClip;
    [branch]
    if (Ripples > 0.001f && puddle > 0 && distance < 40)
    {
        float2 p = input.WorldPos.xy / 0.3f;
        float2 slope = RippleLayer(p, Time, Ripples) + RippleLayer(p * 1.37f + 5.2f, Time + 0.43f, Ripples);
        slope *= Ripples * saturate(1 - distance / 40);
        waterNormal = normalize(mul(normalize(float3(-slope * 0.9f, 1)), (float3x3)View));
    }
    input.Normal = normalize(lerp(normal, waterNormal, puddle));
}

////////////////////////////////////////////////////////////////////////////////////////////////////////////
//  RAINDROPS ON SURFACES

// One layer of beads, one drop per cell (p in cells). Each cycle the drop lands somewhere else in its cell,
// swells as it lands, sits, then shrinks away. Returns xy = slope of the water (cell units), z = coverage.
// stretch > 1 sags the drop downwards (walls).
float3 BeadLayer(float2 p, float time, float density, float stretch)
{
    float2 cell = floor(p);
    float seed = WetHash(cell + 3.7f);
    float cycle = time * (0.08f + seed * 0.12f) + seed * 5.0f;
    float life = frac(cycle);
    float2 rnd = float2(WetHash(cell + floor(cycle) * 9.17f), WetHash(cell + floor(cycle) * 4.13f + 23.9f));
    float alive = step(WetHash(cell + floor(cycle) * 6.71f + 11.3f), density);
    float size = (0.12f + 0.12f * WetHash(cell + floor(cycle) * 2.39f + 57.1f))
               * saturate(life * 12) * saturate((1 - life) * 4);
    float2 delta = frac(p) - 0.25f - rnd * 0.5f;
    delta.y *= lerp(1, 1 / stretch, step(delta.y, 0));
    float r = length(delta) / max(size, 1e-4f);
    float inside = saturate((1 - r) * 6) * alive;
    // Dome: the slope grows towards the rim
    float2 slope = delta / max(size, 1e-4f) / sqrt(max(1 - r * r, 0.2f));
    return float3(slope * inside, inside);
}

// Drips running down a wall in columns (p in metres: x across, y = world Z). Returns xy slope, z = drop, w = trail.
float4 DripLayer(float2 p, float time, float density)
{
    const float width = 0.045f;
    float column = floor(p.x / width);
    float seed = WetHash(float2(column, 7.7f));
    float speed = 0.12f + 0.35f * WetHash(float2(column, 19.3f));
    const float period = 1.6f;
    float run = time * speed + seed * period;
    float alive = step(WetHash(float2(column, floor(run / period) + 31.0f)), density * 0.45f);
    // Height of the head within its period, falling; the column meanders a little
    float head = period - fmod(run, period);
    float y = fmod(p.y, period);
    y += y < 0 ? period : 0;
    float x = (frac(p.x / width) - 0.5f) * width + sin(p.y * 9 + seed * 20) * 0.004f;
    float headSize = 0.006f + 0.004f * seed;
    float2 delta = float2(x, (y - head) * 0.55f);
    float r = length(delta) / headSize;
    float drop = saturate((1 - r) * 5) * alive;
    float2 slope = delta / headSize / sqrt(max(1 - r * r, 0.2f)) * drop;
    // The wet trail it leaves above the head, narrowing and drying behind it
    float above = y - head;
    float trail = saturate(1 - abs(x) / (headSize * 0.6f)) * step(0, above) * saturate(1 - above / 0.35f) * alive;
    return float4(slope, drop, trail);
}

// Rain on any material (except Wet Surface, which has its own puddles): a wet sheen, beads on the faces the
// rain reaches and drips running down walls. World space, so drops never stretch with the UVs.
void ApplyRainDrops(inout Render_IN input)
{
    float3 viewGeo = normalize(input.GeoNormal);
    float3 n = normalize(mul((float3x3)View, viewGeo)); // world space (View is orthonormal)

    // Surface coordinates: tops use XY, walls their horizontal axis and Z (so drips fall down)
    bool top = abs(n.z) > 0.7f;
    bool facesX = abs(n.x) > abs(n.y);
    float2 uv = top ? input.WorldPos.xy : float2(facesX ? input.WorldPos.y : input.WorldPos.x, input.WorldPos.z);
    float3 axisU = top ? float3(1, 0, 0) : (facesX ? float3(0, 1, 0) : float3(1, 0, 0));
    float3 axisV = top ? float3(0, 1, 0) : float3(0, 0, 1);
    // Size of a pixel on the surface (before any early out: derivatives need the whole pixel quad).
    // Drops smaller than ~2 pixels fade into the sheen instead of shimmering.
    float footprint = max(length(ddx(input.WorldPos)), length(ddy(input.WorldPos)));
    float detail = 1 - smoothstep(0.0025f, 0.006f, footprint);

    // Undersides stay dry; tops get the most
    float exposure = smoothstep(-0.45f, 0.05f, n.z);
    if (exposure <= 0) return;

    float amount = RainDrops * exposure;
    // Wet sheen: darker porous surfaces, glossier everything
    input.Color.rgb *= lerp(1, 0.82f, amount * (1 - input.Metallic));
    input.roughness = lerp(input.roughness, input.roughness * 0.55f, amount);
    if (detail <= 0) return;

    float wall = 1 - smoothstep(0.55f, 0.85f, abs(n.z));
    float2 slope = 0;
    float coverage = 0;
    // Two sizes of bead; walls hold fewer, sagging ones
    const float bigCell = 0.05f;
    const float smallCell = 0.022f;
    float3 big = BeadLayer(uv / bigCell, Time, RainDrops * lerp(0.55f, 0.3f, wall), lerp(1, 1.8f, wall));
    float3 small = BeadLayer(uv / smallCell + 17.3f, Time * 1.3f, RainDrops * lerp(0.7f, 0.4f, wall), lerp(1, 1.5f, wall));
    slope += big.xy + small.xy;
    coverage = max(big.z, small.z);
    float trail = 0;
    [branch]
    if (wall > 0)
    {
        float4 drip = DripLayer(uv, Time, RainDrops * wall);
        slope += drip.xy;
        coverage = max(coverage, drip.z);
        trail = drip.w * wall;
    }
    coverage *= detail * exposure;
    trail *= detail * exposure;

    // A drop is a little lens of water: its own smooth normal, glossy, and darkens what it sits on
    float3 dropNormal = normalize(n - (axisU * slope.x + axisV * slope.y) * 0.3f);
    float3 viewDrop = normalize(mul(dropNormal, (float3x3)View));
    input.Normal = normalize(lerp(input.Normal, viewDrop, coverage));
    // Not lower: the sun's highlight on a sharper mirror overflows the half-float light buffer
    input.roughness = lerp(input.roughness, 0.07f, max(coverage, trail * 0.7f));
    input.Metallic = lerp(input.Metallic, 0, coverage);
    input.Color.rgb *= lerp(1, 0.93f, max(coverage, trail * 0.5f));
}

//See BufferSetup.dgml for overview
PixelShaderOutput WriteBuffers(Render_IN input, float2 texCoord)
{
    if (OverrideSurface)
    {
        input.Color.rgb *= SurfaceTint;
        input.roughness = ComponentRoughnessMap ? RoughnessMap.Sample(TextureSampler, texCoord).r : ComponentSurface.x;
        input.Metallic = ComponentMetallicMap ? MetallicMap.Sample(TextureSampler, texCoord).r : ComponentSurface.y;
    }
    [branch]
    if (WetSurface)
        ApplyWetSurface(input, texCoord);
    else if (RainDrops > 0.001f)
        ApplyRainDrops(input);
    float4 finalValue = input.Color;

    //Deferred MRT

    PixelShaderOutput Out;

    Out.Color = finalValue;

	//Ambient occlusion of the material (Source 2 look, phase 6.2); Wet Surface pixels are flagged by material type 7
	Out.Color.a = UseAoMap ? AoMap.Sample(TextureSampler, texCoord).r : 1;

	//Only use rg with this encoding
    Out.Normal.rg =  encode(input.Normal).xy; //

	//us b as mat type/ metallic
	Out.Normal.b = encodeMetallicMattype(input.Metallic, MaterialType);

	//Test normal encoding
	
//#ifdef TESTNORMALENCODING
//
//	if (input.Position.x % 8 < 4 != input.Position.y % 8 < 4)
//		Out.Normal.rgb = decode(encode(input.Normal));
//	else
//		Out.Normal.rgb = input.Normal.rgb;
//
//	//to range
//	Out.Normal.rgb = (Out.Normal.rgb + float3(1, 1, 1)) * 0.5f;
//
//#endif


    Out.Normal.a = input.roughness;

	Out.Depth = input.Depth.x;

    Out.Velocity = float4(input.Velocity, 0, 1);

    return Out;
}

[earlydepthstencil]      //experimental
PixelShaderOutput DrawTexture_PixelShader(DrawBasic_VSOut input)
{
    Render_IN renderParams;

    float4 textureColor = Texture.Sample(TextureSampler, input.TexCoord);
    float4 outputColor = textureColor; //* input.Color;
 
    renderParams.Position = input.Position;
    renderParams.Velocity = ScreenVelocity(input.CurrentClip, input.PreviousClip);
    renderParams.WorldPos = input.WorldPos;
    renderParams.GeoNormal = input.Normal;
    renderParams.Color = outputColor;
    renderParams.Normal = normalize(input.Normal);
    renderParams.Depth = input.Depth;
    renderParams.Metallic = Metallic;
    renderParams.roughness = Roughness;
    
    return WriteBuffers(renderParams, input.TexCoord);
}

[earlydepthstencil]      //experimental
PixelShaderOutput DrawTextureSpecular_PixelShader(DrawBasic_VSOut input) 
{
    Render_IN renderParams;

    float4 textureColor = Texture.Sample(TextureSampler, input.TexCoord);
    float4 outputColor = textureColor; //* input.Color;

    float RoughnessTexture = RoughnessMap.Sample(TextureSampler, input.TexCoord).r;

    renderParams.Position = input.Position;
    renderParams.Velocity = ScreenVelocity(input.CurrentClip, input.PreviousClip);
    renderParams.WorldPos = input.WorldPos;
    renderParams.GeoNormal = input.Normal;
    renderParams.Color = outputColor;
    renderParams.Normal = normalize(input.Normal);
    renderParams.Depth = input.Depth;
    renderParams.Metallic = Metallic;
    renderParams.roughness = RoughnessTexture;

    return WriteBuffers(renderParams, input.TexCoord);
}

[earlydepthstencil]      //experimental
PixelShaderOutput DrawTextureSpecularMetallic_PixelShader(DrawBasic_VSOut input) 
{
    Render_IN renderParams;

    float4 textureColor = Texture.Sample(TextureSampler, input.TexCoord);
    float4 outputColor = textureColor; //* input.Color;

    float RoughnessTexture = RoughnessMap.Sample(TextureSampler, input.TexCoord).r;
    float metallicTexture = MetallicMap.Sample(TextureSampler, input.TexCoord).r;

    renderParams.Position = input.Position;
    renderParams.Velocity = ScreenVelocity(input.CurrentClip, input.PreviousClip);
    renderParams.WorldPos = input.WorldPos;
    renderParams.GeoNormal = input.Normal;
    renderParams.Color = outputColor;
    renderParams.Normal = normalize(input.Normal);
    renderParams.Depth = input.Depth;
    renderParams.Metallic = metallicTexture;
    renderParams.roughness = RoughnessTexture;

    return WriteBuffers(renderParams, input.TexCoord);
}

[earlydepthstencil]      //experimental
PixelShaderOutput DrawTextureSpecularNormal_PixelShader(DrawNormals_VSOut input) 
{
    Render_IN renderParams;

    float4 textureColor = Texture.Sample(TextureSampler, input.TexCoord);
    float4 outputColor = textureColor; //* input.Color;

    float3x3 worldSpace = input.WorldToTangentSpace;

    float RoughnessTexture = RoughnessMap.Sample(TextureSampler, input.TexCoord).r;

    // NORMAL MAP ////
	float3 normalMap = GetNormalMap(input.TexCoord);
    normalMap = normalize(mul(normalMap, worldSpace));
  
    renderParams.Position = input.Position;
    renderParams.Velocity = ScreenVelocity(input.CurrentClip, input.PreviousClip);
    renderParams.WorldPos = input.WorldPos;
    renderParams.GeoNormal = input.WorldToTangentSpace[2];
    renderParams.Color = outputColor;
    renderParams.Normal = normalMap;
    renderParams.Depth = input.Depth;
    renderParams.Metallic = Metallic;
    renderParams.roughness = RoughnessTexture;

    return WriteBuffers(renderParams, input.TexCoord);
}

[earlydepthstencil]      //experimental
PixelShaderOutput DrawTextureSpecularNormalMetallic_PixelShader(DrawNormals_VSOut input) 
{
    Render_IN renderParams;

    float4 textureColor = Texture.Sample(TextureSampler, input.TexCoord);
    float4 outputColor = textureColor; //* input.Color;

    float3x3 worldSpace = input.WorldToTangentSpace;

    float RoughnessTexture = RoughnessMap.Sample(TextureSampler, input.TexCoord).r;
    float metallicTexture = MetallicMap.Sample(TextureSampler, input.TexCoord).r;
    // NORMAL MAP ////
    float3 normalMap = GetNormalMap(input.TexCoord);
    normalMap = normalize(mul(normalMap, worldSpace));
  
    renderParams.Position = input.Position;
    renderParams.Velocity = ScreenVelocity(input.CurrentClip, input.PreviousClip);
    renderParams.WorldPos = input.WorldPos;
    renderParams.GeoNormal = input.WorldToTangentSpace[2];
    renderParams.Color = outputColor;
    renderParams.Normal = normalMap;
    renderParams.Depth = input.Depth;
    renderParams.Metallic = metallicTexture;
    renderParams.roughness = RoughnessTexture;

    return WriteBuffers(renderParams, input.TexCoord);
}



[earlydepthstencil]      //experimental
PixelShaderOutput DrawTextureNormal_PixelShader(DrawNormals_VSOut input) 
{
    Render_IN renderParams;

    float4 textureColor = Texture.Sample(TextureSampler, input.TexCoord);
    float4 outputColor = textureColor; //* input.Color;

    float3x3 worldSpace = input.WorldToTangentSpace;

    // NORMAL MAP ////
    float3 normalMap = GetNormalMap(input.TexCoord);
    normalMap = normalize(mul(normalMap, worldSpace));
  
    renderParams.Position = input.Position;
    renderParams.Velocity = ScreenVelocity(input.CurrentClip, input.PreviousClip);
    renderParams.WorldPos = input.WorldPos;
    renderParams.GeoNormal = input.WorldToTangentSpace[2];
    renderParams.Color = outputColor;
    renderParams.Normal = normalMap;
    renderParams.Depth = input.Depth;
    renderParams.Metallic = Metallic;
    renderParams.roughness = Roughness;
    
    return WriteBuffers(renderParams, input.TexCoord);
}

[earlydepthstencil]      //experimental
PixelShaderOutput DrawNormal_PixelShader(DrawNormals_VSOut input)
{
	Render_IN renderParams;
	float4 outputColor = DiffuseColor; //* input.Color;

	float3x3 worldSpace = input.WorldToTangentSpace;

	// NORMAL MAP ////
	float3 normalMap = GetNormalMap(input.TexCoord);
	normalMap = normalize(mul(normalMap, worldSpace));

	renderParams.Position = input.Position;
    renderParams.Velocity = ScreenVelocity(input.CurrentClip, input.PreviousClip);
	renderParams.WorldPos = input.WorldPos;
	renderParams.GeoNormal = input.WorldToTangentSpace[2];
	renderParams.Color = outputColor;
	renderParams.Normal = normalMap;
	renderParams.Depth = input.Depth;
	renderParams.Metallic = Metallic;
	renderParams.roughness = Roughness;

	return WriteBuffers(renderParams, input.TexCoord);
}

      //experimental
PixelShaderOutput DrawTextureMask_PixelShader(DrawBasic_VSOut input) 
{
    Render_IN renderParams;

    float4 textureColor = Texture.Sample(TextureSampler, input.TexCoord);
    float4 outputColor = textureColor; //* input.Color;

    float mask = Mask.Sample(TextureSampler, input.TexCoord).r;
    if (mask < CLIP_VALUE)
        clip(-1);
 
    renderParams.Position = input.Position;
    renderParams.Velocity = ScreenVelocity(input.CurrentClip, input.PreviousClip);
    renderParams.WorldPos = input.WorldPos;
    renderParams.GeoNormal = input.Normal;
    renderParams.Color = outputColor;
    renderParams.Normal = normalize(input.Normal);
    renderParams.Depth = input.Depth;
    renderParams.Metallic = Metallic;
    renderParams.roughness = Roughness;
    
    return WriteBuffers(renderParams, input.TexCoord);
}


PixelShaderOutput DrawTextureSpecularMask_PixelShader(DrawBasic_VSOut input) 
{
    Render_IN renderParams;

	float mask = Mask.Sample(TextureSampler, input.TexCoord).r;
	if (mask < CLIP_VALUE)
	clip(-1);

    float4 textureColor = Texture.Sample(TextureSampler, input.TexCoord);
    float4 outputColor = textureColor; //* input.Color;

    float RoughnessTexture = RoughnessMap.Sample(TextureSampler, input.TexCoord).r;

    renderParams.Position = input.Position;
    renderParams.Velocity = ScreenVelocity(input.CurrentClip, input.PreviousClip);
    renderParams.WorldPos = input.WorldPos;
    renderParams.GeoNormal = input.Normal;
    renderParams.Color = outputColor;
    renderParams.Normal = normalize(input.Normal);
    renderParams.Depth = input.Depth;
    renderParams.Metallic = Metallic;
    renderParams.roughness = RoughnessTexture; // 1 - (RoughnessTexture.r+RoughnessTexture.b+RoughnessTexture.g) / 3;
    
    return WriteBuffers(renderParams, input.TexCoord);
}

      //experimental
PixelShaderOutput DrawTextureSpecularNormalMask_PixelShader(DrawNormals_VSOut input) 
{
    Render_IN renderParams;

	float mask = Mask.Sample(TextureSampler, input.TexCoord).r;
	if (mask < CLIP_VALUE)
	clip(-1);

    float4 textureColor = Texture.Sample(TextureSampler, input.TexCoord);
    float4 outputColor = textureColor; //* input.Color;

    float3x3 worldSpace = input.WorldToTangentSpace;

    float RoughnessTexture = RoughnessMap.Sample(TextureSampler, input.TexCoord).r;


    // NORMAL MAP ////
    float3 normalMap = GetNormalMap(input.TexCoord);
    normalMap = normalize(mul(normalMap, worldSpace));
  
    renderParams.Position = input.Position;
    renderParams.Velocity = ScreenVelocity(input.CurrentClip, input.PreviousClip);
    renderParams.WorldPos = input.WorldPos;
    renderParams.GeoNormal = input.WorldToTangentSpace[2];
    renderParams.Color = outputColor;
    renderParams.Normal = normalMap;
    renderParams.Depth = input.Depth;
    renderParams.Metallic = Metallic;
    renderParams.roughness = RoughnessTexture;

    return WriteBuffers(renderParams, input.TexCoord);
}

    //experimental
PixelShaderOutput DrawTextureNormalMask_PixelShader(DrawNormals_VSOut input) 
{
    Render_IN renderParams;

	float mask = Mask.Sample(TextureSampler, input.TexCoord).r;

	//Branching has shown to make no difference here
	if (mask < CLIP_VALUE)
	{
		clip(-1);
	}

	float4 textureColor = Texture.Sample(TextureSampler, input.TexCoord);
	float4 outputColor = textureColor; //* input.Color;

	float3x3 worldSpace = input.WorldToTangentSpace;


	// NORMAL MAP ////
	float3 normalMap = GetNormalMap(input.TexCoord);
	normalMap = normalize(mul(normalMap, worldSpace));

	renderParams.Position = input.Position;
    renderParams.Velocity = ScreenVelocity(input.CurrentClip, input.PreviousClip);
	renderParams.WorldPos = input.WorldPos;
	renderParams.GeoNormal = input.WorldToTangentSpace[2];
	renderParams.Color = outputColor;
	renderParams.Normal = normalMap;
	renderParams.Depth = input.Depth;
	renderParams.Metallic = Metallic;
	renderParams.roughness = Roughness;

	return WriteBuffers(renderParams, input.TexCoord);
}

PixelShaderOutput DrawBasic_PixelShader(DrawBasic_VSOut input)
{
    Render_IN renderParams;

    float4 outputColor = DiffuseColor; //* input.Color;

         
    renderParams.Position = input.Position;
    renderParams.Velocity = ScreenVelocity(input.CurrentClip, input.PreviousClip);
    renderParams.WorldPos = input.WorldPos;
    renderParams.GeoNormal = input.Normal;
    renderParams.Color = outputColor;
    renderParams.Normal = normalize(input.Normal);
    renderParams.Depth = input.Depth;
    renderParams.Metallic = Metallic;
    renderParams.roughness = Roughness;

    return WriteBuffers(renderParams, input.TexCoord);
}


//DISPLACEMENT / POM
PixelShaderOutput DrawTextureDisplacement_PixelShader(DrawNormals_VSOut input) 
{
    Render_IN renderParams;

    float3x3 worldToTangent = input.WorldToTangentSpace;

    // The rows are the tangent frame in world space, so mul(frame, v) takes a world vector into tangent space. The view
    // direction comes from the world position (SV_POSITION is in pixels, which smeared the texture across the screen).
    float3 viewDir = normalize(mul(worldToTangent, input.WorldPos - Camera));
    //POM
    float height = DisplacementMap.Sample(TextureSampler, input.TexCoord).r;
    // z is negative (the view looks into the surface); limited so grazing angles don't throw the lookup far away
    float2 p = viewDir.xy / min(viewDir.z, -0.25f) * -height * 0.01f;

    float2 texCoordPOM = input.TexCoord - p;

    //float RoughnessTexture = RoughnessMap.Sample(TextureSampler, input.TexCoord).r;
    //float metallicTexture = MetallicMap.Sample(TextureSampler, input.TexCoord).r;

    
    float4 textureColor = Texture.Sample(TextureSampler, texCoordPOM);
    float4 outputColor = textureColor; //* input.Color;

    // NORMAL MAP ////
    float3 normalMap = GetNormalMap(input.TexCoord);
    normalMap = normalize(mul(normalMap, worldToTangent));

    renderParams.Position = input.Position;
    renderParams.Velocity = ScreenVelocity(input.CurrentClip, input.PreviousClip);
    renderParams.WorldPos = input.WorldPos;
    renderParams.GeoNormal = input.WorldToTangentSpace[2];
    renderParams.Color = outputColor;
    renderParams.Normal = normalMap;
    renderParams.Depth = input.Depth;
    renderParams.Metallic = Metallic;
    renderParams.roughness = Roughness;

    return WriteBuffers(renderParams, texCoordPOM);
}

////////////////////////////////////////////////////////////////////////////////////////////////////////////
//  TECHNIQUES
////////////////////////////////////////////////////////////////////////////////////////////////////////////

technique DrawBasic
{
    pass Pass1
    {
        VertexShader = compile VS_40 DrawBasic_VertexShader();
        PixelShader = compile PS_50 DrawBasic_PixelShader();
    }
}

technique DrawTexture
{
    pass Pass1
    {
        VertexShader = compile VS_40 DrawBasic_VertexShader();
        PixelShader = compile PS_50 DrawTexture_PixelShader();
    }
}

technique DrawTextureSpecular
{
    pass Pass1
    {
        VertexShader = compile VS_40 DrawBasic_VertexShader();
        PixelShader = compile PS_50 DrawTextureSpecular_PixelShader();
    }
}

technique DrawTextureSpecularMetallic
{
    pass Pass1
    {
        VertexShader = compile VS_40 DrawBasic_VertexShader();
        PixelShader = compile PS_50 DrawTextureSpecularMetallic_PixelShader();
    }
}

technique DrawTextureSpecularNormal
{
    pass Pass1
    {
        VertexShader = compile VS_40 DrawNormals_VertexShader();
        PixelShader = compile PS_50 DrawTextureSpecularNormal_PixelShader();
    }
}

technique DrawTextureSpecularNormalMetallic
{
    pass Pass1
    {
        VertexShader = compile VS_40 DrawNormals_VertexShader();
        PixelShader = compile PS_50 DrawTextureSpecularNormalMetallic_PixelShader();
    }
}


technique DrawTextureNormal
{
    pass Pass1
    {
        VertexShader = compile VS_40 DrawNormals_VertexShader();
        PixelShader = compile PS_50 DrawTextureNormal_PixelShader();
    }
}

technique DrawNormal
{
	pass Pass1
	{
		VertexShader = compile VS_40 DrawNormals_VertexShader();
		PixelShader = compile PS_50 DrawNormal_PixelShader();
	}
}

technique DrawTextureMask
{
    pass Pass1
    {
        VertexShader = compile VS_40 DrawBasic_VertexShader();
        PixelShader = compile PS_40 DrawTextureMask_PixelShader();
    }
}

technique DrawTextureSpecularMask
{
    pass Pass1
    {
        VertexShader = compile VS_40 DrawBasic_VertexShader();
        PixelShader = compile PS_40 DrawTextureSpecularMask_PixelShader();
    }
}

technique DrawTextureSpecularNormalMask
{
    pass Pass1
    {
        VertexShader = compile VS_40 DrawNormals_VertexShader();
        PixelShader = compile PS_40 DrawTextureSpecularNormalMask_PixelShader();
    }
}

technique DrawTextureNormalMask
{
    pass Pass1
    {
        VertexShader = compile VS_40 DrawNormals_VertexShader();
        PixelShader = compile PS_40 DrawTextureNormalMask_PixelShader();
    }
}

technique DrawTextureDisplacement
{
    pass Pass1
    {
        VertexShader = compile VS_40 DrawNormals_VertexShader();
        PixelShader = compile PS_40 DrawTextureDisplacement_PixelShader();
    }
}

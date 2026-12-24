//Shadow Mapping for point & directional lights

////////////////////////////////////////////////////////////////////////////////////////////////////////////
//  VARIABLES

matrix WorldViewProj;
matrix WorldView;
matrix World;
// Only used by gameobjects with the Foliage Wind component, which move their vertices in world space
matrix ViewProjection;
matrix View;

float3 LightPositionWS = float3(0,0,0);

float FarClip = 1000;
float SizeBias = 0.005f; //0.005f * 2048 / ShadowMapSize

Texture2D MaskTexture;

#include "../Common/Platform.fxh"
#include "../Common/FoliageWind.fx"

SamplerState texSampler
{
	Texture = (MaskTexture);
	AddressU = WRAP;
	AddressV = WRAP;
	MagFilter = POINT;
	MinFilter = POINT;
	Mipfilter = POINT;
};

////////////////////////////////////////////////////////////////////////////////////////////////////////////
//  STRUCT DEFINITIONS

struct DrawBasic_VSIn
{
	float4 Position : POSITION0;
	float3 Normal : NORMAL;
};

struct DrawBasic2_VSIn
{
	float4 Position : POSITION0;
	float3 Normal : NORMAL;
	float2 TexCoord : TEXCOORD;
};

struct DrawLinear_VSOut
{
    float4 Position : SV_POSITION;
    float Depth : TEXCOORD0;
	float3 Normal : NORMAL;
};

struct DrawLinear2_VSOut
{
	float4 Position : SV_POSITION;
	float3 WorldPosition : TEXCOORD0;
	float3 Normal : NORMAL;
};

struct DrawLinear3_VSOut
{
	float4 Position : SV_POSITION;
	float3 WorldPosition : TEXCOORD0;
	float2 TexCoord : TEXCOORD1;
};

struct DrawLinearAlpha_VSOut
{
	float4 Position : SV_POSITION;
	float Depth : TEXCOORD0;
	float3 Normal : NORMAL;
	float2 TexCoord : TEXCOORD1;
};


////////////////////////////////////////////////////////////////////////////////////////////////////////////
//  FUNCTION DEFINITIONS

////////////////////////////////////////////////////////////////////////////////////////////////////////////////
	//  VERTEX SHADER
	////////////////////////////////////////////////////////////////////////////////////////////////////////////

DrawLinear_VSOut DrawLinear_VertexShader(DrawBasic_VSIn input)
{
	DrawLinear_VSOut Output;
    Output.Position = mul(input.Position, WorldViewProj);
	Output.Depth = mul(input.Position, WorldView).z / -FarClip;
	Output.Normal = mul(float4(input.Normal, 0), WorldView).xyz;

	[branch]
	if (WindEnabled)
	{
		// No texture coordinates in this pass: trunk bend and branch sway only
		float3 tilt;
		float3 worldPos = FoliageWorldPosition(input.Position, input.Normal, float2(0, 1), tilt);
		Output.Position = mul(float4(worldPos, 1), ViewProjection);
		Output.Depth = mul(float4(worldPos, 1), View).z / -FarClip;
	}
    return Output;
}

// Directional lights, materials with a mask (leaves): cut-out shadows
DrawLinearAlpha_VSOut DrawLinear_VertexShaderAlpha(DrawBasic2_VSIn input)
{
	DrawLinearAlpha_VSOut Output;
	float3 tilt;
	float3 worldPos = FoliageWorldPosition(input.Position, input.Normal, input.TexCoord, tilt);
	Output.Position = mul(float4(worldPos, 1), ViewProjection);
	Output.Depth = mul(float4(worldPos, 1), View).z / -FarClip;
	Output.Normal = mul(float4(input.Normal, 0), WorldView).xyz;
	Output.TexCoord = input.TexCoord;
	return Output;
}

DrawLinear2_VSOut DrawDistance_VertexShader(DrawBasic_VSIn input)
{
	DrawLinear2_VSOut Output;
	float3 tilt;
	float3 worldPos = FoliageWorldPosition(input.Position, input.Normal, float2(0, 1), tilt);
	Output.Position = WindEnabled ? mul(float4(worldPos, 1), ViewProjection) : mul(input.Position, WorldViewProj);
	Output.WorldPosition = worldPos;
	Output.Normal = mul(float4(input.Normal, 0), World).xyz;
	return Output;
}

DrawLinear3_VSOut DrawDistance_VertexShaderAlpha(DrawBasic2_VSIn input)
{
	DrawLinear3_VSOut Output;
	float3 tilt;
	float3 worldPos = FoliageWorldPosition(input.Position, input.Normal, input.TexCoord, tilt);
	Output.Position = WindEnabled ? mul(float4(worldPos, 1), ViewProjection) : mul(input.Position, WorldViewProj);
	Output.WorldPosition = worldPos;
	Output.TexCoord = input.TexCoord;
	return Output;
}


////////////////////////////////////////////////////////////////////////////////////////////////////////////////
	//  PIXEL SHADER
	////////////////////////////////////////////////////////////////////////////////////////////////////////////

// VSM
//float4 DrawBasicVSM_PixelShader(DrawBasic_VSOut input) : SV_TARGET
//{
//    float depth = input.Depth.x / input.Depth.y;
//
//    //depth = Projection._43 / (depth - Projection._33);
//
//    float depthsq = depth * depth;
//
//    float dx = ddx(depth);
//    float dy = ddy(depth);
//
//    //depth -= 0.00002f * transparent;
//
//    depthsq += 0.25 * (dx * dx + dy * dy);
//    return float4(1 - depth, 1 - depthsq, 0, 0);
//}

float4 DrawLinear_PixelShader(DrawLinear_VSOut input) : SV_TARGET
{
	//relevant is only z component of the normal, right?
	float depth = input.Depth;

	//Calculate bias
	float3 normal = normalize(input.Normal);
	float bias = (1 - abs(normal.z)) * SizeBias;

	depth += bias;

	return float4(depth,0,0,0);
}

float4 DrawLinear_PixelShaderAlpha(DrawLinearAlpha_VSOut input) : SV_TARGET
{
	if (MaskTexture.Sample(texSampler, input.TexCoord).r < 0.49f) discard;

	float3 normal = normalize(input.Normal);
	float bias = (1 - abs(normal.z)) * SizeBias;
	return float4(input.Depth + bias, 0, 0, 0);
}

float4 DrawDistance_PixelShader(DrawLinear2_VSOut input) : SV_TARGET
{
	float dist = length(input.WorldPosition - LightPositionWS) / FarClip;
	return 1-dist;
}

float4 DrawDistance_PixelShaderAlpha(DrawLinear3_VSOut input) : SV_TARGET
{
	if (MaskTexture.Sample(texSampler, input.TexCoord).r < 0.49f) discard;

	float dist = length(input.WorldPosition - LightPositionWS) / FarClip;
	return 1 - dist;
}

////////////////////////////////////////////////////////////////////////////////////////////////////////////
//  TECHNIQUES
////////////////////////////////////////////////////////////////////////////////////////////////////////////

technique DrawLinearDepth
{
    pass Pass1
    {
        VertexShader = compile VS_50 DrawLinear_VertexShader();
        PixelShader = compile PS_50 DrawLinear_PixelShader();
    }
}

technique DrawLinearDepthAlpha
{
    pass Pass1
    {
        VertexShader = compile VS_50 DrawLinear_VertexShaderAlpha();
        PixelShader = compile PS_50 DrawLinear_PixelShaderAlpha();
    }
}

technique DrawDistanceDepth
{
	pass Pass1
	{
		VertexShader = compile VS_50 DrawDistance_VertexShader();
		PixelShader = compile PS_50 DrawDistance_PixelShader();
	}
}

technique DrawDistanceDepthAlpha
{
	pass Pass1
	{
		VertexShader = compile VS_50 DrawDistance_VertexShaderAlpha();
		PixelShader = compile PS_50 DrawDistance_PixelShaderAlpha();
	}
}


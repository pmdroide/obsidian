////////////////////////////////////////////////////////////////////////////////////////////////////////////
//  STRUCT DEFINITIONS

#include "../Common/Platform.fxh"

struct VertexShaderInput
{
	float2 Position : POSITION0;
};

struct VertexShaderOutput
{
	float4 Position : SV_POSITION;
};


////////////////////////////////////////////////////////////////////////////////////////////////////////////
//  FUNCTION DEFINITIONS

VertexShaderOutput VertexShaderFunction(VertexShaderInput input)
{
	VertexShaderOutput output;
	output.Position = float4(input.Position.xy,1, 1);
	return output;
}

//------------------------ PIXEL SHADER ----------------------------------------

float4 BasePixelShaderFunction(VertexShaderOutput input) : SV_TARGET0
{
	return float4(0,0,0,0);
}


////////////////////////////////////////////////////////////////////////////////////////////////////////////
//  TECHNIQUES

technique Base
{
	pass Pass1
	{

		VertexShader = compile VS_40 VertexShaderFunction();
		PixelShader = compile PS_50 BasePixelShaderFunction();
	}
}
// Basic Postprocessing shader
// Combines chroma shift and vignette effect, plus Tonemapping from HDR to LDR and gamma conversion from 1.0 to 2.2

#include "../Common/Platform.fxh"

////////////////////////////////////////////////////////////////////////////////////////////////////////////
//  VARIABLES
////////////////////////////////////////////////////////////////////////////////////////////////////////////

Texture2D ScreenTexture;

// Our sampler for the texture, which is just going to be pretty simple
SamplerState LinearSampler
{
    Texture = (ScreenTexture); 
	AddressU = CLAMP;
	AddressV = CLAMP;
	MagFilter = LINEAR;
	MinFilter = LINEAR;
	Mipfilter = POINT;
};

float ChromaticAbberationStrength = 10;

float SCurveStrength; //= -0.05f;

float WhitePoint = 1.1f;

//Note this should be computed as Pow(2, Exposure) as an input. I do not compute the power in this shader
float PowExposure = 2;

// Eye adaptation: 1x1 EV written by AutoExposure.fx, multiplied on top of PowExposure when enabled
Texture2D AutoExposureTexture;
float AutoExposureEnabled = 0;

// Source 2 look (Docs/Research/Source2Look phase 1.5), per scene in EnvironmentSettings.Post:
// 0 = Hejl 2015, 1 = ACES (Narkowicz), 2 = Hable (Uncharted 2), 3 = Reinhard (extended), 4 = linear (clamp),
// 5 = Source 2 (Half-Life: Alyx post_process.vfx, Docs/Research/Source2Look R1)
float TonemapCurve = 5;
// Source 2 curve (PostProcessingConstantBuffer_t): shoulder, linear strength, linear angle, toe strength
float4 FilmicCurve = float4(0.15f, 0.5f, 0.1f, 0.2f);
// toe numerator, toe denominator, white point in stops
float3 FilmicToe = float3(0.02f, 0.3f, 4);
// 1 = exact sRGB encoding, 0 = plain 2.2 gamma
float ExactSrgb = 1;
float Saturation = 1;
float Contrast = 1;
// Linear multiplier before tonemapping
float3 ColorFilter = float3(1, 1, 1);
float VignetteStrength = 1;

// Retina burn (Half-Life: Alyx): a slowly fading afterimage of bright lights, added before tonemapping
Texture2D RetinaBurnTexture;
float RetinaBurnStrength = 0;
SamplerState RetinaSampler
{
	Texture = (RetinaBurnTexture);
	AddressU = CLAMP;
	AddressV = CLAMP;
	MagFilter = LINEAR;
	MinFilter = LINEAR;
	Mipfilter = POINT;
};

////////////////////////////////////////////////////////////////////////////////////////////////////////////
//  STRUCTS
////////////////////////////////////////////////////////////////////////////////////////////////////////////

struct VertexShaderInput
{
	float2 Position : POSITION0;
};

struct VertexShaderOutput
{
	float4 Position : POSITION0;
	float2 TexCoord : TEXCOORD0;
};

////////////////////////////////////////////////////////////////////////////////////////////////////////////
//  FUNCTIONS
////////////////////////////////////////////////////////////////////////////////////////////////////////////

////////////////////////////////////////////////////////////////////////////////////////////////////////////
	//  VERTEX SHADER
	////////////////////////////////////////////////////////////////////////////////////////////////////////

VertexShaderOutput VertexShaderFunction(VertexShaderInput input, uint id:SV_VERTEXID)
{
	VertexShaderOutput output;
	output.Position = float4(input.Position, 0, 1);
	output.TexCoord.x = (float)(id / 2) * 2.0;
	output.TexCoord.y = 1.0 - (float)(id % 2) * 2.0;
	return output;
}

////////////////////////////////////////////////////////////////////////////////////////////////////////////////
	//  PIXEL SHADER
	////////////////////////////////////////////////////////////////////////////////////////////////////////////

		////////////////////////////////////////////////////////////////////////////////////////////////////////////
		//  HELPER FUNCTIONS
		////////////////////////////////////////////////////////////////////////////////////////////////////////////

/*
	Almost everything below is taken from somewhere. I apologize for not providing sources for each helper function.
*/


float2 brownConradyDistortion(float2 uv)
{
    // positive values of K1 give barrel distortion, negative give pincushion
    float barrelDistortion1 = 0.1; // K1 in text books
    float barrelDistortion2 = -0.025; // K2 in text books
    float r2 = uv.x * uv.x + uv.y * uv.y;
    uv *= 1.0 + barrelDistortion1 * r2 + barrelDistortion2 * r2 * r2;
    
    // tangential distortion (due to off center lens elements)
    // is not modeled in this function, but if it was, the terms would go here
    return uv;
}

float3 ColorSCurve(float3 color)
{
    [branch]
    if (abs(SCurveStrength) <= 0.01)
        return color;
    //brighness (luminance)
    //float brightness = color.r * 0.21f + color.g * 0.72f + color.b * 0.07f;
    //float brightness = (color.r+color.b+color.g) / 3;
    float brightness = max(color.r, max(color.g, color.b));

    float brightnessCurve = brightness - sin(brightness * 2 * 3.1414f) * SCurveStrength * 0.1f + sin(brightness*3.141)*0.1;

    brightness = brightnessCurve / brightness;

    return color * float3(brightness, brightness, brightness);
}

float3 ToneMapFilmic_Hejl2015(float3 hdr, float whitePt)
{
	float4 vh = float4(hdr, whitePt);
	float4 va = (1.425 * vh) + 0.05f;
	float4 vf = ((vh * va + 0.004f) / ((vh * (va + 0.55f) + 0.0491f))) - 0.0821f;
	return vf.rgb / vf.www;
}

float GetExposure()
{
	float autoExposure = 0;
	[branch]
	if (AutoExposureEnabled > 0.5f)
		autoExposure = AutoExposureTexture.Load(int3(0, 0, 0)).r;
	return PowExposure * exp2(autoExposure);
}

float GetLuma(float3 rgb)
{
	return (0.299 * rgb.r + 0.587 * rgb.g + 0.114 * rgb.b);
}

//http://www.cs.utah.edu/~reinhard/cdrom/tonemap.pdf
float3 ReinhardTonemap(float3 hdr)
{
	float x = GetLuma(hdr);
	return hdr * (x / (x + 1));
}

float3 InverseReinhardTonemap(float3 ldr)
{
	float x = GetLuma(ldr);
	return ldr * ((x + 1) / x);
}

float3 ReinhardTonemap(float3 hdr, float WhitePoint)
{
	float x = GetLuma(hdr);
	return hdr * (x * ( 1 + x / (WhitePoint*WhitePoint)) / (x + 1));
}

float3 Uncharted2Tonemap(float3 x)
{
	float A = 0.15;

	float B = 0.50;

	float C = 0.10;

	float D = 0.20;

	float E = 0.02;

	float F = 0.30;

	return ((x*(A*x + C*B) + D*E) / (x*(A*x + B) + D*F)) - E / F;
}

//Narkowicz 2015 fit of the ACES RRT + ODT (input pre-scaled by 0.6 so 1.0 lands where the other curves put it)
float3 AcesFilm(float3 x)
{
	x *= 0.6f;
	return saturate((x * (2.51f * x + 0.03f)) / (x * (2.43f * x + 0.59f) + 0.14f));
}

//Half-Life: Alyx's filmic curve with the .vpost parameters (Hable's form, all eight terms free)
float3 Source2FilmicCurve(float3 x)
{
	float A = FilmicCurve.x, B = FilmicCurve.y, C = FilmicCurve.z, D = FilmicCurve.w;
	float E = FilmicToe.x, F = FilmicToe.y;
	return ((x * (A * x + C * B) + D * E) / (x * (A * x + B) + D * F)) - E / F;
}

//post_process.vfx: H(2.8 x exposed) * WhitePointScale; materialsystem2 sets WhitePointScale = 1 / H(2^WhitePoint)
//and folds the exposure bias in as 2^bias (our Exposure EV). The 2.8 is a shader literal.
float3 Source2Tonemap(float3 exposed)
{
	return Source2FilmicCurve(exposed * 2.8f) / Source2FilmicCurve(exp2(FilmicToe.z).xxx).x;
}

float3 ApplyTonemapCurve(float3 hdr)
{
	[branch]
	if (TonemapCurve > 4.5f)
		return Source2Tonemap(hdr);
	else if (TonemapCurve < 0.5f)
		return ToneMapFilmic_Hejl2015(hdr, WhitePoint);
	else if (TonemapCurve < 1.5f)
		return AcesFilm(hdr);
	else if (TonemapCurve < 2.5f)
		return Uncharted2Tonemap(hdr * 2) / Uncharted2Tonemap(WhitePoint.xxx * 2);
	else if (TonemapCurve < 3.5f)
		return saturate(ReinhardTonemap(hdr, WhitePoint));
	return saturate(hdr);
}

float3 LinearToSrgb(float3 c)
{
	c = saturate(c);
	[branch]
	if (ExactSrgb > 0.5f)
		return SELECT(c <= 0.0031308f, c * 12.92f, 1.055f * pow(c, 1 / 2.4f) - 0.055f);
	return pow(c, 1 / 2.2f);
}

//Saturation and contrast in linear light, around middle grey
float3 Grade(float3 c)
{
	float luma = dot(c, float3(0.2126f, 0.7152f, 0.0722f));
	c = max(lerp(luma.xxx, c, Saturation), 0);
	[branch]
	if (abs(Contrast - 1) > 0.001f)
		c = 0.18f * pow(max(c / 0.18f, 0), Contrast);
	return c;
}

//HDR scene colour -> display: exposure, colour filter, retina burn, curve, grading, encoding, S curve
float3 Finish(float3 hdr, float2 texCoord)
{
	hdr *= ColorFilter;
	float3 exposed = hdr * GetExposure();
	//The afterimage is kept in exposed units (RetinaBurn.fx)
	[branch]
	if (RetinaBurnStrength > 0)
		exposed += RetinaBurnTexture.SampleLevel(RetinaSampler, texCoord, 0).rgb * RetinaBurnStrength;
	float3 ldr = Grade(ApplyTonemapCurve(exposed));
	return ColorSCurve(LinearToSrgb(ldr));
}

////////////////////////////////////////////////////////////////////////////////////////////////////////////
//  Main Post Processing
////////////////////////////////////////////////////////////////////////////////////////////////////////////


float4 VignetteChromaShiftPixelShaderFunction(float4 pos : SV_POSITION, float2 texCoord : TEXCOORD0) : SV_TARGET0
{
	int3 texCoordInt = int3(pos.xy, 0);

	//Load base color
    float3 base = ScreenTexture.Load(texCoordInt).rgb;

	//Calculate distance to center
	float dist = distance(texCoord, float2(0.5.xx));

	//Chroma shift / fringe effect
	if (dist > 0.1 && ChromaticAbberationStrength > 0)
	{
		//Depending on distance to center, we substitute our red channel for another pixel from a slight offset
		float2 distcr = (texCoord - float2(0.5, 0.5)) ;
		float2 chromaDist = distcr*dist * float2(1.6f, 1) * ChromaticAbberationStrength * 0.1f; //*(0.5f+chromaStrength);

		float chromaR = ScreenTexture.Sample(LinearSampler, texCoord.xy + chromaDist).r;

		base.r = chromaR;
	}

	//Tonemapping, grading and sRGB
	base = Finish(base, texCoord);

	//Apply "Vignette" Effect
	const float radiusX = 0.6;
	const float radiusY = 0.2;
    dist *= 0.60f;
    base.rgb *= lerp(1, smoothstep(radiusX, radiusY, dist), saturate(VignetteStrength));
    base.rgb *= 1 - max(VignetteStrength - 1, 0) * (1 - smoothstep(radiusX, radiusY, dist));

    return float4(base,1);
}

//Only apply Tonemapping and SCurve
float4 BasePixelShaderFunction(float4 pos : SV_POSITION, float2 texCoord : TEXCOORD0) : SV_TARGET0
{
	int3 texCoordInt = int3(pos.xy, 0);

	//Load base color
	float3 base = ScreenTexture.Load(texCoordInt).rgb;

	base = Finish(base, texCoord);

	return float4(base,1);
}


////////////////////////////////////////////////////////////////////////////////////////////////////////////
//  TECHNIQUES
////////////////////////////////////////////////////////////////////////////////////////////////////////////

technique Base
{
	pass Pass1
	{

		VertexShader = compile VS_40 VertexShaderFunction();
		PixelShader = compile PS_50 BasePixelShaderFunction();
	}
}

technique VignetteChroma
{
    pass Pass1
    {

		VertexShader = compile VS_40 VertexShaderFunction();
        PixelShader = compile PS_50 VignetteChromaShiftPixelShaderFunction();
    }
}
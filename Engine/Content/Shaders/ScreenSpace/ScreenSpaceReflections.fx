
//Screen Space Reflection shader TheKosmonaut 2016

////////////////////////////////////////////////////////////////////////////////////////////////////////////
//  VARIABLES
////////////////////////////////////////////////////////////////////////////////////////////////////////////

#include "../Common/Platform.fxh"
#include "../Common/helper.fx"

float4x4 Projection;
//Phase 3: where this frame's view-space positions were last frame (unjittered, as TAA uses it)
float4x4 CurrentViewToPreviousViewProjection;
bool Reproject = false; //TargetMap is last frame's TAA image

float FarClip;
int FrameIndex = 0;     //0-63, moves the noise every frame; 0 when temporal noise is off

//Set from GameSettings (g_SSReflections_*); the defaults here must match
int Samples = 32;               //steps along the ray
int SecondarySamples = 6;       //bisection steps after a hit
float MinimumThickness = 0.3f;  //metres behind a surface that still count as hitting it

static const float border = 0.1f;        //screen edge fade, in uv
static const float MaxDistance = 30;     //metres
float2 resolution = float2(1280, 800);

Texture2D DepthMap;
Texture2D TargetMap;
Texture2D NormalMap;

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
    float3 ViewRay : TEXCOORD1;
};

////////////////////////////////////////////////////////////////////////////////////////////////////////////
//  FUNCTIONS
////////////////////////////////////////////////////////////////////////////////////////////////////////////

	////////////////////////////////////////////////////////////////////////////////////////////////////////////
	//  VERTEX SHADER
	////////////////////////////////////////////////////////////////////////////////////////////////////////////

VertexShaderOutput VertexShaderFunction(VertexShaderInput input, uint id:SV_VERTEXID)
{
	VertexShaderOutput output;
	output.Position = float4(input.Position, 0, 1);
	output.TexCoord.x = (float)(id / 2) * 2.0;
	output.TexCoord.y = 1.0 - (float)(id % 2) * 2.0;

	output.ViewRay = GetFrustumRay(id);
	return output;
}

////////////////////////////////////////////////////////////////////////////////////////////////////////////////
	//  PIXEL SHADER
	////////////////////////////////////////////////////////////////////////////////////////////////////////////

		////////////////////////////////////////////////////////////////////////////////////////////////////////////
		//  HELPER FUNCTIONS
		////////////////////////////////////////////////////////////////////////////////////////////////////////////

//Interleaved gradient noise: neighbouring pixels get well spread values the resolve can average
float Noise(float2 p)
{
	return frac(52.9829189f * frac(dot(p, float2(0.06711056f, 0.00583715f))));
}

//Heitz 2018, visible GGX normals; v and the result are in tangent space (z = normal)
float3 SampleVndf(float3 v, float a, float2 u)
{
	float3 vh = normalize(float3(a * v.xy, v.z));
	float l = dot(vh.xy, vh.xy);
	float3 t1 = l > 1e-7f ? float3(-vh.y, vh.x, 0) / sqrt(l) : float3(1, 0, 0);
	float3 t2 = cross(vh, t1);
	float r = sqrt(u.x), phi = 6.2831853f * u.y;
	float p1 = r * cos(phi), p2 = r * sin(phi), s = 0.5f * (1 + vh.z);
	p2 = (1 - s) * sqrt(1 - p1 * p1) + s * p2;
	float3 n = p1 * t1 + p2 * t2 + sqrt(max(0, 1 - p1 * p1 - p2 * p2)) * vh;
	return normalize(float3(a * n.xy, max(0, n.z)));
}

//Distance along -Z of the surface at uv, in metres
float SceneZ(float2 uv)
{
	return DepthMap.Load(int3(uv * resolution, 0)).r * FarClip;
}

//The reflected colour at a hit; false when it was off screen last frame
bool HitColor(float2 uv, float z, out float3 color)
{
	color = 0;
	[branch]
	if (Reproject)
	{
		float2 ndc = float2(uv.x * 2 - 1, 1 - uv.y * 2);
		float3 positionVS = float3(ndc.x / Projection._11, ndc.y / Projection._22, -1) * z;
		float4 previous = mul(float4(positionVS, 1), CurrentViewToPreviousViewProjection);
		uv = previous.xy / previous.w * float2(0.5f, -0.5f) + 0.5f;
		if (previous.w <= 0 || any(uv != saturate(uv))) return false;
	}
	color = TargetMap.Load(int3(uv * resolution, 0)).rgb;
	return true;
}

		////////////////////////////////////////////////////////////////////////////////////////////////////////////
		//  Main Raymarching algorithm
		////////////////////////////////////////////////////////////////////////////////////////////////////////////

//Marches a view-space ray through the depth buffer. rgb = colour, a = coverage
float4 Trace(float3 origin, float3 dir, float jitter)
{
	float len = MaxDistance;
	if (dir.z > 0) len = min(len, (-origin.z - 0.05f) / dir.z * 0.98f); //stop before the camera plane
	float4 h0 = mul(float4(origin, 1), Projection);
	float4 h1 = mul(float4(origin + dir * len, 1), Projection);
	//uv and 1/z are linear on screen
	float3 p0 = float3(h0.xy / h0.w * float2(0.5f, -0.5f) + 0.5f, 1 / h0.w);
	float3 p1 = float3(h1.xy / h1.w * float2(0.5f, -0.5f) + 0.5f, 1 / h1.w);
	float3 d = p1 - p0;
	float2 lim = SELECT(d.xy > 0, 1 - p0.xy, -p0.xy) / SELECT(abs(d.xy) < 1e-6f, 1e-6f, d.xy);
	d *= saturate(min(lim.x, lim.y));

	int steps = max(Samples, 1);
	float previousT = 0;
	[loop]
	for (int i = 0; i < steps; i++)
	{
		float t = (i + jitter) / steps;
		t *= t; //short steps near the surface
		float3 p = p0 + d * t;
		float rayZ = 1 / p.z;
		float sceneZ = SceneZ(p.xy);
		//a step that crosses a thin surface must not jump past its thickness
		float thick = MinimumThickness + abs(rayZ - 1 / (p0.z + d.z * previousT));

		[branch]
		if (rayZ > sceneZ * 1.002f && rayZ - sceneZ < thick)
		{
			float lo = previousT, hi = t;
			[loop]
			for (int j = 0; j < SecondarySamples; j++)
			{
				float mid = 0.5f * (lo + hi);
				float3 q = p0 + d * mid;
				if (1 / q.z > SceneZ(q.xy) * 1.002f) hi = mid; else lo = mid;
			}
			float3 hit = p0 + d * hi;
			float hitZ = SceneZ(hit.xy);

			//Passing behind something is not a hit: march on
			[branch]
			if (1 / hit.z - hitZ < MinimumThickness)
			{
				float3 color;
				if (hitZ > FarClip * 0.999f || !HitColor(hit.xy, hitZ, color)) return 0;
				float2 edge = saturate(min(hit.xy, 1 - hit.xy) / border);
				//Coverage only: DeferredEnvironmentMap weights the reflection by roughness and fresnel, like the cubemap
				return float4(color, edge.x * edge.y * saturate(1 - dir.z));
			}
		}
		previousT = t;
	}
	return 0;
}

//stochastic: follow the material's GGX lobe; otherwise the mirror direction
float4 Reflect(VertexShaderOutput input, bool stochastic)
{
	int3 pixel = int3(input.Position.xy, 0);
	float4 normalData = NormalMap.Load(pixel);
	float roughness = normalData.a;

	//Exit if material is not reflective
	[branch]
	if (normalData.x + normalData.y <= 0.001f || roughness > 0.8f) return 0;

	float3 n = normalize(decode(normalData.xyz));
	float3 positionVS = input.ViewRay * DepthMap.Load(pixel).r;
	float3 v = normalize(-positionVS);
	float2 seed = input.Position.xy + 5.588238f * FrameIndex;
	float3 direction = reflect(-v, n);
	float jitter = 0.5f;

	[branch]
	if (stochastic)
	{
		float3 t = normalize(cross(abs(n.y) < 0.9f ? float3(0, 1, 0) : float3(1, 0, 0), n));
		float3 b = cross(n, t);
		float2 u = float2(Noise(seed), Noise(seed.yx + 47.3f));
		u.x *= 0.9f; //trim the lobe's tail
		float3 h = SampleVndf(float3(dot(v, t), dot(v, b), max(dot(v, n), 0.01f)), roughness * roughness, u);
		direction = reflect(-v, normalize(t * h.x + b * h.y + n * h.z));
		jitter = Noise(seed + 11.7f);
	}
	else if (FrameIndex > 0) jitter = Noise(seed);

	if (dot(direction, n) <= 0) return 0;

	//Start a little off the surface, further away where depth is coarser
	float4 output = Trace(positionVS + n * (0.01f + 0.002f * -positionVS.z), direction, jitter);
	output.a *= saturate((0.8f - roughness) / 0.2f);
	return output;
}

float4 PixelShaderFunction(VertexShaderOutput input) : SV_Target0
{
	return Reflect(input, false);
}

float4 PixelShaderFunctionTAA(VertexShaderOutput input) : SV_Target0
{
	return Reflect(input, true);
}


////////////////////////////////////////////////////////////////////////////////////////////////////////////
//  TECHNIQUES
////////////////////////////////////////////////////////////////////////////////////////////////////////////


technique TAA
{
    pass Pass1
    {
        VertexShader = compile VS_50 VertexShaderFunction();
        PixelShader = compile PS_50 PixelShaderFunctionTAA();
    }
}

technique Default
{
    pass Pass1
    {
        VertexShader = compile VS_50 VertexShaderFunction();
        PixelShader = compile PS_50 PixelShaderFunction();
    }
}
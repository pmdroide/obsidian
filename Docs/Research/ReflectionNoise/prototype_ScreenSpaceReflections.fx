
//Screen Space Reflection shader TheKosmonaut 2016

////////////////////////////////////////////////////////////////////////////////////////////////////////////
//  VARIABLES
////////////////////////////////////////////////////////////////////////////////////////////////////////////

#include "../Common/helper.fx"

float4x4 Projection;
float4x4 InverseProjection;

float FarClip;

const int Samples = 3;
const int SecondarySamples = 3;

const float MinimumThickness = 70;

const float border = 0.1f;
float2 resolution = float2(1280, 800);

Texture2D DepthMap;
Texture2D TargetMap;
Texture2D NormalMap;
Texture2D NoiseMap;

SamplerState texSampler
{
    Texture = (AlbedoMap);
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

//http://martindevans.me/game-development/2015/02/22/Random-Gibberish/
float Random_Final(float2 uv, float seed)
{
	float fixedSeed = abs(seed) + 1.0;
	float x = dot(uv, float2(12.9898, 78.233) * fixedSeed);
	return frac(sin(x) * 43758.5453);
}

float3 randomNormal(float2 tex)
{
    tex = frac(tex * Time);
    float noiseX = (frac(sin(dot(tex, float2(15.8989f, 76.132f) * 1.0f)) * 46336.23745f)) * 2 - 1;
    float noiseY = (frac(sin(dot(tex, float2(11.9899f, 62.223f) * 2.0f)) * 34748.34744f)) * 2 - 1;
    float noiseZ = (frac(sin(dot(tex, float2(13.3238f, 63.122f) * 3.0f)) * 59998.47362f)) * 2 - 1;
    return normalize(float3(noiseX, noiseY, noiseZ));
}

//float3 randomNormal(float2 tex)
//{
//	float noiseX = Random_Final(tex, Time) * 2 - 1;
//	float noiseY = Random_Final(tex, Time*2) * 2 - 1;
//	float noiseZ = Random_Final(tex, Time*3) * 2 - 1;
//	return normalize(float3(noiseX, noiseY, noiseZ));
//}

float3 GetFrustumRay2(float2 texCoord)
{
	float3 x1 = lerp(FrustumCorners[0], FrustumCorners[1], texCoord.x);
	float3 x2 = lerp(FrustumCorners[2], FrustumCorners[3], texCoord.x);
	float3 outV = lerp(x1, x2, texCoord.y);
	return outV;
}

float TransformDepth(float depth, matrix trafoMatrix)
{
	return (depth*trafoMatrix._33 + trafoMatrix._43) / (depth * trafoMatrix._34 + trafoMatrix._44);
}


		////////////////////////////////////////////////////////////////////////////////////////////////////////////
		//  Main Raymarching algorithm
		////////////////////////////////////////////////////////////////////////////////////////////////////////////

//Basic
float4 PixelShaderFunction(VertexShaderOutput input) : COLOR0
{
	const float border2 = 1 - border;
	const float bordermulti = 1 / border;
	float samples = abs(Samples);

	float4 output = 0;

	//Just a bit shorter
	float2 texCoord = float2(input.TexCoord);

	//Get our current Position in viewspace
	float linearDepth = DepthMap.Sample(texSampler, texCoord).r;
	float3 positionVS = input.ViewRay * linearDepth; //GetFrustumRay2(texCoord) * linearDepth;

	//Sample the normal map
	float4 normalData = NormalMap.Sample(texSampler, texCoord);
	//tranform normal back into [-1,1] range
	float3 normal = decode(normalData.xyz);
	float roughness = normalData.a;

	//Exit if material is not reflective
	[branch]
	if (normalData.x + normalData.y <= 0.001f || roughness > 0.8f) //Out of range
	{
		return float4(0, 0, 0, 0);
	}

	//Where does our ray start, where does it go?
	float3 incident = normalize(positionVS);
	float3 reflectVector = reflect(incident, normal);

	//Transform to WVP to get the uv's for our ray
	float4 reflectVectorVPS = mul(float4(positionVS + reflectVector, 1), Projection);
	reflectVectorVPS.xyz /= reflectVectorVPS.w;

	//transform to UV coordinates
	float2 reflectVectorUV = 0.5f * (float2(reflectVectorVPS.x, -reflectVectorVPS.y) + float2(1, 1));

	// raymarch, transform depth to z/w depth so we march equal distances on screen (no perspective distortion)
	float3 rayOrigin = float3(texCoord, TransformDepth(positionVS.z, Projection));
	float3 rayStep = float3(reflectVectorUV - texCoord, reflectVectorVPS.z - rayOrigin.z);

	//extend the ray so it crosses the whole screen once
	float xMultiplier = (rayStep.x > 0 ? (1 - texCoord.x) : -texCoord.x) / rayStep.x;
	float yMultiplier = (rayStep.y > 0 ? (1 - texCoord.y) : -texCoord.y) / rayStep.y;
	float multiplier = min(xMultiplier, yMultiplier) / samples;
	rayStep *= multiplier;

	/*//uniform raystep distance
	if (Samples < 0)
	{
		float length2 = length(rayStep.xy);
		rayStep /= length2 * samples;
	}*/

	//Some variables we need later when precising the hit point
	float startingDepth = rayOrigin.z;
	float3 hitPosition;
	float2 hitTexCoord = 0;

	float temporalComponent = 0;

	[branch]
	if (Time > 0)
	{
		temporalComponent = Random_Final(texCoord, Time+1); // frac(sin(Time * 3.2157) * 46336.23745f);
	}

	//Add some noise
	float noise = NoiseMap.Sample(texSampler, frac(((texCoord + temporalComponent.xx)* resolution ) / 64)).r; // + frac(input.TexCoord* Projection)).r;
	
	//Raymarching the depth buffer
	[loop]
	for (int i = 1; i <= samples; i++)
	{
		//March a step
		float3 rayPosition = rayOrigin + (i - 0.5f + noise)*rayStep;

		//We don't consider rays coming out of the screeen
		if (rayPosition.z < 0 || rayPosition.z>1) break;

		//Get the depth at our new position
		int3 texCoordInt = int3(rayPosition.xy * resolution, 0);

		float linearDepth = DepthMap.Load(texCoordInt).r * -FarClip;
		float sampleDepth = TransformDepth(linearDepth, Projection);

		float depthDifference = sampleDepth - rayPosition.z;

		//needs normal looking to it!

		//Coming towards us, let's go back to linear depth!
		[branch]
		if (rayStep.z < 0 && depthDifference < 0)
		{
			//Where are we currently in linDepth, note - in VS is + in VPS
			float depthMinusThickness = TransformDepth(linearDepth + MinimumThickness, Projection);
			
			if (depthMinusThickness < rayPosition.z)
				continue;
		}

		//March backwards, idea -> binary searcH?
		[branch]
		if (depthDifference <= 0 && sampleDepth >= startingDepth-rayStep.z*0.5f) //sample < rayPosition.z
		{
			hitPosition = rayPosition;

			//Less samples when already going far ... is this good?
			int samples2 = SecondarySamples;//samples + 1 - i;

			bool hit = false;

			float sampleDepthFirstHit = sampleDepth;
			float3 rayPositionFirstHit = rayPosition;

			//March backwards until we are outside again
			[loop]
			for (int j = 1; j <= samples2; j++)
			{
				rayPosition = hitPosition - rayStep * j / (samples2);

				texCoordInt = int3(rayPosition.xy * resolution, 0);

				sampleDepth = TransformDepth(DepthMap.Load(texCoordInt).r * -FarClip - 50.0f, Projection);

				//Looks like we don't hit anything any more?
				[branch]
				if (sampleDepth >= rayPosition.z)
				{
					//only z is relevant

					float origin = rayPositionFirstHit.z;
					
					//should be smaller
					float r = rayPosition.z - origin;

					//y = r * x + c, c = 0
					//y = (b-a)*x + a
					float a = sampleDepthFirstHit - origin;

					float b = sampleDepth - origin;

					float x = (a) / (r - b + a);

					float sampleDepthLerped = lerp(sampleDepth, sampleDepthFirstHit, x);

					hit = true;

					hitTexCoord = lerp(rayPosition.xy, rayPositionFirstHit.xy, x);

					hitTexCoord = rayPosition.xy;

					////In front
					//if (sampleDepthFirstHit <= rayPositionFirstHit.z - rayStep.z*j/samples2)
					//{
					//	hit = false;
					//}

					break;
				}

				sampleDepthFirstHit = sampleDepth;
				rayPositionFirstHit = rayPosition;
			}

			//We haven't hit anything we can travel further
			if (!hit)
				continue;

			int3 hitCoordInt = int3(hitTexCoord.xy * resolution, 0);

			float4 albedoColor = TargetMap.Load(hitCoordInt);
			output.rgb = albedoColor.rgb;
			output.a = 1;

			//Fade out to the edges
			[branch]
			if (rayPosition.y > border2)
			{
				output.a = lerp(1, 0, (hitTexCoord.y - border2) * bordermulti);
			}
			else if (rayPosition.y < border)
			{
				output.a = lerp(0, 1, hitTexCoord.y * bordermulti);
			}
			[branch]
			if (rayPosition.x > border2)
			{
				output.a *= lerp(1, 0, (hitTexCoord.x - border2) * bordermulti);
			}
			else if (rayPosition.x < border)
			{
				output.a *= lerp(0, 1, hitTexCoord.x * bordermulti);
			}

			//Fade out to the front
			
			float fade = saturate(1 - reflectVector.z);
			//Coverage only: DeferredEnvironmentMap weights the reflection by roughness and fresnel, like the cubemap
			output.a *= fade;
			//output.rgb *= output.a;

			break;
		}
		startingDepth = rayPosition.z;
	}

	return output;
}

//float roughnessToConeAngle(float roughness)
//{
//    float specularPower = pow(2, 10 * (1-roughness) + 1);
//    // based on phong reflection model
//    const float xi = 0.244f;
//    float exponent = 1.0f / (specularPower + 1.0f);
//	/*
//	 * may need to try clamping very high exponents to 0.0f, test out on mirror surfaces first to gauge
//	 * return specularPower >= 8192 ? 0.0f : cos(pow(xi, exponent));
//	 */
//    return pow(xi, exponent); //cos(pow(xi, exponent));
//}


float Ign(float2 p) { return frac(52.9829189f * frac(dot(p, float2(0.06711056f, 0.00583715f)))); }

//Heitz 2018, visible GGX normals; v and result in tangent space (z = normal)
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

float SceneZ(float2 uv) { return DepthMap.Load(int3(uv * resolution, 0)).r * FarClip; }

//rgb = colour, a = coverage
float4 Trace(float3 origin, float3 dir, float jitter)
{
	const float maxDistance = 30;
	const int steps = 32;
	float len = maxDistance;
	if (dir.z > 0) len = min(len, (-origin.z - 0.05f) / dir.z * 0.98f);   //stop before the camera plane
	float4 h0 = mul(float4(origin, 1), Projection);
	float4 h1 = mul(float4(origin + dir * len, 1), Projection);
	//uv and 1/z are linear on screen
	float3 p0 = float3(h0.xy / h0.w * float2(0.5f, -0.5f) + 0.5f, 1 / h0.w);
	float3 p1 = float3(h1.xy / h1.w * float2(0.5f, -0.5f) + 0.5f, 1 / h1.w);
	float3 d = p1 - p0;
	float2 lim = (d.xy > 0 ? (1 - p0.xy) : -p0.xy) / (abs(d.xy) < 1e-6f ? 1e-6f : d.xy);
	d *= saturate(min(lim.x, lim.y));

	float prevT = 0;
	[loop]
	for (int i = 0; i < steps; i++)
	{
		float t = (i + jitter) / steps;
		t *= t;                          //short steps near the surface
		float3 p = p0 + d * t;
		float rayZ = 1 / p.z;
		float sceneZ = SceneZ(p.xy);
		float prevZ = 1 / (p0.z + d.z * prevT);
		float thick = 0.3 + abs(rayZ - prevZ);
		if (rayZ > sceneZ + 0.002f * sceneZ && rayZ - sceneZ < thick)
		{
			float lo = prevT, hi = t;
			[unroll]
			for (int j = 0; j < 6; j++)
			{
				float mid = 0.5f * (lo + hi);
				float3 q = p0 + d * mid;
				if (1 / q.z > SceneZ(q.xy) * 1.002f) hi = mid; else lo = mid;
			}
			float3 q = p0 + d * hi;
			if (1 / q.z - SceneZ(q.xy) < 0.3)
			{
				if (SceneZ(q.xy) > FarClip * 0.999f) return 0;
				float2 e = saturate(min(q.xy, 1 - q.xy) / border);
				float a = e.x * e.y * saturate(1 - dir.z);
				return float4(TargetMap.Load(int3(q.xy * resolution, 0)).rgb, a);
			}
		}
		prevT = t;
	}
	return 0;
}

float4 PixelShaderFunctionTAA(VertexShaderOutput input) : COLOR0
{
	int3 pixel = int3(input.Position.xy, 0);
	float4 normalData = NormalMap.Load(pixel);
	float roughness = normalData.a;
	[branch]
	if (normalData.x + normalData.y <= 0.001f || roughness > 0.8f) return 0;
	float3 n = normalize(decode(normalData.xyz));
	float linearDepth = DepthMap.Load(pixel).r;
	float3 pos = input.ViewRay * linearDepth;
	float3 v = normalize(-pos);
	float3 t = normalize(cross(abs(n.y) < 0.9f ? float3(0, 1, 0) : float3(1, 0, 0), n));
	float3 b = cross(n, t);
	float3 vt = float3(dot(v, t), dot(v, b), max(dot(v, n), 0.01f));
	float alpha = roughness * roughness;
	float frame = floor(fmod(Time * 60, 64));
	float2 fp = input.Position.xy + 5.588238f * frame;
	float3 origin = pos + n * (0.01f + 0.002f * -pos.z);

	int rays = roughness < 0.1f ? 1 : 1;
	float4 sum = 0;
	float sumw = 0;
	[loop]
	for (int i = 0; i < rays; i++)
	{
		float2 u = frac(float2(Ign(fp), Ign(fp.yx + 47.3f)) + i * float2(0.7548777f, 0.5698403f));
		u.x *= 0.9f;     //trim the lobe's tail
		float3 h = SampleVndf(vt, alpha, u);
		float3 r = reflect(-v, normalize(t * h.x + b * h.y + n * h.z));
		if (dot(r, n) <= 0) continue;
		float4 c = Trace(origin, r, frac(Ign(fp + 11.7f) + i * 0.618034f));
		float w = c.a / (1 + max(c.r, max(c.g, c.b)));
		sum += float4(c.rgb * w, 0);
		sum.a += c.a; 
		sumw += w;
	}
	if (sumw <= 0) return 0;
	return float4(sum.rgb / sumw, sum.a / rays * saturate((0.8f - roughness) / 0.2f));
}


////////////////////////////////////////////////////////////////////////////////////////////////////////////
//  TECHNIQUES
////////////////////////////////////////////////////////////////////////////////////////////////////////////


technique TAA
{
    pass Pass1
    {
        VertexShader = compile vs_5_0 VertexShaderFunction();
        PixelShader = compile ps_5_0 PixelShaderFunctionTAA();
    }
}

technique Default
{
    pass Pass1
    {
        VertexShader = compile vs_5_0 VertexShaderFunction();
        PixelShader = compile ps_4_0 PixelShaderFunction();
    }
}
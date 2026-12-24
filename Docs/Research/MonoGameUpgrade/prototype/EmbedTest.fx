float4 Tint = float4(1, 0.5, 0.25, 1);
struct V { float4 P : SV_Position; };
V VS(float3 p : POSITION) { V o; o.P = float4(p, 1); return o; }
float4 PS(V i) : SV_Target { return Tint; }
technique T { pass P { VertexShader = compile VSM VS(); PixelShader = compile PSM PS(); } }

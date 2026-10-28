// One-off bakes of procedural patterns into textures, so the per-pixel shaders sample instead of
// evaluating dozens of noise hashes every frame (see ProceduralBake.cs).
//   Pass 0  GroundMacro : Spooky Hollow ground, large-scale grass/dirt mix (R) and leaf cover (G)
//   Pass 1  GroundDetail: tiling grass variation (R), fallen leaves (G), leaf tint (B), dirt (A)
//   Pass 2  Clouds      : tiling cloud density for the night sky
//   Pass 3  Skin        : a pumpkin's skin noise in UV space (drawn with the shell mesh)
Shader "Hidden/PumpkinCarving/Bake"
{
    HLSLINCLUDE
    #include "PumpkinCommon.hlsl"

    float4 _BakeParams; // pass specific, see ProceduralBake.cs

    struct A { float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
    struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 posOS : TEXCOORD1; };

    // Full-target quad in [0,1]^2 under the ortho projection set by the caller.
    V vertQuad(A v)
    {
        V o;
        float3 w = TransformObjectToWorld(v.vertex.xyz);
        o.pos = TransformWorldToHClip(w);
        o.uv = w.xy;
        o.posOS = 0;
        return o;
    }

    // A mesh unwrapped into its UVs (same convention as the carve mask).
    V vertUV(A v)
    {
        V o;
        o.pos = TransformWorldToHClip(float3(v.uv, 0.0));
        o.uv = v.uv;
        o.posOS = v.vertex.xyz;
        return o;
    }

    // Value noise whose lattice wraps every `period` cells, so the baked tile repeats seamlessly.
    float PNoise2(float2 p, float period)
    {
        float2 i = floor(p);
        float2 f = frac(p);
        float2 u = f * f * (3.0 - 2.0 * f);
        float a = PC_Hash12(fmod(i, period));
        float b = PC_Hash12(fmod(i + float2(1, 0), period));
        float c = PC_Hash12(fmod(i + float2(0, 1), period));
        float d = PC_Hash12(fmod(i + float2(1, 1), period));
        return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
    }

    float PFbm2(float2 p, float period)
    {
        float s = 0.0, a = 0.5;
        [unroll] for (int i = 0; i < 4; i++) { s += a * PNoise2(p, period); p = p * 2.0 + 17.0; period *= 2.0; a *= 0.5; }
        return s;
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        Cull Off
        ZWrite Off
        ZTest Always

        Pass
        {
            Name "GroundMacro"
            HLSLPROGRAM
            #pragma vertex vertQuad
            #pragma fragment frag
            float4 frag(V i) : SV_Target
            {
                float2 xz = (i.uv - 0.5) * _BakeParams.x;
                return float4(PC_Fbm2(xz * 0.35), smoothstep(0.3, 0.6, PC_Fbm2(xz * 0.5)), 0, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "GroundDetail"
            HLSLPROGRAM
            #pragma vertex vertQuad
            #pragma fragment frag
            float4 frag(V i) : SV_Target
            {
                float tile = _BakeParams.y;
                float2 xz = i.uv * tile;
                float g = PFbm2(xz * 2.5, 2.5 * tile);
                float dirt = PNoise2(xz * 9.0, 9.0 * tile);
                float2 lc = xz * 9.0;
                float2 cell = fmod(floor(lc), 9.0 * tile);
                float2 jit = PC_Hash22(cell) - 0.5;
                float2 q = frac(lc) - 0.5 - jit * 0.5;
                float ang = PC_Hash12(cell + 7.0) * 6.28;
                q = float2(q.x * cos(ang) - q.y * sin(ang), q.x * sin(ang) + q.y * cos(ang));
                q.x *= 1.8;
                float leaf = step(0.955, PC_Hash12(cell)) * smoothstep(0.22, 0.12, length(q));
                return float4(g, leaf, PC_Hash12(cell + 3.0), dirt);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Clouds"
            HLSLPROGRAM
            #pragma vertex vertQuad
            #pragma fragment frag
            float4 frag(V i) : SV_Target
            {
                // One tile spans 8 units of the sky's cloud-plane coordinates.
                float2 cp = i.uv * 8.0;
                float c = PFbm2(cp * 1.25, 10.0) * 0.65 + PFbm2(cp * 3.75 + 11.0, 30.0) * 0.35;
                return float4(c, 0, 0, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Skin"
            HLSLPROGRAM
            #pragma vertex vertUV
            #pragma fragment frag
            float4 frag(V i) : SV_Target
            {
                float variant = _BakeParams.z;
                float3 p = i.posOS;
                float n1 = PC_Fbm3(p * 8.0 + variant * 13.7);
                float bl = PC_Fbm3(p * 23.0 + 3.1 + variant);
                float dents = PC_Noise3(p * 55.0);
                float2 uv = i.uv;
                float streak = PC_Noise2(float2(uv.x * 340.0, uv.y * 9.0)) * 0.65 + PC_Noise2(float2(uv.x * 900.0, uv.y * 3.0)) * 0.35;
                return float4(n1, bl, dents, streak);
            }
            ENDHLSL
        }
    }
}

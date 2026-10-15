// Writes into a pumpkin's carve mask (UV space). Brush footprints are evaluated in surface meters
// using the local metric of the shell, so a 3 mm knife stays 3 mm wide everywhere on the pumpkin.
//   Pass 0  Segment  : capsule stroke between two UV points
//   Pass 1  Polygon  : stencil/stamp polygon wrapped onto the shell
//   Pass 2  Downsample: max-filter of the cut channel for CPU island detection
//   Pass 3  TextureStamp: blends a full-canvas coverage texture (detected islands)
Shader "Hidden/PumpkinCarving/CarveBrush"
{
    Properties
    {
        _MainTex ("Source", 2D) = "black" {}
        [Enum(UnityEngine.Rendering.BlendOp)] _BlendOp ("Blend Op", Float) = 4
        [Enum(UnityEngine.Rendering.ColorWriteMask)] _ColorMask ("Color Mask", Float) = 15
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

    float4 _SegAB;        // A.xy, B.xy (B unwrapped relative to A)
    float4 _SegMetric;    // metric u, metric v, radius (m), edge softness (m)
    float4 _Value;        // target value per channel
    float _Profile;       // 0 flat, 1 bowl, 2 soft dot
    float _BlendOp;       // UnityEngine.Rendering.BlendOp (3 = Min, 4 = Max)

    float4 _Poly[128];    // two points per entry
    float _PolyCount;
    float4 _DesignCenter; // center uv.xy, cos, sin
    float4 _DesignParams; // Rxz, Rm, scale, aa width (m)

    float WrapDelta(float d) { return d - round(d); }

    struct A { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
    struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

    V vertQuad(A v)
    {
        V o;
        float3 world = TransformObjectToWorld(v.vertex.xyz);
        o.pos = TransformWorldToHClip(world);
        o.uv = world.xy;
        return o;
    }

    float2 PolyPoint(int k)
    {
        float4 e = _Poly[k >> 1];
        return (k & 1) ? e.zw : e.xy;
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
            Name "Segment"
            BlendOp [_BlendOp]
            Blend One One
            ColorMask [_ColorMask]

            HLSLPROGRAM
            #pragma vertex vertQuad
            #pragma fragment frag

            float4 frag(V i) : SV_Target
            {
                float2 a = _SegAB.xy;
                float2 b = _SegAB.zw;
                float2 metric = _SegMetric.xy;
                float2 p = float2(WrapDelta(i.uv.x - a.x) * metric.x, (i.uv.y - a.y) * metric.y);
                float2 ab = float2((b.x - a.x) * metric.x, (b.y - a.y) * metric.y);
                float t = saturate(dot(p, ab) / max(dot(ab, ab), 1e-12));
                float d = length(p - ab * t);
                float r = _SegMetric.z;
                float edge = saturate((r - d) / max(_SegMetric.w, 1e-5) + 0.5);
                float cov = edge;
                if (_Profile > 0.5 && _Profile < 1.5)
                {
                    float x = saturate(d / r);
                    cov = sqrt(saturate(1.0 - x * x)) * edge;
                }
                else if (_Profile >= 1.5)
                {
                    cov = smoothstep(r, r * 0.3, d);
                }
                // Max blending: value * coverage. Min blending (erase): 1 - coverage * (1 - value).
                if (_BlendOp > 3.5 && _BlendOp < 4.5) return _Value * cov;
                return 1.0 - cov * (1.0 - _Value);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Polygon"
            BlendOp [_BlendOp]
            Blend One One
            ColorMask [_ColorMask]

            HLSLPROGRAM
            #pragma vertex vertQuad
            #pragma fragment frag

            float4 frag(V i) : SV_Target
            {
                float rxz = _DesignParams.x, rm = _DesignParams.y, scale = _DesignParams.z;
                float theta = i.uv.y * PI;
                float thetaC = _DesignCenter.y * PI;
                float st = max(sin(theta), 0.05);
                float du = WrapDelta(i.uv.x - _DesignCenter.x);
                float2 m = float2(du * TWO_PI * rxz * st, (thetaC - theta) * rm);
                float c = _DesignCenter.z, s = _DesignCenter.w;
                float2 q = float2(c * m.x + s * m.y, -s * m.x + c * m.y) / scale;

                int n = (int)_PolyCount;
                float minD2 = 1e9;
                int wind = 0;
                [loop] for (int k = 0; k < n; k++)
                {
                    float2 pa = PolyPoint(k);
                    float2 pb = PolyPoint(k + 1 == n ? 0 : k + 1);
                    float2 e = pb - pa;
                    float2 w = q - pa;
                    float t = saturate(dot(w, e) / max(dot(e, e), 1e-12));
                    float2 dv = w - e * t;
                    minD2 = min(minD2, dot(dv, dv));
                    bool up = pa.y <= q.y;
                    bool down = pb.y > q.y;
                    float cr = e.x * w.y - e.y * w.x;
                    if (up && down && cr > 0.0) wind++;
                    if (!up && !down && cr < 0.0) wind--;
                }
                float sd = sqrt(minD2) * scale * (wind != 0 ? 1.0 : -1.0);
                float cov = saturate(sd / max(_DesignParams.w, 1e-5) + 0.5);
                if (_BlendOp > 3.5 && _BlendOp < 4.5) return _Value * cov;
                return 1.0 - cov * (1.0 - _Value);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Downsample"
            Blend Off
            ColorMask RGBA

            HLSLPROGRAM
            #pragma vertex vertBlit
            #pragma fragment frag
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_point_clamp);
            float4 _MainTex_TexelSize;
            float4 _DownsampleTexel; // xy = destination texel size

            V vertBlit(A v)
            {
                V o;
                o.pos = TransformObjectToHClip(v.vertex.xyz);
                o.uv = v.uv;
                return o;
            }

            float4 frag(V i) : SV_Target
            {
                // Max of the cut channel over the destination texel footprint (2x2 source texels).
                float2 h = _MainTex_TexelSize.xy * 0.5;
                float r = 0.0;
                r = max(r, SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_point_clamp, i.uv + float2(-h.x, -h.y), 0).r);
                r = max(r, SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_point_clamp, i.uv + float2(h.x, -h.y), 0).r);
                r = max(r, SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_point_clamp, i.uv + float2(-h.x, h.y), 0).r);
                r = max(r, SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_point_clamp, i.uv + float2(h.x, h.y), 0).r);
                return float4(r, r, r, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "TextureStamp"
            BlendOp [_BlendOp]
            Blend One One
            ColorMask [_ColorMask]

            HLSLPROGRAM
            #pragma vertex vertQuad
            #pragma fragment frag
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_linear_clamp);

            float4 frag(V i) : SV_Target
            {
                float cov = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_linear_clamp, i.uv, 0).r;
                if (_BlendOp > 3.5 && _BlendOp < 4.5) return _Value * cov;
                return 1.0 - cov * (1.0 - _Value);
            }
            ENDHLSL
        }
    }
}

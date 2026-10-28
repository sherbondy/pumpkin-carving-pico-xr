// Spatial UI surface: rounded rectangle (SDF) with gradient fill, rim, hover/selected glow,
// drifting spectral mist and an optional tinted icon. Premultiplied alpha output so panels
// composite correctly over passthrough.
Shader "PumpkinCarving/UIPanel"
{
    Properties
    {
        [NoScaleOffset] _Icon ("Icon", 2D) = "white" {}
        _Size ("Size (w, h, pad, radius)", Vector) = (0.1, 0.05, 0.01, 0.01)
        _Top ("Fill Top", Color) = (0.16, 0.08, 0.22, 0.92)
        _Bottom ("Fill Bottom", Color) = (0.07, 0.03, 0.11, 0.92)
        _Rim ("Rim", Color) = (1, 0.55, 0.15, 0.6)
        _Glow ("Glow (rgb, a = amount)", Color) = (1, 0.5, 0.1, 0)
        _IconColor ("Icon Color", Color) = (1, 1, 1, 0)
        _IconRect ("Icon Rect (x, y, w, h) in uv", Vector) = (0.25, 0.25, 0.5, 0.5)
        _Params ("Params (rimWidth, mist, press, opacity)", Vector) = (0.0015, 0, 0, 1)
        _GlowWidth ("Glow Width (m)", Float) = 0.004
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+100" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "PumpkinCommon.hlsl"

            TEXTURE2D(_Icon);
            SAMPLER(sampler_Icon);
            CBUFFER_START(UnityPerMaterial)
                float4 _Size, _Top, _Bottom, _Rim, _Glow, _IconColor, _IconRect, _Params;
                float _GlowWidth;
            CBUFFER_END

            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 posWS : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };

            V vert(A v)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.uv = v.uv;
                return o;
            }

            float RoundBox(float2 p, float2 b, float r)
            {
                float2 q = abs(p) - b + r;
                return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
            }

            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 size = _Size.xy;
                float pad = _Size.z;
                float2 full = size + pad * 2.0;
                float2 p = (i.uv - 0.5) * full;
                float d = RoundBox(p, size * 0.5, _Size.w);
                float aa = max(fwidth(d), 1e-5);
                float inside = saturate(0.5 - d / aa);

                float2 suv = saturate(p / size + 0.5);
                float4 fill = lerp(_Bottom, _Top, suv.y);
                // Drifting spectral mist inside panels.
                if (_Params.y > 0.0)
                {
                    float t = PC_Time();
                    float m = PC_Fbm2(suv * float2(3.0, 2.0) * (size.x / 0.3) + float2(t * 0.05, t * 0.02));
                    fill.rgb += float3(0.35, 0.18, 0.5) * smoothstep(0.45, 0.9, m) * 0.25 * _Params.y;
                }
                fill.rgb *= 1.0 - _Params.z * 0.25;

                float rimW = _Params.x;
                float rim = saturate(1.0 - abs(d + rimW * 0.5) / rimW) * inside;
                float3 col = lerp(fill.rgb, _Rim.rgb, rim * _Rim.a);
                float a = max(fill.a * inside, rim * _Rim.a);

                // Icon, composited premultiplied over the fill. Sampled outside any branch with
                // explicit gradients: sampling inside a per-pixel branch gives garbage derivatives
                // along the icon rect's edge, which picked a blurry mip and drew a pale outline.
                float2 iuv = (p / size + 0.5 - _IconRect.xy) / _IconRect.zw;
                float4 ic = SAMPLE_TEXTURE2D_GRAD(_Icon, sampler_Icon, iuv, ddx(iuv), ddy(iuv));
                float inRect = step(0.0, iuv.x) * step(0.0, iuv.y) * step(iuv.x, 1.0) * step(iuv.y, 1.0);
                float ia = ic.a * _IconColor.a * inRect * inside;
                float3 pm = ic.rgb * _IconColor.rgb * ia + col * a * (1.0 - ia);
                a = ia + a * (1.0 - ia);

                // Outer glow (hover / selected): follows the rounded edge and fades to exactly zero
                // well inside the quad, so it never shows the quad's square edge or spills onto
                // neighbouring buttons.
                float reach = clamp(_GlowWidth, 1e-4, pad * 0.85);
                float t = saturate(max(d, 0.0) / reach);
                float glow = _Glow.a * (1.0 - t) * (1.0 - t) * exp(-t * 2.0) * (1.0 - inside);
                float3 outCol = pm + _Glow.rgb * glow;
                float outA = a + glow * 0.6;
                return half4(outCol, saturate(outA)) * _Params.w;
            }
            ENDHLSL
        }
    }
}

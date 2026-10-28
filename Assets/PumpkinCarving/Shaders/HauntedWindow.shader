// Gothic window for the haunted house: an arched pane with stone mullions, dark glass that catches
// the moon, or warm flickering candlelight from inside. With _Reveal > 0 a figure stands behind
// the glass, a black silhouette against the light (R) with glowing eyes (G).
Shader "PumpkinCarving/HauntedWindow"
{
    Properties
    {
        _LightColor ("Light Color", Color) = (1, 0.58, 0.16, 1)
        _Light ("Light (0 dark .. 1 lit)", Range(0, 1.5)) = 0
        _Size ("Size (w, h m)", Vector) = (1, 1.8, 0, 0)
        _Sil ("Silhouette (R body, G eyes)", 2D) = "black" {}
        _SilOffset ("Silhouette Offset (uv)", Vector) = (0, 0, 0, 0)
        _Reveal ("Silhouette Reveal", Range(0, 1)) = 0
        _EyeColor ("Eye Color", Color) = (1, 0.15, 0.05, 1)
        _RevealAffected ("Clipped By Reveal", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+50" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "PumpkinCommon.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _LightColor, _Size, _SilOffset, _EyeColor;
                float _Light, _Reveal, _RevealAffected;
            CBUFFER_END
            TEXTURE2D(_Sil);
            SAMPLER(sampler_Sil);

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

            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 revealGlow = _RevealAffected > 0.5 ? PC_Reveal(i.posWS) : 0;
                float w = _Size.x, h = _Size.y;
                float2 p = float2((i.uv.x - 0.5) * w, i.uv.y * h);
                // Pointed (gothic) arch: two circles of radius w meeting at the apex.
                float springLine = h - w * 0.87;
                float inArch = p.y < springLine ? 1.0 :
                    step(distance(p, float2(-w * 0.5, springLine)), w) * step(distance(p, float2(w * 0.5, springLine)), w);
                clip(inArch - 0.5);
                // Stone frame and mullions (a centre post and a transom).
                float aw = fwidth(p.x) * 1.5;
                float edge = min(min(p.x + w * 0.5, w * 0.5 - p.x), p.y);
                if (p.y >= springLine)
                    edge = min(edge, min(w - distance(p, float2(-w * 0.5, springLine)), w - distance(p, float2(w * 0.5, springLine))));
                float frame = 1.0 - smoothstep(w * 0.07, w * 0.07 + aw, edge);
                float mull = 1.0 - smoothstep(w * 0.025, w * 0.025 + aw, abs(p.x));
                mull = max(mull, 1.0 - smoothstep(w * 0.025, w * 0.025 + aw, abs(p.y - h * 0.42)));
                float bars = saturate(frame + mull);

                // Unlit glass: near black, a cold sheen of moonlight towards the top.
                float3 glass = float3(0.012, 0.015, 0.03) + float3(0.05, 0.06, 0.1) * smoothstep(0.3, 1.0, i.uv.y) * (0.6 + 0.4 * PC_Noise2(i.uv * float2(3, 9)));
                // Candlelight: warmer and brighter low down, gently uneven.
                float glow = (0.75 + 0.5 * (1.0 - i.uv.y)) * (0.85 + 0.15 * PC_Noise2(i.uv * 6.0 + PC_Time() * 0.5));
                float3 lit = _LightColor.rgb * glow * 2.2;
                float light = saturate(_Light);
                float3 col = lerp(glass, lit, light);

                // The figure: interior box below the arch's apex.
                float2 suv = (i.uv - _SilOffset.xy) * float2(1.0, 1.06);
                float4 sil = SAMPLE_TEXTURE2D(_Sil, sampler_Sil, suv);
                float inBox = step(0.0, suv.x) * step(suv.x, 1.0) * step(0.0, suv.y) * step(suv.y, 1.0);
                float body = sil.r * inBox * _Reveal;
                col = lerp(col, glass * 0.3, body * (0.35 + 0.62 * light));
                col += _EyeColor.rgb * sil.g * inBox * _Reveal * (0.4 + 1.6 * light);

                col = lerp(col, float3(0.02, 0.02, 0.025), bars);
                col = PC_ApplyFog(col, i.posWS, GetCameraPositionWS());
                return half4(PC_Tonemap(col) + revealGlow, 1.0);
            }
            ENDHLSL
        }
    }
}

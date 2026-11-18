// Inside wall of the pumpkin (and the flesh faces of carved-out chunks).
// Lit mostly by the candle; clipped wherever the shell has been cut through.
Shader "PumpkinCarving/PumpkinFlesh"
{
    Properties
    {
        [NoScaleOffset] _CarveMask ("Carve Mask", 2D) = "black" {}
        _Shape ("Shape (Rxz, Ry, Thickness, Rm)", Vector) = (0.145, 0.116, 0.022, 0.116)
        _CandlePosWS ("Candle (xyz pos, w intensity)", Vector) = (0, 0, 0, 0)
        _CandleColor ("Candle Color", Color) = (1, 0.55, 0.2, 1)
        _InteriorOcclusion ("Interior Ambient Occlusion", Range(0, 1)) = 0.22
        [Toggle(_CHUNK)] _Chunk ("Is Chunk", Float) = 0
        [Toggle(_VOLUME)] _Volume ("Volumetric carving", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ _CHUNK _VOLUME
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_instancing
            #include "PumpkinCommon.hlsl"

            TEXTURE2D(_CarveMask);
            SAMPLER(sampler_CarveMask);
            TEXTURE3D(_CarveVol);
            SAMPLER(sampler_CarveVol);

            CBUFFER_START(UnityPerMaterial)
                float4 _Shape;
                float4 _CandlePosWS;
                float4 _CandleColor;
                float _InteriorOcclusion;
                float _RevealAffected;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float3 positionOS : TEXCOORD3;
                float3 viewWS : TEXCOORD4;
                float4 color : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = v.uv;
                o.positionOS = v.positionOS.xyz;
                o.viewWS = GetCameraPositionWS() - p.positionWS;
                o.color = v.color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 posWS = i.positionWS;
                float3 N = normalize(i.normalWS);
                float3 V = normalize(i.viewWS);

            #ifdef _CHUNK
                // Chunk walls carry depth-through-wall in vertex colour r (0 = outer rind edge).
                float depth = i.color.r;
                float3 albedo = PC_FleshAlbedo(depth, i.uv, i.positionOS);
                float3 rindCol = float3(0.70, 0.17, 0.012);
                albedo = lerp(albedo, rindCol, 1.0 - smoothstep(0.03, 0.08, depth));
                float occl = 1.0;
            #else
            #ifdef _VOLUME
                // The inner wall is gone wherever the innermost layer of the wall has been cut away.
                clip(SAMPLE_TEXTURE3D_LOD(_CarveVol, sampler_CarveVol, float3(i.uv, 0.975), 0).r - 0.5);
            #else
                float4 m = SAMPLE_TEXTURE2D_LOD(_CarveMask, sampler_CarveMask, i.uv, 0);
                clip(0.5 - smoothstep(0.3, 0.7, m.r));
            #endif
                // Scraped inner wall: pale, fibrous, with a few clinging strands.
                float fib = PC_Fbm3(i.positionOS * 60.0);
                float strands = smoothstep(0.55, 0.85, PC_Fbm2(float2(i.uv.x * 90.0 + i.uv.y * 10.0, i.uv.y * 30.0)));
                float3 albedo = lerp(float3(0.95, 0.52, 0.12), float3(0.90, 0.36, 0.05), fib);
                albedo = lerp(albedo, float3(0.80, 0.25, 0.02), strands * 0.6);
                // Seeds pooled near the bottom.
                float2 sc = float2(i.uv.x * 90.0, i.uv.y * 40.0);
                float seed = step(0.88, PC_Hash12(floor(sc))) * smoothstep(0.32, 0.12, length(frac(sc) - 0.5)) * smoothstep(0.72, 0.9, i.uv.y);
                albedo = lerp(albedo, float3(0.95, 0.88, 0.62), seed);
                float occl = _InteriorOcclusion;
            #endif

                float3 col = PC_MainLight(posWS, N, V, albedo, 0.5, 0.03, 0.5, float3(1, 0.4, 0.1)) * 0.75;
                col += PC_Ambient(N) * albedo * occl;

                // Candle inside the pumpkin.
                float3 L = _CandlePosWS.xyz - posWS;
                float d2 = dot(L, L);
                float3 Ld = L * rsqrt(max(d2, 1e-6));
                float nl = saturate(dot(N, Ld) * 0.7 + 0.3);
                float att = 1.0 / (1.0 + d2 * 70.0);
                float3 candle = _CandleColor.rgb * _CandlePosWS.w;
                col += albedo * candle * nl * att * 3.2;
                // Subsurface warmth near the light.
                col += candle * float3(1.0, 0.45, 0.08) * att * 0.35;

            #ifdef _CHUNK
                col += PC_JackLight(posWS, N) * albedo;
                col += PC_PointLights(posWS, N, albedo);
            #endif
                col = PC_ApplyFog(col, posWS, posWS + i.viewWS);
                if (_RevealAffected > 0.5) col += PC_Reveal(posWS);
                return half4(PC_Tonemap(col), 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ColorMask 0

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile_instancing
            #include "PumpkinCommon.hlsl"
            float3 _LightDirection;
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 vertShadow(A v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
                float3 nWS = TransformObjectToWorldNormal(v.normalOS);
                float4 cs = TransformWorldToHClip(ApplyShadowBias(posWS, nWS, _LightDirection));
            #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
            #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                return cs;
            }
            half4 fragShadow() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}

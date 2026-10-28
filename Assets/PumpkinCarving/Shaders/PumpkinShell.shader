// Outer skin of a carvable pumpkin.
//
// The carve state lives in a UV-space mask (R = cut through, G = carved depth, B = stencil guide).
// Instead of re-meshing, this shader ray-marches the view ray through the wall thickness as a
// height field. That gives real-looking cut walls (orange rind on top, pale flesh below),
// gouged relief floors that glow when lit from inside, and see-through holes, all at a fixed
// cost that is only paid near carved areas.
Shader "PumpkinCarving/PumpkinShell"
{
    Properties
    {
        [NoScaleOffset] _CarveMask ("Carve Mask", 2D) = "black" {}
        [NoScaleOffset] _SkinBake ("Skin Noise (baked)", 2D) = "grey" {}
        _Shape ("Shape (Rxz, Ry, Thickness, Rm)", Vector) = (0.145, 0.116, 0.022, 0.116)
        _CandlePosWS ("Candle (xyz pos, w intensity)", Vector) = (0, 0, 0, 0)
        _CandleColor ("Candle Color", Color) = (1, 0.55, 0.2, 1)
        _Variant ("Colour Variant", Float) = 0
        _Tint ("Tint", Color) = (1, 1, 1, 1)
        [Toggle(_CHUNK)] _Chunk ("Is Chunk (no carving)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "PumpkinCommon.hlsl"

        TEXTURE2D(_CarveMask);
        SAMPLER(sampler_CarveMask);
        TEXTURE2D(_SkinBake);
        SAMPLER(sampler_SkinBake);

        CBUFFER_START(UnityPerMaterial)
            float4 _CarveMask_TexelSize;
            float4 _Shape;
            float4 _CandlePosWS;
            float4 _CandleColor;
            float4 _Tint;
            float _Variant;
            float _RevealAffected;
        CBUFFER_END

        float4 PC_Mask(float2 uv, float lod)
        {
            return SAMPLE_TEXTURE2D_LOD(_CarveMask, sampler_CarveMask, uv, lod);
        }

        // Depth of the carved surface at uv as a fraction of wall thickness (>1 = through).
        float PC_CarveHeight(float2 uv)
        {
            float4 m = PC_Mask(uv, 0);
            float cut = smoothstep(0.3, 0.7, m.r);
            return lerp(m.g * 0.85, 1.35, cut);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local _CHUNK
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                float2 metric : TEXCOORD1;
                float4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 tangentWS : TEXCOORD2;
                float2 uv : TEXCOORD3;
                float2 metric : TEXCOORD4;
                float3 positionOS : TEXCOORD5;
                float3 viewWS : TEXCOORD6;
                float groove : TEXCOORD7;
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
                VertexNormalInputs n = GetVertexNormalInputs(v.normalOS, v.tangentOS);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = n.normalWS;
                o.tangentWS = float4(n.tangentWS, v.tangentOS.w * GetOddNegativeScale());
                o.uv = v.uv;
                // Object scale converts metric (local meters) to world meters.
                float s = length(float3(UNITY_MATRIX_M[0].x, UNITY_MATRIX_M[1].x, UNITY_MATRIX_M[2].x));
                o.metric = max(v.metric * s, 1e-4);
                o.positionOS = v.positionOS.xyz;
                o.viewWS = GetCameraPositionWS() - p.positionWS;
                o.groove = v.color.r;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float3 posWS = i.positionWS;
                float3 V = normalize(i.viewWS);
                float3 N = normalize(i.normalWS);
                float3 T = normalize(i.tangentWS.xyz - N * dot(N, i.tangentWS.xyz));
                float3 B = normalize(cross(N, T) * i.tangentWS.w);
                float s = length(float3(UNITY_MATRIX_M[0].x, UNITY_MATRIX_M[1].x, UNITY_MATRIX_M[2].x));
                float thickness = _Shape.z * s;

                float2 uv = i.uv;
                float4 m0 = PC_Mask(uv, 0);
                bool carvedHit = false;
                float hitDepth = 0;
                float2 hitUV = uv;
                float3 nTS = float3(0, 0, 1);

            #ifndef _CHUNK
                float3 Vts = float3(dot(V, T), dot(V, B), dot(V, N));
                float vz = max(Vts.z, 0.18);
                float2 offUV = (-Vts.xy / vz * thickness) / i.metric;

                // Only march where carving exists within reach of the ray (coarse mip test).
                float reach = max(abs(offUV.x) * _CarveMask_TexelSize.z, abs(offUV.y) * _CarveMask_TexelSize.w) + 3.0;
                float4 mN = PC_Mask(uv + offUV * 0.5, log2(reach) + 0.5);
                if (m0.r + m0.g + mN.r + mN.g > 0.0015)
                {
                    float h0 = PC_CarveHeight(uv);
                    if (h0 > 0.002)
                    {
                        // More steps when the ray travels far across the mask (grazing angles).
                        int steps = (int)clamp(reach * 0.35, 16.0, 56.0);
                        float prevD = 0.0;
                        bool found = false;
                        [loop] for (int k = 1; k <= steps; k++)
                        {
                            float d = (k / (float)steps) * 1.12;
                            float h = PC_CarveHeight(uv + offUV * d);
                            if (d >= h)
                            {
                                float lo = prevD, hi = d;
                                [unroll] for (int r = 0; r < 5; r++)
                                {
                                    float mid = (lo + hi) * 0.5;
                                    if (mid >= PC_CarveHeight(uv + offUV * mid)) hi = mid; else lo = mid;
                                }
                                hitDepth = hi;
                                found = true;
                                break;
                            }
                            prevD = d;
                        }
                        if (!found || hitDepth >= 1.0)
                            discard;

                        carvedHit = true;
                        hitUV = uv + offUV * hitDepth;
                        float2 e = 1.25 * _CarveMask_TexelSize.xy;
                        float hx = PC_CarveHeight(hitUV + float2(e.x, 0)) - PC_CarveHeight(hitUV - float2(e.x, 0));
                        float hy = PC_CarveHeight(hitUV + float2(0, e.y)) - PC_CarveHeight(hitUV - float2(0, e.y));
                        float2 slope = float2(hx / (2.0 * e.x * i.metric.x), hy / (2.0 * e.y * i.metric.y)) * thickness;
                        nTS = normalize(float3(slope, 1.0));
                    }
                }
            #endif

                float3 candle = _CandleColor.rgb * _CandlePosWS.w;
                float3 albedo;
                float rough, f0, wrap, ao;
                float3 Ns;
                float3 emission = 0;

                if (carvedHit)
                {
                    Ns = normalize(T * nTS.x + B * nTS.y + N * nTS.z);
                    float rind = 1.0 - smoothstep(0.03, 0.075, hitDepth);
                    float3 flesh = PC_FleshAlbedo(hitDepth, hitUV, i.positionOS);
                    float3 rindCol = PC_SkinAlbedo(hitUV, i.groove, SAMPLE_TEXTURE2D(_SkinBake, sampler_SkinBake, hitUV)) * float3(0.85, 0.75, 0.55);
                    albedo = lerp(flesh, rindCol, rind);
                    rough = 0.42;
                    f0 = 0.03;
                    wrap = 0.65;
                    float wall = saturate((1.0 - nTS.z) * 1.6);
                    ao = lerp(1.0, 0.45, saturate(hitDepth) * wall);
                    // Light through the remaining wall (relief floors) and candle light on the cut walls.
                    float trans = PC_ShellTransmission(hitDepth);
                    float3 hitWS = posWS - N * hitDepth * thickness;
                    float3 Lc = normalize(_CandlePosWS.xyz - hitWS);
                    float facing = saturate(dot(Ns, Lc) * 0.6 + 0.4);
                    float wallLight = pow(saturate(hitDepth), 1.6) * facing;
                    float3 glowTint = lerp(float3(1.0, 0.42, 0.06), float3(1.0, 0.72, 0.30), saturate(hitDepth));
                    emission = candle * glowTint * (trans * (1.0 - wall) * 1.25 + wallLight * 0.85 * albedo * 1.6);
                }
                else
                {
                    float4 skin = SAMPLE_TEXTURE2D(_SkinBake, sampler_SkinBake, uv);
                    albedo = PC_SkinAlbedo(uv, i.groove, skin);
                    // Stencil transfer marks (pounced pin pricks + marker).
                    float guide = saturate(m0.b * 1.4);
                    albedo = lerp(albedo, float3(0.035, 0.018, 0.012), guide * 0.88);
                    rough = lerp(0.42, 0.65, guide);
                    f0 = 0.04;
                    wrap = 0.3;
                    ao = lerp(1.0, 0.5, smoothstep(0.45, 1.0, i.groove));
                    Ns = PC_PerturbNormal(N, posWS, PC_SkinHeight(skin) * s);
                    emission = candle * PC_ShellTransmission(0.0) * float3(1.0, 0.4, 0.08);
                }

                albedo *= _Tint.rgb;
                float3 col = PC_MainLight(posWS, Ns, V, albedo, rough, f0, wrap, float3(1.0, 0.32, 0.08));
                col += PC_Ambient(Ns) * albedo * ao;
                col += PC_PointLights(posWS, Ns, albedo);
                // Waxy rim sheen picks up the environment.
                float fres = pow(1.0 - saturate(dot(Ns, V)), 4.0);
                col += PC_Ambient(reflect(-V, Ns)) * fres * (carvedHit ? 0.1 : 0.25) * ao;
            #ifdef _CHUNK
                col += PC_JackLight(posWS, Ns) * albedo;
            #endif
                col += emission;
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
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma shader_feature_local _CHUNK
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            float3 _LightDirection;
            float3 _LightPosition;

            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct VOut { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            VOut vertShadow(A v)
            {
                VOut o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
                float3 nWS = TransformObjectToWorldNormal(v.normalOS);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 ld = normalize(_LightPosition - posWS);
            #else
                float3 ld = _LightDirection;
            #endif
                float4 cs = TransformWorldToHClip(ApplyShadowBias(posWS, nWS, ld));
            #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
            #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                o.positionCS = cs;
                o.uv = v.uv;
                return o;
            }

            half4 fragShadow(VOut i) : SV_Target
            {
            #ifndef _CHUNK
                clip(0.5 - smoothstep(0.3, 0.7, PC_Mask(i.uv, 0).r));
            #endif
                return 0;
            }
            ENDHLSL
        }
    }
}

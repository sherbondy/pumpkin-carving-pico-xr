// General purpose lit material for props and the immersive environment.
// Procedural patterns replace textures (the app ships no texture assets), every surface receives
// the jack-o'-lantern projections, and immersive-only geometry is clipped by the reveal sphere.
Shader "PumpkinCarving/EnvLit"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.5, 0.5, 0.5, 1)
        _Rough ("Roughness", Range(0.05, 1)) = 0.7
        _F0 ("Specular F0", Range(0, 1)) = 0.04
        _Wrap ("Wrap Diffuse", Range(0, 1)) = 0.1
        [HDR] _Emission ("Emission", Color) = (0, 0, 0, 0)
        [Enum(None,0,Wood,1,Stone,2,Bark,3,Ground,4,Wax,5,Metal,6,Leaf,7,Cloth,8,Rings,9)] _Pattern ("Pattern", Float) = 0
        _PatternScale ("Pattern Scale", Float) = 1
        _Translucency ("Translucency", Range(0, 2)) = 0
        _JackReceive ("Receive Jack Light", Range(0, 2)) = 1
        _RevealAffected ("Clipped By Reveal", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "PumpkinCommon.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor;
            float4 _Emission;
            float _Rough, _F0, _Wrap, _Pattern, _PatternScale, _Translucency, _JackReceive, _RevealAffected;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_instancing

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
                float4 color : TEXCOORD3;
                float3 positionOS : TEXCOORD4;
                float3 viewWS : TEXCOORD5;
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
                o.color = v.color;
                o.positionOS = v.positionOS.xyz;
                o.viewWS = GetCameraPositionWS() - p.positionWS;
                return o;
            }

            void Pattern(int mode, float3 pOS, float3 pWS, float3 n, float2 uv, inout float3 albedo, inout float rough, out float h)
            {
                h = 0;
                float s = _PatternScale;
                if (mode == 1) // wood planks / turned wood
                {
                    float pz = pOS.z * 6.5 * s;
                    float plank = floor(pz);
                    float pr = PC_Hash12(float2(plank, 3.1));
                    float grain = PC_Fbm2(float2(pOS.x * 2.2 * s + pr * 17.0, pOS.z * 90.0 * s + pOS.y * 90.0 * s + PC_Noise2(pOS.xz * 3.0 * s) * 3.0));
                    float fine = PC_Noise2(float2(pOS.x * 9.0 * s, pOS.z * 400.0 * s + pr * 40.0));
                    float gap = smoothstep(0.0, 0.025, frac(pz)) * smoothstep(1.0, 0.975, frac(pz));
                    albedo *= lerp(0.72, 1.16, grain) * lerp(0.85, 1.1, pr) * lerp(0.92, 1.05, fine);
                    albedo *= lerp(0.35, 1.0, gap);
                    h = grain * 0.0004 + fine * 0.0001 - (1.0 - gap) * 0.0015;
                    rough = lerp(rough, rough * 0.85, grain);
                }
                else if (mode == 2) // stone
                {
                    float f = PC_Fbm3(pWS * 6.0 * s);
                    float sp = PC_Noise3(pWS * 60.0 * s);
                    albedo *= lerp(0.65, 1.2, f) * lerp(0.9, 1.08, sp);
                    float moss = smoothstep(0.55, 0.9, n.y) * smoothstep(0.45, 0.65, PC_Fbm3(pWS * 3.0 * s + 7.0));
                    albedo = lerp(albedo, float3(0.06, 0.09, 0.03), moss * 0.8);
                    h = f * 0.004 + sp * 0.0006;
                }
                else if (mode == 3) // bark
                {
                    float a = atan2(pOS.z, pOS.x);
                    float ridges = PC_Noise2(float2(a * 6.0 * s, pOS.y * 3.0 * s + PC_Noise2(float2(a * 3.0, pOS.y)) * 1.5));
                    float cracks = smoothstep(0.35, 0.15, ridges);
                    albedo *= lerp(1.05, 0.35, cracks) * lerp(0.85, 1.1, PC_Noise3(pOS * 9.0 * s));
                    h = ridges * 0.008;
                }
                else if (mode == 4) // ground: grass, dirt, fallen leaves
                {
                    float f = PC_Fbm2(pWS.xz * 0.35 * s);
                    float g = PC_Fbm2(pWS.xz * 2.4 * s + 3.0);
                    float3 grass = float3(0.045, 0.07, 0.03) * lerp(0.7, 1.3, g);
                    float3 dirt = float3(0.09, 0.06, 0.04) * lerp(0.7, 1.2, PC_Noise2(pWS.xz * 9.0 * s));
                    float3 col = lerp(grass, dirt, smoothstep(0.4, 0.7, f + (g - 0.5) * 0.3));
                    float2 lc = pWS.xz * 9.0 * s;
                    float2 cell = floor(lc);
                    float2 jit = PC_Hash22(cell) - 0.5;
                    float2 q = frac(lc) - 0.5 - jit * 0.5;
                    float ang = PC_Hash12(cell + 7.0) * 6.28;
                    q = float2(q.x * cos(ang) - q.y * sin(ang), q.x * sin(ang) + q.y * cos(ang));
                    q.x *= 1.8;
                    float leaf = step(0.955, PC_Hash12(cell)) * smoothstep(0.22, 0.12, length(q)) * smoothstep(0.3, 0.6, PC_Fbm2(pWS.xz * 0.5));
                    float3 leafCol = lerp(float3(0.16, 0.05, 0.015), float3(0.22, 0.12, 0.02), PC_Hash12(cell + 3.0));
                    albedo *= lerp(col, leafCol, leaf);
                    h = (g * 0.01 + leaf * 0.002);
                    rough = 0.9;
                }
                else if (mode == 5) // wax
                {
                    float w = PC_Noise3(pOS * 70.0 * s);
                    albedo *= lerp(0.92, 1.04, w);
                    h = w * 0.0002;
                }
                else if (mode == 6) // aged metal
                {
                    float r = PC_Fbm3(pWS * 14.0 * s);
                    albedo = lerp(albedo, float3(0.12, 0.05, 0.02), smoothstep(0.5, 0.75, r) * 0.7);
                    rough = lerp(rough, 0.85, smoothstep(0.5, 0.75, r));
                    h = r * 0.0005;
                }
                else if (mode == 7) // leaf / vine
                {
                    float vein = abs(frac(uv.x * 6.0 * s) - 0.5);
                    albedo *= lerp(0.75, 1.1, smoothstep(0.02, 0.1, vein)) * lerp(0.8, 1.1, PC_Noise2(uv * 12.0));
                    h = vein * 0.0004;
                }
                else if (mode == 9) // end grain: tree rings
                {
                    float r = length(pOS.xz) * 90.0 * s + PC_Noise2(pOS.xz * 25.0 * s) * 1.4;
                    float ring = frac(r);
                    albedo *= lerp(0.72, 1.08, smoothstep(0.0, 0.3, ring) * smoothstep(1.0, 0.65, ring));
                    albedo *= lerp(0.85, 1.06, PC_Noise3(pOS * 40.0 * s));
                    h = ring * 0.0003;
                }
                else if (mode == 8) // cloth / burlap
                {
                    float wv = sin(uv.x * 400.0 * s) * sin(uv.y * 400.0 * s);
                    albedo *= 0.9 + 0.12 * wv + 0.1 * PC_Noise2(uv * 40.0);
                    h = wv * 0.0002;
                }
            }

            half4 frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 revealGlow = _RevealAffected > 0.5 ? PC_Reveal(i.positionWS) : 0;

                float3 N = normalize(i.normalWS) * (front ? 1.0 : -1.0);
                float3 V = normalize(i.viewWS);
                float3 albedo = _BaseColor.rgb * i.color.rgb;
                float rough = _Rough;
                float h;
                Pattern((int)_Pattern, i.positionOS, i.positionWS, N, i.uv, albedo, rough, h);
                N = PC_PerturbNormal(N, i.positionWS, h);
                float ao = i.color.a;

                float3 col = PC_MainLight(i.positionWS, N, V, albedo, rough, _F0, _Wrap, float3(1, 0.7, 0.5));
                col += PC_Ambient(N) * albedo * ao;
                float3 pts = PC_PointLights(i.positionWS, N, albedo);
                float3 jack = PC_JackLight(i.positionWS, N) * albedo * _JackReceive;
                col += pts + jack;
                // Translucency: light arriving from behind bleeds through (wax, leaves).
                if (_Translucency > 0.0)
                {
                    col += (PC_PointLights(i.positionWS, -N, albedo) + PC_JackLight(i.positionWS, -N) * albedo) * _Translucency;
                }
                col += _Emission.rgb;
                col = PC_ApplyFog(col, i.positionWS, i.positionWS + i.viewWS);
                col += revealGlow;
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
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile_instancing
            float3 _LightDirection;
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct VO { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; };
            VO vertShadow(A v)
            {
                VO o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
                float3 nWS = TransformObjectToWorldNormal(v.normalOS);
                float4 cs = TransformWorldToHClip(ApplyShadowBias(posWS, nWS, _LightDirection));
            #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
            #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                o.positionCS = cs;
                o.positionWS = posWS;
                return o;
            }
            half4 fragShadow(VO i) : SV_Target
            {
                if (_RevealAffected > 0.5 && _PC_Reveal.w >= 0.0)
                    clip(_PC_Reveal.w - distance(i.positionWS, _PC_Reveal.xyz));
                return 0;
            }
            ENDHLSL
        }
    }
}

// The Share tab's spinning model: the exported pumpkin's own textures under a little studio rig
// (key, fill, rim and a sheen) fixed to the panel, with a steady exposure, so it reads the same
// in your room, at night or in Spooky Hollow. The glow map lights it from within when lit.
Shader "PumpkinCarving/ModelPreview"
{
    Properties
    {
        _BaseMap ("Colour Atlas", 2D) = "white" {}
        _GlowMap ("Glow Atlas", 2D) = "black" {}
        _Glow ("Glow", Float) = 0
        _KeyDir ("Key Direction (world, towards the light)", Vector) = (-0.5, 0.6, -0.6, 0)
        _FillDir ("Fill Direction (world)", Vector) = (0.7, 0, -0.6, 0)
        _RimDir ("Rim Direction (world)", Vector) = (0.3, 0.4, 0.8, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "PumpkinCommon.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_GlowMap);
            SAMPLER(sampler_GlowMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST, _GlowMap_ST;
                float4 _KeyDir, _FillDir, _RimDir;
                float _Glow;
            CBUFFER_END

            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            V vert(A v)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = v.uv;
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 N = normalize(i.normalWS);
                float3 Vd = normalize(GetCameraPositionWS() - i.positionWS);
                float3 K = normalize(_KeyDir.xyz), F = normalize(_FillDir.xyz), R = normalize(_RimDir.xyz);
                float3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb;

                // Soft-wrapped key and fill, a little sky/ground bounce.
                float key = saturate((dot(N, K) + 0.15) / 1.15);
                float fill = saturate((dot(N, F) + 0.4) / 1.4);
                float3 bounce = lerp(float3(0.07, 0.05, 0.04), float3(0.12, 0.12, 0.15), 0.5 + 0.5 * N.y);
                float3 col = albedo * (float3(1.0, 0.95, 0.88) * 1.9 * key + float3(0.62, 0.66, 0.8) * 0.4 * fill + bounce);
                // A waxy sheen from the key and a warm rim from behind, like a product shot.
                float3 H = normalize(K + Vd);
                col += float3(1.0, 0.93, 0.82) * pow(saturate(dot(N, H)), 36.0) * 0.14 * key;
                float rim = pow(1.0 - saturate(dot(N, Vd)), 3.0) * saturate(dot(N, R) * 0.6 + 0.4);
                col += float3(1.0, 0.6, 0.28) * rim * 0.3;
                col += SAMPLE_TEXTURE2D(_GlowMap, sampler_GlowMap, i.uv).rgb * _Glow;

                // Narkowicz ACES fit at a fixed exposure (independent of the scene's tone settings).
                col = saturate((col * (2.51 * col + 0.03)) / (col * (2.43 * col + 0.59) + 0.14));
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}

// Woody, ridged pumpkin stem with a dried cut cap (vertex colour r = cap mask, g = along stem).
Shader "PumpkinCarving/PumpkinStem"
{
    Properties
    {
        _Variant ("Variant", Float) = 0
        _Tint ("Tint", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_instancing
            #include "PumpkinCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Variant;
                float4 _Tint;
                float _RevealAffected;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float4 color : TEXCOORD3;
                float3 viewWS : TEXCOORD4;
                float3 positionOS : TEXCOORD5;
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
                o.viewWS = GetCameraPositionWS() - p.positionWS;
                o.positionOS = v.positionOS.xyz;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 N = normalize(i.normalWS);
                float3 V = normalize(i.viewWS);
                float along = i.color.g;
                float cap = i.color.r;

                float fibers = PC_Noise2(float2(i.uv.x * 90.0, along * 6.0 + _Variant));
                float fine = PC_Noise2(float2(i.uv.x * 260.0, along * 18.0));
                float3 green = float3(0.10, 0.12, 0.035);
                float3 tan = float3(0.38, 0.30, 0.13);
                float3 dark = float3(0.07, 0.05, 0.02);
                float3 col = lerp(green, tan, saturate(fibers * 0.9 + along * 0.35));
                col = lerp(col, dark, smoothstep(0.55, 0.9, fine) * 0.5);
                // Woody flare where the stem meets the pumpkin.
                col = lerp(col, float3(0.30, 0.20, 0.06), smoothstep(0.18, 0.0, along) * 0.6);

                // Dried cut cap: tan rings with a darker core.
                float r = i.color.b;
                float rings = PC_Noise2(float2(r * 16.0, _Variant * 3.0 + i.uv.x * 3.0));
                float3 capCol = lerp(float3(0.58, 0.47, 0.27), float3(0.30, 0.22, 0.09), rings * 0.55 + smoothstep(0.35, 0.0, r) * 0.45);
                col = lerp(col, capCol, cap);
                col *= _Tint.rgb;

                float h = fibers * 0.0006 + fine * 0.0002;
                float3 Ns = PC_PerturbNormal(N, i.positionWS, h);
                float3 c = PC_MainLight(i.positionWS, Ns, V, col, 0.68, 0.035, 0.2, float3(0.6, 0.5, 0.2));
                c += PC_Ambient(Ns) * col;
                c += PC_PointLights(i.positionWS, Ns, col);
                c += PC_JackLight(i.positionWS, Ns) * col * 0.6;
                c = PC_ApplyFog(c, i.positionWS, i.positionWS + i.viewWS);
                if (_RevealAffected > 0.5) c += PC_Reveal(i.positionWS);
                return half4(PC_Tonemap(c), 1.0);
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

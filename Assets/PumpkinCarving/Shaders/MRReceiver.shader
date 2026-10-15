// Draws onto real-world surfaces (detected planes, the patch under each pumpkin) over passthrough.
// Pass 1 (Shadow): darkens the feed — contact shadows and the virtual light's shadow map.
// Pass 2 (Light):  adds warm candle light and the jack-o'-lantern projection, and reduces the
//                  night overlay's alpha so lit areas reveal more of the real surface.
// The eye buffer is composited with premultiplied alpha: final = rgb + (1 - a) * passthrough.
Shader "PumpkinCarving/MRReceiver"
{
    Properties
    {
        _ShadowStrength ("Shadow Strength", Range(0, 1)) = 0.55
        _LightGain ("Light Gain", Float) = 1.6
        _Reveal ("Reveal Gain", Float) = 1.5
        _EdgeFade ("Edge Fade (radial, 0 = off)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-50" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        HLSLINCLUDE
        #include "PumpkinCommon.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float _ShadowStrength, _LightGain, _Reveal, _EdgeFade;
        CBUFFER_END

        #define PC_MAX_BLOBS 8
        float4 _PC_Blobs[PC_MAX_BLOBS];   // xyz centre of a resting object, w radius
        float _PC_BlobCount;

        // Vertex alpha feathers plane edges (0 on the detected outline, 1 inside).
        struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct V { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; float3 nWS : TEXCOORD1; float2 uv : TEXCOORD2; float fade : TEXCOORD3; UNITY_VERTEX_OUTPUT_STEREO };

        V vert(A v)
        {
            V o;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            o.posWS = TransformObjectToWorld(v.positionOS.xyz);
            // Float a hair above the real surface to avoid depth fighting with other receivers.
            o.nWS = TransformObjectToWorldNormal(v.normalOS);
            o.posWS += o.nWS * 0.002;
            o.positionCS = TransformWorldToHClip(o.posWS);
            o.uv = v.uv;
            o.fade = v.color.a;
            return o;
        }

        float EdgeFade(V i)
        {
            float f = smoothstep(0.0, 1.0, i.fade);
            if (_EdgeFade <= 0.0) return f;
            float r = length(i.uv - 0.5) * 2.0;
            return f * saturate((1.0 - r) / _EdgeFade);
        }

        float BlobShadow(float3 p)
        {
            float s = 0;
            [loop] for (int i = 0; i < PC_MAX_BLOBS; i++)
            {
                if (i >= (int)_PC_BlobCount) break;
                float4 b = _PC_Blobs[i];
                float h = abs(p.y - b.y);
                float d = length(p.xz - b.xz);
                float r = b.w;
                float occ = saturate(1.0 - d / (r * 1.25)) * saturate(1.0 - h / (r * 1.2));
                s = max(s, occ * occ * 0.85);
            }
            return s;
        }
        ENDHLSL

        Pass
        {
            Name "Shadow"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend Zero OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment fragShadow
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_instancing

            half4 fragShadow(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float sun = 1.0 - PC_MainShadow(i.posWS);
                float blob = BlobShadow(i.posWS);
                float s = saturate(max(sun * _ShadowStrength, blob)) * EdgeFade(i);
                return half4(0, 0, 0, s);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Light"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One, Zero OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment fragLight
            #pragma multi_compile_instancing

            half4 fragLight(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 n = normalize(i.nWS);
                // Real surfaces have unknown albedo; assume a mid-tone warm-grey.
                float3 albedo = float3(0.42, 0.38, 0.34);
                float3 light = (PC_JackLight(i.posWS, n) + PC_PointLights(i.posWS, n, 1.0.xxx)) * albedo * _LightGain;
                float fade = EdgeFade(i);
                light *= fade;
                float l = dot(light, float3(0.3, 0.55, 0.15));
                float reveal = saturate(l * _Reveal) * _PC_ToneParams.z;
                return half4(PC_Tonemap(light) * 0.9, reveal);
            }
            ENDHLSL
        }
    }
}

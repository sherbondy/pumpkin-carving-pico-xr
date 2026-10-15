// Friendly sheet ghost: translucent milky body with a glowing fresnel rim, a rippling hem
// (vertex animation) and dark eyes/mouth from vertex colour alpha.
// Mesh: uv.y = 0 at the hem, 1 at the top of the head; vertex colour a = 1 for eye/mouth patches.
Shader "PumpkinCarving/Ghost"
{
    Properties
    {
        _Color ("Body", Color) = (0.78, 0.9, 1.0, 0.32)
        _RimColor ("Rim Glow", Color) = (0.55, 1.0, 0.75, 1)
        _Wave ("Hem Wave", Float) = 0.02
        _Seed ("Seed", Float) = 0
        _RevealAffected ("Clipped By Reveal", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+5" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "PumpkinCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color, _RimColor;
                float _Wave, _Seed, _RevealAffected;
            CBUFFER_END

            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; float3 nWS : TEXCOORD1; float2 uv : TEXCOORD2; float4 color : TEXCOORD3; float3 viewWS : TEXCOORD4; UNITY_VERTEX_OUTPUT_STEREO };

            V vert(A v)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float t = PC_Time() + _Seed;
                float3 p = v.positionOS.xyz;
                float hem = saturate(1.0 - v.uv.y * 1.6);
                float a = atan2(p.z, p.x);
                p.xz += normalize(p.xz + 1e-5) * sin(a * 5.0 + t * 3.0) * _Wave * hem;
                p.y += sin(a * 4.0 - t * 2.5) * _Wave * 0.8 * hem;
                o.posWS = TransformObjectToWorld(p);
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.nWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = v.uv;
                o.color = v.color;
                o.viewWS = GetCameraPositionWS() - o.posWS;
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                if (_RevealAffected > 0.5 && _PC_Reveal.w >= 0.0)
                    clip(_PC_Reveal.w - distance(i.posWS, _PC_Reveal.xyz));
                float3 n = normalize(i.nWS);
                float3 v = normalize(i.viewWS);
                float fres = pow(1.0 - saturate(abs(dot(n, v))), 2.5);
                float3 body = _Color.rgb * (0.55 + 0.45 * saturate(n.y * 0.5 + 0.5));
                body += PC_JackLight(i.posWS, n) * 0.6;
                float a = _Color.a * (0.45 + 0.9 * fres) * smoothstep(0.0, 0.25, i.uv.y);
                float3 col = body * 0.8 + _RimColor.rgb * fres * 1.1;
                // Eyes and mouth: solid dark.
                float face = i.color.a;
                col = lerp(col, float3(0.02, 0.01, 0.03), face);
                a = lerp(a, 0.95, face);
                return half4(PC_Tonemap(col) * a, a);
            }
            ENDHLSL
        }
    }
}

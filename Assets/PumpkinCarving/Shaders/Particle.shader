// Soft round particles for the built-in Particle System (already billboarded by Unity).
// _Mode 0 = additive glow (embers, sparkles, fireflies); 1 = alpha-blended (smoke, mist), written
// premultiplied so it composites correctly over passthrough.
Shader "PumpkinCarving/Particle"
{
    Properties
    {
        [Enum(Additive,0,Alpha,1)] _Mode ("Mode", Float) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _Src ("Src", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _Dst ("Dst", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcA ("SrcA", Float) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _DstA ("DstA", Float) = 1
        _Softness ("Softness", Float) = 3
        _Intensity ("Intensity", Float) = 1
        _RevealAffected ("Clipped By Reveal", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+30" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend [_Src] [_Dst], [_SrcA] [_DstA]
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "PumpkinCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Mode, _Src, _Dst, _SrcA, _DstA, _Softness, _Intensity, _RevealAffected;
            CBUFFER_END

            struct A { float4 positionOS : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; float3 posWS : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };

            V vert(A v)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                if (_RevealAffected > 0.5 && _PC_Reveal.w >= 0.0)
                    clip(_PC_Reveal.w - distance(i.posWS, _PC_Reveal.xyz));
                float2 p = i.uv * 2.0 - 1.0;
                float r2 = dot(p, p);
                float g = saturate(1.0 - r2);
                g = pow(g, _Softness);
                if (_Mode < 0.5)
                    return half4(i.color.rgb * i.color.a * g * _Intensity, 0);
                float a = g * i.color.a;
                return half4(i.color.rgb * a, a);
            }
            ENDHLSL
        }
    }
}

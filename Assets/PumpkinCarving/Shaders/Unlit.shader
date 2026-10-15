// Unlit colour (x vertex colour) with configurable blending, for cursors, rays and accents.
// Additive by default: rgb adds light; alpha is untouched so it reads as light over passthrough.
Shader "PumpkinCarving/Unlit"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
        [Enum(UnityEngine.Rendering.BlendMode)] _Src ("Src", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _Dst ("Dst", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcA ("SrcA", Float) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _DstA ("DstA", Float) = 1
        [Enum(Off,0,On,1)] _ZWrite ("ZWrite", Float) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("ZTest", Float) = 4
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 0
        _FadeU ("Fade along U (0 = off)", Float) = 0
        _Pulse ("Pulse", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+40" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend [_Src] [_Dst], [_SrcA] [_DstA]
            ZWrite [_ZWrite]
            ZTest [_ZTest]
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "PumpkinCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Src, _Dst, _SrcA, _DstA, _ZWrite, _ZTest, _Cull, _FadeU, _Pulse;
            CBUFFER_END

            struct A { float4 positionOS : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            V vert(A v)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.color = v.color * _Color;
                o.uv = v.uv;
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float4 c = i.color;
                if (_FadeU > 0.0) c.a *= saturate(1.0 - i.uv.x) * saturate(i.uv.x * 12.0);
                if (_Pulse > 0.0) c.rgb *= 0.75 + 0.25 * sin(PC_Time() * _Pulse);
                // Premultiplied output works for both additive (One One) and premultiplied-alpha blends.
                return half4(c.rgb * c.a, c.a);
            }
            ENDHLSL
        }
    }
}

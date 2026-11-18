// Your real hand, shown through virtual things. Drawn after the solid scene and before effects
// and UI: the first pass fades whatever virtual content is behind the hand towards transparent
// (so the passthrough underlay, the camera feed of your hand, shows), fully in the middle and
// softly over the last few millimetres of its silhouette, so a little tracking offset blends in
// instead of showing a hard, angular edge. The second pass writes the hand's depth where it's
// more than half shown, so the panel and effects drawn later stay hidden behind your hand but
// still draw in front of it. The shape is grown slightly in world space (_Inflate).
Shader "PumpkinCarving/HandOccluder"
{
    Properties
    {
        _Inflate ("Grow (m)", Float) = 0.004
        _Soft ("Edge softness (facing ratio 0..1)", Vector) = (0.02, 0.7, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-60" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        HLSLINCLUDE
        #include "PumpkinCommon.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float _Inflate;
            float4 _Soft;
        CBUFFER_END

        struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct V { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 positionWS : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };

        V vert(A v)
        {
            V o;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            float3 n = TransformObjectToWorldNormal(v.normalOS);
            float3 p = TransformObjectToWorld(v.positionOS.xyz) + n * _Inflate;
            o.positionWS = p;
            o.normalWS = n;
            o.positionCS = TransformWorldToHClip(p);
            return o;
        }

        // How much of the passthrough hand shows: 1 where the surface faces you, falling to 0 at
        // the silhouette (and 0 on back faces).
        float Shown(V i)
        {
            float3 view = normalize(GetCameraPositionWS() - i.positionWS);
            return smoothstep(_Soft.x, _Soft.y, dot(normalize(i.normalWS), view));
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend Zero OneMinusSrcAlpha, Zero OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                return half4(0, 0, 0, Shown(i));
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            ColorMask 0
            ZWrite On
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                clip(Shown(i) - 0.5);
                return 0;
            }
            ENDHLSL
        }
    }
}

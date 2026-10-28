// Camera-facing additive glow sprite (halos, fireflies, embers, will-o'-wisps).
// Instanced: per-instance colour via _Color. The quad is expanded in view space so it always faces
// each eye; the mesh only supplies the corner (uv) layout.
Shader "PumpkinCarving/Glow"
{
    Properties
    {
        _Color ("Color", Color) = (1, 0.6, 0.2, 1)
        _Size ("Size (m)", Float) = 0.1
        _Falloff ("Falloff", Float) = 6
        _Core ("Core Sharpness", Float) = 0
        _DepthFade ("Soft Near Fade (m)", Float) = 0.02
        _RevealAffected ("Clipped By Reveal", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+20" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Glow"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One, Zero One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "PumpkinCommon.hlsl"

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Color)
                UNITY_DEFINE_INSTANCED_PROP(float, _Size)
            UNITY_INSTANCING_BUFFER_END(Props)
            float _Falloff, _Core, _DepthFade, _RevealAffected;

            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct VO { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float4 color : TEXCOORD1; float3 posWS : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };

            VO vert(A v)
            {
                VO o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 src = TransformObjectToWorld(float3(0, 0, 0));
                float scale = length(float3(UNITY_MATRIX_M[0].x, UNITY_MATRIX_M[1].x, UNITY_MATRIX_M[2].x));
                float size = UNITY_ACCESS_INSTANCED_PROP(Props, _Size) * scale;
                // Pull slightly towards the eye so halos don't clip into their source. Along the line of
                // sight, not the view axis: an offset along the view axis slid the halo sideways off its
                // source whenever the head turned, differently for each eye.
                float3 toEye = GetCameraPositionWS() - src;
                float dist = length(toEye);
                float3 c = src + toEye / max(dist, 1e-4) * min(size * 0.25, dist * 0.5);
                float3 viewC = TransformWorldToView(c);
                float2 corner = (v.uv - 0.5) * size;
                float3 viewP = viewC + float3(corner, 0);
                o.positionCS = TransformWViewToHClip(viewP);
                o.uv = v.uv;
                o.color = UNITY_ACCESS_INSTANCED_PROP(Props, _Color);
                o.posWS = src;
                return o;
            }

            half4 frag(VO i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                if (_RevealAffected > 0.5 && _PC_Reveal.w >= 0.0)
                    clip(_PC_Reveal.w - distance(i.posWS, _PC_Reveal.xyz));
                float2 p = (i.uv - 0.5) * 2.0;
                float r2 = dot(p, p);
                float g = exp(-r2 * _Falloff) * saturate(1.0 - r2);
                g += _Core * exp(-r2 * _Falloff * 8.0);
                return half4(i.color.rgb * i.color.a * g, 0);
            }
            ENDHLSL
        }
    }
}

// Studio backdrop for exported photos and GIFs taken in passthrough, where the camera feed can't
// be captured: a soft vertical gradient around the pumpkin with a warm glow low behind it.
Shader "PumpkinCarving/Backdrop"
{
    Properties
    {
        _Top ("Top", Color) = (0.03, 0.02, 0.06, 1)
        _Horizon ("Horizon", Color) = (0.16, 0.07, 0.16, 1)
        _Glow ("Glow", Color) = (0.55, 0.2, 0.05, 1)
        _Center ("Centre (xyz)", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+400" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Front
            ZWrite Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "PumpkinCommon.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Top, _Horizon, _Glow, _Center;
            CBUFFER_END
            struct A { float4 positionOS : POSITION; };
            struct V { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; float3 posWS : TEXCOORD1; };
            V vert(A v)
            {
                V o;
                o.posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.dir = o.posWS - _Center.xyz;
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float3 c = lerp(_Horizon.rgb, _Top.rgb, smoothstep(-0.1, 0.8, d.y));
                c = lerp(c, _Horizon.rgb * 0.45, smoothstep(0.0, -0.4, d.y));
                // Warm glow low behind the subject, away from the camera.
                float3 view = normalize(i.posWS - GetCameraPositionWS());
                float behind = saturate(dot(normalize(float3(view.x, 0, view.z)), normalize(float3(d.x, 0, d.z))));
                c += _Glow.rgb * pow(behind, 6.0) * exp(-abs(d.y - 0.05) * 5.0) * 0.6;
                float dither = (PC_Hash12(i.positionCS.xy) - 0.5) / 255.0;
                return half4(PC_Tonemap(c) + dither, 1.0);
            }
            ENDHLSL
        }
    }
}

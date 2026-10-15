// Procedural candle flame. Upright cylindrical billboard (per eye) with a noise-driven teardrop,
// blue base, white-hot core and flickering tip. Additive: rgb adds light, alpha is untouched so the
// flame reads as light over passthrough too.
Shader "PumpkinCarving/Flame"
{
    Properties
    {
        _Color ("Outer Color", Color) = (1, 0.45, 0.08, 1)
        _CoreColor ("Core Color", Color) = (1, 0.92, 0.65, 1)
        _Size ("Size (w, h)", Vector) = (0.018, 0.045, 0, 0)
        _Intensity ("Intensity", Float) = 1
        _Seed ("Seed", Float) = 0
        _Wind ("Wind (xyz)", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Flame"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One, Zero One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "PumpkinCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color, _CoreColor, _Size, _Wind;
                float _Intensity, _Seed;
            CBUFFER_END

            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct VO { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            VO vert(A v)
            {
                VO o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 baseWS = TransformObjectToWorld(float3(0, 0, 0));
                float scale = length(float3(UNITY_MATRIX_M[0].x, UNITY_MATRIX_M[1].x, UNITY_MATRIX_M[2].x));
                float3 toCam = GetCameraPositionWS() - baseWS;
                float3 up = float3(0, 1, 0);
                float3 right = normalize(cross(up, toCam) + float3(1e-5, 0, 0));
                float x = v.uv.x - 0.5;
                float y = v.uv.y;
                float t = PC_Time();
                // Sway: the tip leans with wind and slow turbulence.
                float sway = (PC_Noise2(float2(t * 1.7 + _Seed, 0.0)) - 0.5) * 0.35;
                float3 lean = (right * sway + _Wind.xyz) * y * y * _Size.y * scale;
                float3 pos = baseWS + right * x * _Size.x * 2.2 * scale + up * y * _Size.y * scale * 1.15 + lean;
                o.positionCS = TransformWorldToHClip(pos);
                o.uv = v.uv;
                return o;
            }

            half4 frag(VO i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float t = PC_Time();
                float x = (i.uv.x - 0.5) * 2.2;
                float y = i.uv.y * 1.15;
                // Turbulent distortion grows towards the tip.
                float n = PC_Noise2(float2(x * 2.0 + _Seed, y * 3.0 - t * 7.0)) - 0.5;
                x += n * 0.35 * y;
                float flick = 0.88 + 0.12 * PC_Noise2(float2(t * 11.0 + _Seed, 3.0));
                float h = y / flick;
                // Teardrop: round base, pointed tip.
                float w = 0.48 * pow(saturate(sin(PC_PI * pow(saturate(h), 0.62))), 0.85) * saturate(1.15 - h);
                float body = smoothstep(w, w * 0.25, abs(x)) * smoothstep(1.02, 0.6, h) * smoothstep(-0.02, 0.08, h);
                float core = smoothstep(w * 0.55, 0.0, abs(x)) * smoothstep(0.75, 0.15, h) * smoothstep(0.02, 0.18, h);
                float blue = smoothstep(0.28, 0.02, h) * smoothstep(w * 0.2, w, abs(x) + 0.05) * body;
                float3 col = _Color.rgb * body * 1.4 + _CoreColor.rgb * core * 1.6 + float3(0.15, 0.25, 1.0) * blue * 0.9;
                // Soft glow halo around the flame body.
                float2 g = float2(x, (h - 0.4) * 0.8);
                col += _Color.rgb * exp(-dot(g, g) * 9.0) * 0.25;
                col *= _Intensity;
                return half4(saturate(col), 0);
            }
            ENDHLSL
        }
    }
}

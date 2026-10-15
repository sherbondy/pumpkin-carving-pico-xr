// Editor-only stand-in for the passthrough camera feed. "Pre-lit" like a video image, then graded
// with the same night relight the device applies (VST effect + eye-buffer overlay).
// Vertex colour rgb = albedo, a = pattern id / 8.
Shader "PumpkinCarving/FakePassthrough"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry-50" }
        Pass
        {
            Name "Fake"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "PumpkinCommon.hlsl"
            float _PC_PassthroughNight;
            float4 _PC_PassthroughOverlay; // premultiplied rgb, a

            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; float3 nWS : TEXCOORD1; float4 color : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };

            V vert(A v)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.nWS = TransformObjectToWorldNormal(v.normalOS);
                o.color = v.color;
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                // Like the real camera feed, the room is covered by Spooky Hollow inside the reveal ring.
                if (_PC_Reveal.w >= 0.0) clip(distance(i.posWS, _PC_Reveal.xyz) - _PC_Reveal.w);
                float3 n = normalize(i.nWS);
                float3 col = i.color.rgb;
                int pat = (int)round(i.color.a * 8.0);
                if (pat == 1)
                {
                    float plank = floor(i.posWS.x * 6.0);
                    float g = PC_Fbm2(float2(i.posWS.x * 3.0 + plank * 7.0, i.posWS.z * 50.0));
                    col *= lerp(0.75, 1.15, g) * lerp(0.9, 1.08, PC_Hash12(float2(plank, 1.0)));
                }
                else if (pat == 2)
                {
                    float2 q = i.posWS.xz * 6.0;
                    col *= 0.85 + 0.15 * step(0.5, frac(q.x + floor(q.y) * 0.5));
                }
                else if (pat == 3)
                {
                    col = lerp(col, float3(1.0, 1.0, 0.95), 0.4) * 1.3;
                }
                // Baked-looking room light: bright from the ceiling and window, soft floor occlusion.
                float light = 0.55 + 0.35 * saturate(n.y) + 0.1 * saturate(i.posWS.y / 2.5);
                light *= lerp(0.7, 1.0, saturate(i.posWS.y * 3.0 + 0.4));
                col *= light;
                // Device-equivalent night relight: dim + desaturate (VST effect), then the overlay.
                float night = _PC_PassthroughNight;
                float lum = dot(col, float3(0.299, 0.587, 0.114));
                col = lerp(col, lum.xxx, 0.38 * night) * (1.0 - 0.35 * night);
                col = col * (1.0 - _PC_PassthroughOverlay.a) + _PC_PassthroughOverlay.rgb;
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}

// Procedural Halloween night sky on an inverted dome that follows the viewer:
// gradient with a warm horizon, twinkling stars, a big cratered moon with halo, drifting
// moonlit clouds. Dissolves in with the immersive reveal.
Shader "PumpkinCarving/NightSky"
{
    Properties
    {
        _MoonDir ("Moon Direction", Vector) = (-0.4, 0.42, 0.8, 0)
        _Zenith ("Zenith", Color) = (0.015, 0.02, 0.07, 1)
        _Mid ("Mid Sky", Color) = (0.05, 0.05, 0.16, 1)
        _Horizon ("Horizon", Color) = (0.20, 0.10, 0.20, 1)
        _Glow ("Horizon Glow", Color) = (0.55, 0.22, 0.08, 1)
        _MoonColor ("Moon", Color) = (1.0, 0.95, 0.82, 1)
        _MoonSize ("Moon Size", Float) = 0.05
        _Clouds ("Cloud Amount", Range(0, 1)) = 0.55
        _Blood ("Blood Moon", Range(0, 1)) = 0
        [NoScaleOffset] _CloudTex ("Clouds (baked, tiling)", 2D) = "black" {}
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+500" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Front
            ZWrite Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "PumpkinCommon.hlsl"

            TEXTURE2D(_CloudTex);
            SAMPLER(sampler_CloudTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MoonDir, _Zenith, _Mid, _Horizon, _Glow, _MoonColor;
                float _MoonSize, _Clouds, _Blood;
            CBUFFER_END

            struct A { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            V vert(A v)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(posWS);
                // Push to the far plane so the dome never occludes the scene.
            #if UNITY_REVERSED_Z
                o.positionCS.z = o.positionCS.w * 1e-6;
            #else
                o.positionCS.z = o.positionCS.w * (1.0 - 1e-6);
            #endif
                o.dir = v.positionOS.xyz;
                return o;
            }

            float Stars(float3 d, float scale, float threshold)
            {
                float3 p = d * scale;
                float3 cell = floor(p);
                float3 f = frac(p) - 0.5;
                float h = PC_Hash13(cell);
                if (h < threshold) return 0.0;
                float3 off = (float3(PC_Hash13(cell + 1.7), PC_Hash13(cell + 3.1), PC_Hash13(cell + 5.3)) - 0.5) * 0.6;
                float r = length(f - off);
                float tw = 0.6 + 0.4 * sin(PC_Time() * (1.5 + h * 4.0) + h * 60.0);
                return smoothstep(0.09, 0.0, r) * tw * (h - threshold) / (1.0 - threshold);
            }

            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 d = normalize(i.dir);
                float up = d.y;

                // Dissolve in with the reveal (sky starts appearing once the reveal is well underway).
                if (_PC_Reveal.w >= 0.0)
                {
                    float prog = saturate((_PC_Reveal.w - 8.0) / 40.0);
                    float n = PC_Fbm3(d * 4.0);
                    clip(prog - n * 0.98 - 0.01);
                }

                float3 sky = lerp(_Horizon.rgb, _Mid.rgb, smoothstep(-0.02, 0.25, up));
                sky = lerp(sky, _Zenith.rgb, smoothstep(0.25, 0.9, up));
                float3 md = normalize(_MoonDir.xyz);
                // Warm glow on the horizon opposite the moon (distant town / last light).
                float glowAz = saturate(dot(normalize(float3(d.x, 0, d.z)), -normalize(float3(md.x, 0, md.z))));
                sky += _Glow.rgb * pow(glowAz, 3.0) * exp(-max(up, 0.0) * 9.0) * 0.6;
                // Below the horizon: dark ground haze.
                sky = lerp(sky, _Horizon.rgb * 0.3, smoothstep(0.0, -0.15, up));

                // Stars (fewer near the horizon and the moon).
                float moonDist = acos(saturate(dot(d, md)));
                float starMask = smoothstep(0.02, 0.2, up) * smoothstep(0.25, 0.6, moonDist);
                float st = starMask > 0.0 ? Stars(d, 180.0, 0.93) : 0.0;
                sky += float3(0.85, 0.9, 1.0) * st * starMask * 1.6;

                // Moon disc with craters, and its halo.
                float3 moonCol = lerp(_MoonColor.rgb, float3(1.0, 0.35, 0.18), _Blood);
                float disc = smoothstep(_MoonSize, _MoonSize * 0.97, moonDist);
                if (disc > 0.0)
                {
                    float3 mt = normalize(cross(md, float3(0, 1, 0)));
                    float3 mb = cross(mt, md);
                    float2 mp = float2(dot(d - md, mt), dot(d - md, mb)) / _MoonSize;
                    float crater = PC_Fbm2(mp * 3.0 + 4.0);
                    float mare = smoothstep(0.45, 0.65, PC_Fbm2(mp * 1.4 + 9.0));
                    float limb = sqrt(saturate(1.0 - dot(mp, mp)));
                    float3 surf = moonCol * (0.75 + 0.35 * crater - 0.25 * mare) * (0.55 + 0.45 * limb);
                    sky = lerp(sky, surf * 1.6, disc);
                }
                float halo = exp(-max(moonDist - _MoonSize, 0.0) / (_MoonSize * 0.45)) * 0.35 + exp(-moonDist / (_MoonSize * 3.0)) * 0.06;
                sky += moonCol * halo * (1.0 - disc);

                // Drifting clouds, lit from behind by the moon.
                if (up > 0.0)
                {
                    float2 cp = d.xz / (up + 0.12) * 0.8 + float2(PC_Time() * 0.012, PC_Time() * 0.004);
                    float c = SAMPLE_TEXTURE2D(_CloudTex, sampler_CloudTex, cp / 8.0).r;
                    float cov = smoothstep(1.0 - _Clouds * 0.75, 1.05 - _Clouds * 0.4, c) * smoothstep(0.0, 0.18, up);
                    float rim = exp(-moonDist * 3.0);
                    float3 cloudCol = lerp(float3(0.04, 0.04, 0.08), moonCol * 0.55, rim * 0.8 + 0.08);
                    sky = lerp(sky, cloudCol, cov * 0.85);
                }

                // Dither to hide 8-bit banding in the smooth gradients.
                float dither = (PC_Hash12(i.positionCS.xy + frac(PC_Time()) * 17.0) - 0.5) / 255.0;
                return half4(PC_Tonemap(sky) + dither, 1.0);
            }
            ENDHLSL
        }
    }
}

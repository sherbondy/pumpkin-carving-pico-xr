// Helpers for the carve volume (see CarveVolume.cs):
//   Pass 0 Slice   : copies one slice of the (float) storage volume into the filterable R8 copy
//   Pass 1 Summary : per shell column, how much is cut (R: open right through, G: depth of the
//                    first flesh from outside), for shadows, light projection, exports and the
//                    renderer's quick "anything carved here?" test
Shader "Hidden/PumpkinCarving/VolumeBlit"
{
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    Texture3D<float> _VolSrc;
    float4 _VolDims;   // W, H, D, slice

    struct A { float4 vertex : POSITION; };
    struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

    V vert(A v)
    {
        V o;
        float3 w = TransformObjectToWorld(v.vertex.xyz);
        o.pos = TransformWorldToHClip(w);
        o.uv = w.xy;
        return o;
    }

    int2 Column(float2 uv)
    {
        int2 c = int2(floor(frac(uv.x) * _VolDims.x), floor(saturate(uv.y) * _VolDims.y));
        return clamp(c, int2(0, 0), int2(_VolDims.xy) - 1);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        Cull Off
        ZWrite Off
        ZTest Always

        Pass
        {
            Name "Slice"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(V i) : SV_Target
            {
                return _VolSrc.Load(int4(Column(i.uv), (int)_VolDims.w, 0)).xxxx;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Summary"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(V i) : SV_Target
            {
                int2 c = Column(i.uv);
                int d = (int)_VolDims.z;
                float prev = 0.0;
                float depth = 1.0;
                bool found = false;
                float solid = 0.0;
                [loop] for (int k = 0; k < d; k++)
                {
                    float s = _VolSrc.Load(int4(c, k, 0));
                    solid += s > 0.5 ? 1.0 : 0.0;
                    if (!found && s > 0.5)
                    {
                        found = true;
                        if (k == 0) depth = 0.0;
                        else
                        {
                            float t = saturate((0.5 - prev) / max(s - prev, 1e-4));
                            depth = (k - 0.5 + t) / d;
                        }
                    }
                    prev = s;
                }
                float remaining = solid / d;
                return float4(saturate(1.0 - remaining * 5.0), found ? saturate(depth) : 1.0, 0.0, 1.0);
            }
            ENDHLSL
        }
    }
}

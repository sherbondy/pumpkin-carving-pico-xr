#ifndef PUMPKIN_COMMON_INCLUDED
#define PUMPKIN_COMMON_INCLUDED

// ---------------------------------------------------------------------------------------------
// Shared globals, noise, tone mapping, environment lighting and the jack-o'-lantern projector.
// All custom shaders in the experience include this file so day/night/immersive transitions
// are driven from a handful of global values (see EnvironmentDirector.cs).
// ---------------------------------------------------------------------------------------------

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

#define PC_PI 3.14159265
#define PC_TWO_PI 6.2831853

// Environment globals --------------------------------------------------------------------------
float4 _PC_AmbientSky;       // rgb
float4 _PC_AmbientEquator;   // rgb
float4 _PC_AmbientGround;    // rgb
float4 _PC_ToneParams;       // x exposure, y saturation, z night amount (0..1), w time
float4 _PC_FogColor;         // rgb, a density
float4 _PC_FogParams;        // x height falloff, y base height, z start distance, w enabled
float4 _PC_Reveal;           // xyz centre, w radius (immersive reveal; <0 = disabled)
float4 _PC_RevealColor;      // rgb glow on the reveal edge

// Local point glows (floating candles, lanterns). xyz pos, w range
#define PC_MAX_POINTS 8
float4 _PC_PointPos[PC_MAX_POINTS];
float4 _PC_PointColor[PC_MAX_POINTS];
float _PC_PointCount;

// Jack-o'-lantern projectors (lit, carved pumpkins) ---------------------------------------------
#define PC_MAX_JACKS 4
float _PC_JackCount;
float4 _PC_JackCandle[PC_MAX_JACKS];      // xyz world position of the flame, w intensity
float4 _PC_JackColor[PC_MAX_JACKS];       // rgb colour, a range (m)
float4 _PC_JackShape[PC_MAX_JACKS];       // Rxz, Ry, thickness, unused (local units)
float4x4 _PC_JackWorldToLocal[PC_MAX_JACKS];
TEXTURE2D(_PC_JackMask0);
TEXTURE2D(_PC_JackMask1);
TEXTURE2D(_PC_JackMask2);
TEXTURE2D(_PC_JackMask3);
SAMPLER(sampler_linear_repeat);

// Noise ----------------------------------------------------------------------------------------
float PC_Hash12(float2 p)
{
    float3 p3 = frac(float3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

float PC_Hash13(float3 p3)
{
    p3 = frac(p3 * 0.1031);
    p3 += dot(p3, p3.zyx + 31.32);
    return frac((p3.x + p3.y) * p3.z);
}

float2 PC_Hash22(float2 p)
{
    float3 p3 = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.xx + p3.yz) * p3.zy);
}

float PC_Noise2(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * (3.0 - 2.0 * f);
    float a = PC_Hash12(i);
    float b = PC_Hash12(i + float2(1, 0));
    float c = PC_Hash12(i + float2(0, 1));
    float d = PC_Hash12(i + float2(1, 1));
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

float PC_Noise3(float3 p)
{
    float3 i = floor(p);
    float3 f = frac(p);
    float3 u = f * f * (3.0 - 2.0 * f);
    float n000 = PC_Hash13(i);
    float n100 = PC_Hash13(i + float3(1, 0, 0));
    float n010 = PC_Hash13(i + float3(0, 1, 0));
    float n110 = PC_Hash13(i + float3(1, 1, 0));
    float n001 = PC_Hash13(i + float3(0, 0, 1));
    float n101 = PC_Hash13(i + float3(1, 0, 1));
    float n011 = PC_Hash13(i + float3(0, 1, 1));
    float n111 = PC_Hash13(i + float3(1, 1, 1));
    return lerp(lerp(lerp(n000, n100, u.x), lerp(n010, n110, u.x), u.y),
                lerp(lerp(n001, n101, u.x), lerp(n011, n111, u.x), u.y), u.z);
}

float PC_Fbm2(float2 p)
{
    float s = 0.0, a = 0.5;
    [unroll] for (int i = 0; i < 4; i++) { s += a * PC_Noise2(p); p = p * 2.03 + 17.1; a *= 0.5; }
    return s;
}

float PC_Fbm3(float3 p)
{
    float s = 0.0, a = 0.5;
    [unroll] for (int i = 0; i < 3; i++) { s += a * PC_Noise3(p); p = p * 2.07 + 11.3; a *= 0.5; }
    return s;
}

// Tone mapping ---------------------------------------------------------------------------------
float3 PC_Tonemap(float3 c)
{
    c *= _PC_ToneParams.x;
    // Narkowicz ACES fit, gentle on the oranges.
    c = saturate((c * (2.51 * c + 0.03)) / (c * (2.43 * c + 0.59) + 0.14));
    float l = dot(c, float3(0.2126, 0.7152, 0.0722));
    return lerp(l.xxx, c, _PC_ToneParams.y);
}

float PC_Time() { return _PC_ToneParams.w; }

// Ambient --------------------------------------------------------------------------------------
float3 PC_Ambient(float3 n)
{
    float up = n.y;
    float3 sky = lerp(_PC_AmbientEquator.rgb, _PC_AmbientSky.rgb, saturate(up));
    float3 ground = lerp(_PC_AmbientEquator.rgb, _PC_AmbientGround.rgb, saturate(-up));
    return up >= 0.0 ? sky : ground;
}

// Fog ------------------------------------------------------------------------------------------
float3 PC_ApplyFog(float3 col, float3 posWS, float3 camWS)
{
    if (_PC_FogParams.w < 0.5) return col;
    float d = max(0.0, distance(posWS, camWS) - _PC_FogParams.z);
    float h = exp(-max(0.0, posWS.y - _PC_FogParams.y) * _PC_FogParams.x);
    float f = 1.0 - exp(-_PC_FogColor.a * d * h);
    return lerp(col, _PC_FogColor.rgb, saturate(f));
}

// Immersive reveal: geometry beyond the radius is clipped; a glowing ember edge travels outwards.
float3 PC_Reveal(float3 posWS)
{
    if (_PC_Reveal.w < 0.0) return 0;
    float d = distance(posWS, _PC_Reveal.xyz);
    float edge = _PC_Reveal.w - d;
    clip(edge);
    float glow = saturate(1.0 - edge / 0.35);
    float n = PC_Noise2(posWS.xz * 6.0 + PC_Time() * 0.7);
    return _PC_RevealColor.rgb * glow * glow * (0.6 + 0.8 * n);
}

// Lighting helpers -----------------------------------------------------------------------------
float PC_D_GGX(float nh, float a)
{
    float a2 = a * a;
    float d = nh * nh * (a2 - 1.0) + 1.0;
    return a2 / (PC_PI * d * d + 1e-5);
}

float3 PC_Specular(float3 n, float3 v, float3 l, float rough, float f0)
{
    float3 h = normalize(l + v);
    float nh = saturate(dot(n, h));
    float nl = saturate(dot(n, l));
    float vh = saturate(dot(v, h));
    float a = max(rough * rough, 0.002);
    float D = PC_D_GGX(nh, a);
    float F = f0 + (1.0 - f0) * pow(1.0 - vh, 5.0);
    float k = a * 0.5;
    float Vis = 0.25 / ((nl * (1.0 - k) + k) * (saturate(dot(n, v)) * (1.0 - k) + k) + 1e-4);
    return (D * F * Vis * nl).xxx;
}

// Main light (URP directional) with shadows, wrap diffuse for soft organic materials.
float3 PC_MainLight(float3 posWS, float3 n, float3 v, float3 albedo, float rough, float f0, float wrap, float3 wrapTint)
{
    float4 sc = TransformWorldToShadowCoord(posWS);
    Light L = GetMainLight(sc);
    float atten = L.shadowAttenuation * L.distanceAttenuation;
    float nl = dot(n, L.direction);
    float diff = saturate((nl + wrap) / (1.0 + wrap));
    float3 wrapCol = lerp(1.0.xxx, wrapTint, saturate(wrap - nl) * 0.8);
    float3 d = albedo * diff * wrapCol;
    float3 s = PC_Specular(n, v, L.direction, rough, f0);
    return (d + s) * L.color * atten;
}

float PC_MainShadow(float3 posWS)
{
    float4 sc = TransformWorldToShadowCoord(posWS);
    return GetMainLight(sc).shadowAttenuation;
}

float3 PC_PointLights(float3 posWS, float3 n, float3 albedo)
{
    float3 sum = 0;
    [loop] for (int i = 0; i < PC_MAX_POINTS; i++)
    {
        if (i >= (int)_PC_PointCount) break;
        float3 L = _PC_PointPos[i].xyz - posWS;
        float d2 = dot(L, L);
        float r = _PC_PointPos[i].w;
        float att = saturate(1.0 - d2 / (r * r));
        att *= att / (1.0 + d2 * 4.0);
        float nl = saturate(dot(n, L * rsqrt(max(d2, 1e-6))) * 0.85 + 0.15);
        sum += _PC_PointColor[i].rgb * att * nl;
    }
    return sum * albedo;
}

// ---------------------------------------------------------------------------------------------
// Pumpkin material model
// ---------------------------------------------------------------------------------------------

// Fraction of candle light that passes through the wall given how much has been carved away.
// depthFrac = carved depth / wall thickness. The thin rind is far more opaque than the flesh,
// which is why etched (peeled) designs glow even though they're barely carved.
float PC_ShellTransmission(float depthFrac)
{
    float skinLeft = 1.0 - smoothstep(0.025, 0.07, depthFrac);
    float remaining = saturate(1.0 - depthFrac);
    return exp(-skinLeft * 3.2 - remaining * 2.5);
}

// Skin colour. `bake` is the pumpkin's skin noise at this uv, baked once per pumpkin
// (ProceduralBake.Skin): x coarse mottling, y blemishes, z dents, w meridian streaks.
float3 PC_SkinAlbedo(float2 uv, float groove, float4 bake)
{
    float3 orangeA = float3(0.82, 0.17, 0.010);
    float3 orangeB = float3(0.60, 0.095, 0.005);
    float3 yellow = float3(0.88, 0.30, 0.020);
    float n1 = bake.x;
    float3 col = lerp(orangeB, orangeA, saturate(0.25 + n1 * 1.2));
    col = lerp(col, yellow, saturate((1.0 - groove) * 0.22 + (n1 - 0.5) * 0.25));
    // Grooves: deeper, browner.
    col = lerp(col, col * float3(0.62, 0.40, 0.25), smoothstep(0.45, 1.0, groove) * 0.75);
    // Fine vertical striations following the meridians.
    col *= 1.0 + (bake.w - 0.5) * 0.10;
    // Lenticel speckles (finer than the bake).
    float2 sc = float2(uv.x * 1400.0, uv.y * 600.0);
    float sp = PC_Hash12(floor(sc));
    float2 sf = frac(sc) - 0.5;
    col = lerp(col, yellow * 1.15, step(0.975, sp) * smoothstep(0.35, 0.1, length(sf)) * 0.55);
    // Stem end: dry green-brown scarring.
    float top = smoothstep(0.17, 0.03, uv.y);
    float3 stemTone = lerp(float3(0.20, 0.17, 0.05), float3(0.42, 0.30, 0.08), bake.z);
    col = lerp(col, stemTone, top * 0.85);
    // Blossom end.
    float bot = smoothstep(0.88, 0.99, uv.y);
    col = lerp(col, float3(0.45, 0.33, 0.12), bot * 0.85);
    // Weathering blemishes.
    col = lerp(col, col * float3(0.72, 0.60, 0.42), smoothstep(0.58, 0.72, bake.y) * 0.45);
    return col;
}

// Skin of a pumpkin variety: skinA/skinB main and shade colours (a = 0: classic orange),
// prm x warts, y pale lobe stripes, z groove darkening.
float3 PC_SkinAlbedoVar(float2 uv, float groove, float4 bake, float4 skinA, float4 skinB, float4 prm)
{
    if (skinA.a < 0.5) return PC_SkinAlbedo(uv, groove, bake);
    float3 col = lerp(skinB.rgb, skinA.rgb, saturate(0.3 + bake.x * 1.1));
    col = lerp(col, min(skinA.rgb * 1.3, 1.0), prm.y * (1.0 - smoothstep(0.0, 0.4, groove)) * 0.5);
    col = lerp(col, col * float3(0.62, 0.52, 0.45), smoothstep(0.45, 1.0, groove) * 0.75 * prm.z);
    col *= 1.0 + (bake.w - 0.5) * 0.10;
    float top = smoothstep(0.17, 0.03, uv.y);
    float3 stemTone = lerp(float3(0.20, 0.17, 0.05), float3(0.42, 0.30, 0.08), bake.z);
    col = lerp(col, stemTone, top * 0.8);
    float bot = smoothstep(0.88, 0.99, uv.y);
    col = lerp(col, float3(0.45, 0.33, 0.12), bot * 0.8);
    col = lerp(col, col * float3(0.75, 0.68, 0.55), smoothstep(0.58, 0.72, bake.y) * 0.4);
    return col;
}

// Warts (0..1 cone per wart), scattered over the skin of warty varieties.
float PC_Wart(float2 uv, float amount)
{
    if (amount <= 0.0) return 0.0;
    float2 g = float2(uv.x * 95.0, uv.y * 42.0);
    float2 cell = floor(g);
    float2 f = frac(g) - 0.5;
    float h = PC_Hash12(cell);
    float2 off = (PC_Hash22(cell + 7.0) - 0.5) * 0.5;
    float r = length(f - off);
    float size = 0.18 + 0.26 * PC_Hash12(cell + 3.1);
    float on = step(1.0 - amount * 0.38, h) * (1.0 - smoothstep(0.55, 0.9, abs(uv.y - 0.5) * 2.0));
    return on * saturate(1.0 - r / size);
}

// Micro height used for bump mapping (meters, tiny).
float PC_SkinHeight(float4 bake)
{
    return bake.w * 0.00008 + bake.z * 0.00045;
}

// Flesh colour by depth fraction (0 just under the rind, 1 at the inner wall).
float3 PC_FleshAlbedo(float depthFrac, float2 uv, float3 posOS)
{
    float3 outer = float3(0.98, 0.42, 0.045);
    float3 inner = float3(1.00, 0.68, 0.22);
    float3 col = lerp(outer, inner, smoothstep(0.0, 0.8, depthFrac));
    float fib = PC_Fbm2(float2(uv.x * 260.0, depthFrac * 12.0 + uv.y * 140.0));
    col *= 0.9 + 0.2 * fib;
    return col;
}

// Surface-gradient bump mapping (Mikkelsen) from a scalar height in world units.
float3 PC_PerturbNormal(float3 n, float3 posWS, float h)
{
    float3 dpdx = ddx(posWS);
    float3 dpdy = ddy(posWS);
    float dhdx = ddx(h);
    float dhdy = ddy(h);
    float3 r1 = cross(dpdy, n);
    float3 r2 = cross(n, dpdx);
    float det = dot(dpdx, r1);
    float3 grad = (dhdx * r1 + dhdy * r2) / (abs(det) > 1e-12 ? det : 1e-12);
    return normalize(n - grad);
}

// ---------------------------------------------------------------------------------------------
// Jack-o'-lantern projector: light from a candle escaping through the carved shell.
// ---------------------------------------------------------------------------------------------
float4 PC_SampleJackMask(int i, float2 uv, float lod)
{
    if (i == 0) return SAMPLE_TEXTURE2D_LOD(_PC_JackMask0, sampler_linear_repeat, uv, lod);
    if (i == 1) return SAMPLE_TEXTURE2D_LOD(_PC_JackMask1, sampler_linear_repeat, uv, lod);
    if (i == 2) return SAMPLE_TEXTURE2D_LOD(_PC_JackMask2, sampler_linear_repeat, uv, lod);
    return SAMPLE_TEXTURE2D_LOD(_PC_JackMask3, sampler_linear_repeat, uv, lod);
}

// Returns rgb light arriving at posWS (already multiplied by N.L and attenuation).
float3 PC_JackLight(float3 posWS, float3 n)
{
    float3 sum = 0;
    [loop] for (int i = 0; i < PC_MAX_JACKS; i++)
    {
        if (i >= (int)_PC_JackCount) break;
        float4 cand = _PC_JackCandle[i];
        if (cand.w <= 0.0) continue;
        float3 L = posWS - cand.xyz;
        float d2 = dot(L, L);
        float range = _PC_JackColor[i].a;
        if (d2 > range * range) continue;
        float d = sqrt(d2);
        float3 ldir = L / max(d, 1e-4);
        float nl = dot(n, -ldir);
        if (nl <= 0.0) continue;

        float4x4 w2l = _PC_JackWorldToLocal[i];
        float3 cl = mul(w2l, float4(cand.xyz, 1.0)).xyz;
        float3 dl = normalize(mul((float3x3)w2l, ldir));
        float4 shape = _PC_JackShape[i];
        float3 s = float3(1.0 / shape.x, 1.0 / shape.y, 1.0 / shape.x);
        float3 o = cl * s;
        float3 dd = dl * s;
        float a = dot(dd, dd), b = dot(o, dd), c = dot(o, o) - 1.0;
        float t = (-b + sqrt(max(b * b - a * c, 0.0))) / a;
        float3 q = o + dd * t;
        float phi = atan2(q.z, q.x);
        phi = phi < 0.0 ? phi + PC_TWO_PI : phi;
        float theta = acos(clamp(q.y / max(length(q), 1e-4), -1.0, 1.0));
        float2 uv = float2(phi / PC_TWO_PI, theta / PC_PI);

        // Further surfaces see a blurrier image of the carving (finite flame size).
        float lod = clamp(log2(1.0 + d * 5.0) + 0.5, 0.0, 7.0);
        float4 m = PC_SampleJackMask(i, uv, lod);
        float cut = saturate(m.r * 1.15);
        float trans = cut + (1.0 - cut) * PC_ShellTransmission(m.g);
        float att = 1.0 / (1.0 + d2 * 9.0);
        att *= saturate(1.0 - d / range);
        sum += _PC_JackColor[i].rgb * cand.w * trans * att * saturate(nl);
    }
    return sum;
}

#endif

#ifndef LIMEN_COMMON_INCLUDED
#define LIMEN_COMMON_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

// Interleaved Gradient Noise (+/- 1/255) to prevent 8-bit color banding with HDR disabled
inline half LimenIGN(float2 screenPosPx)
{
    float3 magic = float3(0.06711056, 0.00583715, 52.9829189);
    float ign = frac(magic.z * frac(dot(screenPosPx, magic.xy)));
    return (half)((ign - 0.5) * (2.0 / 255.0));
}

// Subtle HDR-off filmic S-curve blend (deepens shadow grounding & softens highlight rolloff without clipping)
inline half3 LimenFilmicCurve(half3 x)
{
    half3 c = saturate(x);
    half3 s = c * c * (3.0h - 2.0h * c);
    return lerp(c, s, 0.18h);
}

// Exact shared 3-stop sky + horizon glow + soft sun/moon disc function
// Used identically by LIMEN_SkyFog and world fog so distant geometry melts invisibly into the sky.
inline half3 LimenEvalSky(
    float3 viewDir,
    half3 zenithColor,
    half3 midColor,
    half3 horizonColor,
    half3 groundColor,
    half3 sunColor,
    float3 sunDir,
    half sunSize,
    half horizonGlow)
{
    float y = viewDir.y;
    half upT = saturate((half)y);
    half midBlend = smoothstep(0.0h, 0.34h, upT);
    half zenBlend = smoothstep(0.20h, 0.88h, upT);

    half3 sky = lerp(horizonColor, midColor, midBlend);
    sky = lerp(sky, zenithColor, zenBlend);

    half downT = saturate((half)(-y) * 3.2h);
    sky = lerp(sky, groundColor, downT);

    half horizonBand = exp(-abs((half)y) * 8.5h) * horizonGlow;
    sky += sunColor * horizonBand * 0.20h;

    float3 sDir = normalize(sunDir + float3(0.0, 1e-5, 0.0));
    float sunDot = saturate(dot(viewDir, sDir));
    half sizeSafe = max(sunSize, 0.0005h);
    half disc = smoothstep(1.0h - sizeSafe * 1.75h, 1.0h - sizeSafe * 0.14h, (half)sunDot);
    half halo = pow((half)sunDot, 24.0h) * 0.18h * horizonGlow;
    // Soft pearl cap prevents clipped-white hotspots on sky disc or mirror reflection
    half3 safeSunCol = min(sunColor, half3(0.86h, 0.82h, 0.72h));
    sky = lerp(sky, safeSunCol, saturate(disc * 0.66h + halo));

    return min(saturate(sky), half3(0.88h, 0.85h, 0.78h));
}

inline half LimenComputeFogFactor(float distanceToCam, float fogStart, float fogDensity)
{
    float d = max(0.0, distanceToCam - fogStart);
    float f = 1.0 - exp(-pow(d * max(fogDensity, 0.0), 1.35));
    return saturate((half)f);
}

// Physically grounded mobile-VR twilight PBR lighting for textured architectural surfaces.
// Combines configurable key light (warm attic sun or cool moonlit slate), soft opposite-side fill,
// twilight hemisphere ambient, and non-clipping GGX microfacet specular (safe with HDR disabled).
inline half3 LimenEvalPbrLighting(
    half3 albedoLinear,
    float3 normalWS,
    float3 viewDirWS,
    float3 lightDirWS,
    half3 keyCol,
    half smoothness,
    half ambientLift,
    half specBoost,
    half ao,
    half heightT,
    half heightStrength)
{
    float3 n = normalize(normalWS);
    float3 v = normalize(viewDirWS);
    float3 lKey = normalize(lightDirWS + float3(1e-5, 1e-5, 0.0));
    float3 lFill = normalize(float3(-0.42, 0.48, 0.77));

    half diffKey = saturate(((half)dot(n, lKey) + 0.28h) / 1.28h);
    half diffFill = saturate(((half)dot(n, lFill) + 0.35h) / 1.35h);

    half3 fillCol = half3(0.56h, 0.54h, 0.62h);
    half hemiT = saturate((half)n.y * 0.5h + 0.5h);
    half3 hemiCol = lerp(half3(0.30h, 0.28h, 0.32h), half3(0.38h, 0.43h, 0.54h), hemiT);

    half3 irradiance = keyCol * (diffKey * 0.92h) + fillCol * (diffFill * 0.54h) + hemiCol * ambientLift;
    half3 diffuse = albedoLinear * irradiance;

    // Microfacet GGX specular + dielectric Fresnel sky sheen (strictly clamped for HDR-off VR)
    half rough = max(1.0h - smoothness, 0.08h);
    half a = rough * rough;
    half a2 = a * a;
    half ndotv = saturate((half)dot(n, v));
    half oneMinusV = 1.0h - ndotv;
    half oneMinusV2 = oneMinusV * oneMinusV;
    half fresnel = 0.04h + 0.96h * (oneMinusV2 * oneMinusV2 * oneMinusV);

    float3 hKey = normalize(lKey + v);
    half ndothKey = saturate((half)dot(n, hKey));
    half ndotlKey = saturate((half)dot(n, lKey));
    half denomKey = ndothKey * ndothKey * (a2 - 1.0h) + 1.0h;
    half specKey = min((a2 / max(3.14159h * denomKey * denomKey, 0.001h)) * fresnel * ndotlKey * 0.42h, 0.30h);

    float3 hFill = normalize(lFill + v);
    half ndothFill = saturate((half)dot(n, hFill));
    half ndotlFill = saturate((half)dot(n, lFill));
    half denomFill = ndothFill * ndothFill * (a2 - 1.0h) + 1.0h;
    half specFill = min((a2 / max(3.14159h * denomFill * denomFill, 0.001h)) * fresnel * ndotlFill * 0.24h, 0.18h);

    half skySheen = fresnel * smoothness * hemiT * 0.16h;
    half rimMask = fresnel * (0.28h + 0.72h * smoothness);
    half3 bounceRim = (keyCol * (diffKey * 0.13h) + half3(0.46h, 0.58h, 0.82h) * (diffFill * 0.12h)) * rimMask;
    half3 specular = (keyCol * specKey + fillCol * specFill + half3(0.78h, 0.82h, 0.92h) * skySheen + bounceRim) * specBoost;

    half aoEff = lerp(1.0h, ao, 0.68h);
    half heightMult = lerp(1.0h - heightStrength * 0.35h, 1.0h, heightT);
    return LimenFilmicCurve(min(diffuse * (aoEff * heightMult) + specular * aoEff, half3(0.92h, 0.90h, 0.86h)));
}

inline half3 LimenEvalPbrTwilightLighting(
    half3 albedoLinear,
    float3 normalWS,
    float3 viewDirWS,
    float3 lightDirWS,
    half smoothness,
    half ambientLift,
    half specBoost,
    half ao,
    half heightT,
    half heightStrength)
{
    return LimenEvalPbrLighting(
        albedoLinear, normalWS, viewDirWS, lightDirWS,
        half3(1.18h, 1.02h, 0.84h),
        smoothness, ambientLift, specBoost, ao, heightT, heightStrength);
}

// 3D UV-mapped Hero Prop Stereo PBR lighting (non-clipping HDR-off GGX + metallic-tinted specular).
// Keeps matte stone purely dielectric while giving smooth brass/gold/obsidian realistic tinted sheen.
inline half3 LimenEvalHeroPbrLighting(
    half3 albedoLinear,
    float3 normalWS,
    float3 viewDirWS,
    float3 lightDirWS,
    half3 keyCol,
    half smoothness,
    half metallicTint,
    half ambientLift,
    half specBoost,
    half ao,
    half heightT,
    half heightStrength)
{
    float3 n = normalize(normalWS);
    float3 v = normalize(viewDirWS);
    float3 lKey = normalize(lightDirWS + float3(1e-5, 1e-5, 0.0));
    float3 lFill = normalize(float3(-0.42, 0.48, 0.77));

    half diffKey = saturate(((half)dot(n, lKey) + 0.30h) / 1.30h);
    half diffFill = saturate(((half)dot(n, lFill) + 0.38h) / 1.38h);

    half3 fillCol = half3(0.58h, 0.56h, 0.64h);
    half hemiT = saturate((half)n.y * 0.5h + 0.5h);
    half3 hemiCol = lerp(half3(0.32h, 0.30h, 0.34h), half3(0.42h, 0.46h, 0.56h), hemiT);

    half3 irradiance = keyCol * (diffKey * 0.90h) + fillCol * (diffFill * 0.56h) + hemiCol * ambientLift;
    half3 diffuse = albedoLinear * irradiance;

    // Microfacet GGX specular with metallic F0 tinting on smooth metallic surfaces
    half rough = max(1.0h - smoothness, 0.10h);
    half a = rough * rough;
    half a2 = a * a;
    half ndotv = saturate((half)dot(n, v));
    half oneMinusV = 1.0h - ndotv;
    half oneMinusV2 = oneMinusV * oneMinusV;
    half schlick = oneMinusV2 * oneMinusV2 * oneMinusV;

    half metalMask = metallicTint * smoothstep(0.26h, 0.70h, smoothness);
    half3 f0 = lerp(half3(0.04h, 0.04h, 0.04h), saturate(albedoLinear * 1.40h + 0.14h), metalMask);
    half3 fresnel = f0 + (1.0h - f0) * schlick;

    float3 hKey = normalize(lKey + v);
    half ndothKey = saturate((half)dot(n, hKey));
    half ndotlKey = saturate((half)dot(n, lKey));
    half denomKey = ndothKey * ndothKey * (a2 - 1.0h) + 1.0h;
    half dKey = min((a2 / max(3.14159h * denomKey * denomKey, 0.002h)) * ndotlKey * 0.38h, 0.36h);

    float3 hFill = normalize(lFill + v);
    half ndothFill = saturate((half)dot(n, hFill));
    half ndotlFill = saturate((half)dot(n, lFill));
    half denomFill = ndothFill * ndothFill * (a2 - 1.0h) + 1.0h;
    half dFill = min((a2 / max(3.14159h * denomFill * denomFill, 0.002h)) * ndotlFill * 0.22h, 0.20h);

    half3 envTint = lerp(half3(0.76h, 0.80h, 0.90h), saturate(albedoLinear * 1.50h + 0.18h), metalMask);
    half3 skySheen = fresnel * smoothness * (0.35h + 0.65h * hemiT) * 0.18h * envTint;
    half3 heroBounceRim = (keyCol * (diffKey * 0.11h) + half3(0.48h, 0.60h, 0.84h) * (diffFill * 0.11h)) * fresnel * (0.30h + 0.70h * smoothness);
    half3 specular = (keyCol * (fresnel * dKey) + fillCol * (fresnel * dFill) + skySheen + heroBounceRim) * specBoost;

    half aoEff = lerp(1.0h, ao, 0.58h);
    half heightMult = lerp(1.0h - heightStrength * 0.20h, 1.0h, heightT);
    return LimenFilmicCurve(min(diffuse * (aoEff * heightMult) + specular * aoEff, half3(0.93h, 0.90h, 0.86h)));
}

#endif // LIMEN_COMMON_INCLUDED

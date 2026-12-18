Shader "Limen/TriTone"
{
    Properties
    {
        _TopColor ("Top Face Color", Color) = (0.85, 0.81, 0.75, 1)
        _LitSideColor ("Lit Side Color", Color) = (0.72, 0.65, 0.56, 1)
        _DarkSideColor ("Dark Side Color (Cooler)", Color) = (0.36, 0.41, 0.49, 1)
        _BottomTint ("Vertical Bottom Tint", Color) = (0.28, 0.32, 0.39, 1)
        _LightDir ("Key Direction", Vector) = (0.52, 0.68, -0.52, 0)
        _HeightMin ("Gradient Height Min", Float) = 0.0
        _HeightMax ("Gradient Height Max", Float) = 18.0
        _HeightGradientStrength ("Height Gradient Strength", Range(0, 1)) = 0.28
        _AOStrength ("Vertex AO Strength", Range(0, 1)) = 1.0
        _EmissionColor ("Accent Emission Color", Color) = (0.85, 0.54, 0.24, 1)
        _EmissionStrength ("Accent Emission Strength", Range(0, 2)) = 0.0
        _AtticLocalLights ("Attic Analytical Local Lights (0=Off, 1=On)", Range(0, 1)) = 0.0

        [Header(PBR Texture Suite)]
        _UsePbrTex ("Use PBR Mode (0=Off, 1=Triplanar, 2=UV)", Range(0, 2)) = 0.0
        _BaseMap ("PBR Albedo (RGB) + Smoothness (A)", 2D) = "white" {}
        _BumpMap ("PBR Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Range(0, 2)) = 1.0
        _Smoothness ("PBR Smoothness", Range(0.02, 0.85)) = 0.25
        _AlbedoGain ("PBR Linear Gain (RGB=Gain, W=AmbientLift)", Vector) = (1.6, 1.55, 1.5, 0.92)
        _TexTileScale ("Tile Scale (X=U, Y=V, Z=SwapFloorUV/HeroTBN, W=SpecBoost)", Vector) = (0.365, 0.365, 0.0, 1.0)
        _KeyLightColor ("PBR Key Light Color", Color) = (1.18, 1.02, 0.84, 1)

        [Header(Exact Horizon Fog)]
        _ZenithColor ("Sky Zenith", Color) = (0.25, 0.34, 0.45, 1)
        _MidSkyColor ("Sky Mid", Color) = (0.45, 0.54, 0.64, 1)
        _HorizonColor ("Sky Horizon", Color) = (0.76, 0.72, 0.66, 1)
        _GroundFogColor ("Ground Fog", Color) = (0.42, 0.46, 0.52, 1)
        _SunColor ("Sun / Moon Color", Color) = (0.91, 0.83, 0.68, 1)
        _SunDir ("Sun / Moon Direction", Vector) = (0.35, 0.42, 0.84, 0)
        _SunSize ("Sun / Moon Size", Range(0.001, 0.08)) = 0.012
        _HorizonGlow ("Horizon Glow", Range(0, 1.5)) = 0.55
        _FogStart ("Fog Start", Float) = 16.0
        _FogDensity ("Fog Density", Float) = 0.0085

        [Header(Portal Stencil)]
        _StencilRef ("Stencil Ref", Float) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _StencilComp ("Stencil Comp", Float) = 8
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "LimenTriToneForward"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            Stencil
            {
                Ref [_StencilRef]
                Comp [_StencilComp]
                Pass Keep
            }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "LimenCommon.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap);
            SAMPLER(sampler_BumpMap);

            // Global finale fade (0 = normal Attic local lights active, 1 = faded out during wall fold)
            half _LimenAtticFinaleFade;

            CBUFFER_START(UnityPerMaterial)
                half4 _TopColor;
                half4 _LitSideColor;
                half4 _DarkSideColor;
                half4 _BottomTint;
                float4 _LightDir;
                float _HeightMin;
                float _HeightMax;
                half _HeightGradientStrength;
                half _AOStrength;
                half4 _EmissionColor;
                half _EmissionStrength;
                half _AtticLocalLights;

                half _UsePbrTex;
                half _BumpScale;
                half _Smoothness;
                float4 _AlbedoGain;
                float4 _TexTileScale;
                half4 _KeyLightColor;

                half4 _ZenithColor;
                half4 _MidSkyColor;
                half4 _HorizonColor;
                half4 _GroundFogColor;
                half4 _SunColor;
                float4 _SunDir;
                half _SunSize;
                half _HorizonGlow;
                float _FogStart;
                float _FogDensity;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
                half4  color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
                float3 normalOS   : TEXCOORD3;
                float2 uv         : TEXCOORD4;
                float4 tangentWS  : TEXCOORD5;
                half4  color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                VertexPositionInputs posInputs = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = posInputs.positionCS;
                o.positionWS = posInputs.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                float3 tanWS = TransformObjectToWorldDir(v.tangentOS.xyz);
                float tanLenSq = dot(tanWS, tanWS);
                o.tangentWS = (tanLenSq > 1e-6)
                    ? float4(tanWS * rsqrt(tanLenSq), v.tangentOS.w * GetOddNegativeScale())
                    : float4(0.0, 0.0, 0.0, 1.0);
                o.positionOS = v.positionOS.xyz;
                o.normalOS = v.normalOS;
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float3 camPos = GetCameraPositionWS();
                float3 toFrag = i.positionWS - camPos;
                float dist = length(toFrag);
                float3 viewDir = toFrag / max(dist, 0.0001);

                float span = max(0.001, _HeightMax - _HeightMin);
                half hT = saturate((half)((i.positionWS.y - _HeightMin) / span));
                half ao = lerp(1.0h, saturate(i.color.r), _AOStrength);

                half3 baseCol;
                float3 nLightWS = normalize(i.normalWS + float3(1e-6, 1e-6, 1e-6));
                bool appliedSelectiveEmission = false;
                if (_UsePbrTex > 1.5h)
                {
                    if (_TexTileScale.z > 0.5)
                    {
                        // Full 3D Tangent-Space UV-mapped Stereo PBR (Hero Relics & Attic Oil Lantern)
                        float2 uv = saturate(i.uv * _TexTileScale.xy);
                        half4 albSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
                        half3 albedo = albSample.rgb * (half3)_AlbedoGain.rgb;
                        half localSmooth = clamp(_Smoothness * albSample.a, 0.04h, 0.85h);

                        float3 nWS = normalize(i.normalWS + float3(1e-6, 1e-6, 1e-6));
                        float3 tWS = i.tangentWS.xyz;
                        if (dot(tWS, tWS) > 0.25)
                        {
                            float3 orthoT = tWS - nWS * dot(nWS, tWS);
                            float orthoSq = dot(orthoT, orthoT);
                            if (orthoSq > 1e-5)
                            {
                                tWS = orthoT * rsqrt(orthoSq);
                                float3 bWS = cross(nWS, tWS) * i.tangentWS.w;
                                float3 tn = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv), _BumpScale);
                                nWS = normalize(tWS * tn.x + bWS * tn.y + nWS * tn.z);
                            }
                        }
                        nLightWS = nWS;

                        half metallicTint = saturate((half)(_TexTileScale.z - 1.0));
                        baseCol = LimenEvalHeroPbrLighting(
                            albedo, nWS, -viewDir, _LightDir.xyz, _KeyLightColor.rgb,
                            localSmooth, metallicTint, (half)_AlbedoGain.w, (half)_TexTileScale.w,
                            ao, hT, _HeightGradientStrength);

                        // Albedo-weighted luminous self-glow preserves dark sculpted crevices while lighting amber glass & crystal
                        baseCol = min(baseCol + albedo * _EmissionColor.rgb * _EmissionStrength, half3(0.94h, 0.91h, 0.87h));
                        appliedSelectiveEmission = true;
                    }
                    else
                    {
                        // UV-mapped non-tiled Stereo PBR (used for Attic Vintage Persian Kilim Rug)
                        float3 nOS = normalize(i.normalOS + float3(1e-6, 1e-6, 1e-6));
                        float2 uv = saturate(i.uv * _TexTileScale.xy);

                        half4 albSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
                        half3 albedo = albSample.rgb * (half3)_AlbedoGain.rgb;
                        half localSmooth = clamp(_Smoothness * albSample.a, 0.02h, 0.85h);

                        // Warm dark woven wool selvedge darkening along the sloped/vertical rug edge bevel
                        half topMask = smoothstep(0.50h, 0.95h, saturate((half)nOS.y));
                        albedo *= lerp(0.58h, 1.0h, topMask);

                        float3 tn = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv), _BumpScale);
                        float3 nPerturbedOS = normalize(float3(nOS.x + tn.x * (float)topMask, nOS.y, nOS.z + tn.y * (float)topMask));
                        float3 nWS = normalize(TransformObjectToWorldNormal(nPerturbedOS));
                        nLightWS = nWS;

                        baseCol = LimenEvalPbrLighting(
                            albedo, nWS, -viewDir, _LightDir.xyz, _KeyLightColor.rgb,
                            localSmooth, (half)_AlbedoGain.w, (half)_TexTileScale.w,
                            ao, hT, _HeightGradientStrength);
                    }
                }
                else if (_UsePbrTex > 0.5h)
                {
                    float3 nOS = normalize(i.normalOS + float3(1e-6, 1e-6, 1e-6));
                    float3 an = abs(nOS);
                    float3 w = pow(an, 8.0);
                    w /= max(w.x + w.y + w.z, 1e-5);

                    float2 tile = _TexTileScale.xy;
                    float2 uvX = float2(i.positionOS.z, i.positionOS.y) * tile;
                    float2 uvY = (_TexTileScale.z > 0.5)
                        ? float2(i.positionOS.z, i.positionOS.x) * tile
                        : float2(i.positionOS.x, i.positionOS.z) * tile;
                    float2 uvZ = float2(i.positionOS.x, i.positionOS.y) * tile;

                    half4 albX = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvX);
                    half4 albY = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvY);
                    half4 albZ = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvZ);
                    half4 albMix = albX * (half)w.x + albY * (half)w.y + albZ * (half)w.z;
                    half microVar = (half)(sin(i.positionWS.x * 2.7 + i.positionWS.z * 2.1) * cos(i.positionWS.y * 3.1 - i.positionWS.x * 1.9));
                    half3 albedo = albMix.rgb * (half3)_AlbedoGain.rgb * (1.0h + microVar * 0.038h);
                    half localSmooth = clamp(_Smoothness * albMix.a, 0.02h, 0.85h);

                    float3 tnX = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvX), _BumpScale);
                    float3 tnY = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvY), _BumpScale);
                    float3 tnZ = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvZ), _BumpScale);

                    float3 nX = float3(nOS.x, nOS.y + tnX.y, nOS.z + tnX.x);
                    float3 nY = (_TexTileScale.z > 0.5)
                        ? float3(nOS.x + tnY.y, nOS.y, nOS.z + tnY.x)
                        : float3(nOS.x + tnY.x, nOS.y, nOS.z + tnY.y);
                    float3 nZ = float3(nOS.x + tnZ.x, nOS.y + tnZ.y, nOS.z);

                    float3 nPerturbedOS = normalize(nX * w.x + nY * w.y + nZ * w.z);
                    float3 nWS = normalize(TransformObjectToWorldNormal(nPerturbedOS));
                    nLightWS = nWS;

                    baseCol = LimenEvalPbrLighting(
                        albedo, nWS, -viewDir, _LightDir.xyz, _KeyLightColor.rgb,
                        localSmooth, (half)_AlbedoGain.w, (half)_TexTileScale.w,
                        ao, hT, _HeightGradientStrength);
                }
                else
                {
                    float3 n = normalize(i.normalWS);
                    nLightWS = n;
                    float3 l = normalize(_LightDir.xyz + float3(1e-5, 1e-5, 0.0));

                    // Tri-face architectural lighting (Top / Lit-Side / Cooler Dark-Side)
                    half upMask = smoothstep(0.32h, 0.78h, saturate((half)n.y));
                    float2 nXZ = n.xz;
                    float nXZLen = length(nXZ);
                    float2 lXZ = normalize(l.xz + float2(1e-5, 0.0));
                    half sideDot = (nXZLen > 0.001) ? (half)(dot(nXZ / nXZLen, lXZ) * 0.5 + 0.5) : 0.5h;
                    half sideLit = smoothstep(0.24h, 0.76h, sideDot);

                    half3 sideCol = lerp(_DarkSideColor.rgb, _LitSideColor.rgb, sideLit);
                    baseCol = lerp(sideCol, _TopColor.rgb, upMask);

                    // Subtle cool bounce on downward-facing soffits
                    half downMask = saturate((half)(-n.y));
                    baseCol = lerp(baseCol, _DarkSideColor.rgb * 0.80h, downMask * 0.55h);

                    // Vertical height gradient
                    half3 bottomMixed = lerp(baseCol, _BottomTint.rgb, _HeightGradientStrength);
                    baseCol = lerp(bottomMixed, baseCol, hT);

                    // Vertex-color AO (darkening base & chamfer crevices)
                    baseCol *= ao;
                }

                // Zero-renderer world-space Attic analytical local lighting (strictly stereo-consistent, faded out in Finale)
                if (_AtticLocalLights > 0.01h)
                {
                    half localLightWeight = _AtticLocalLights * saturate(1.0h - _LimenAtticFinaleFade);
                    if (localLightWeight > 0.005h)
                    {
                        // Architectural contact AO along floor-wall seams (0..0.28m), ceiling-rafter eaves (2.82..3.32m), and Attic wall corners
                        half verticalMask = saturate(1.0h - abs((half)nLightWS.y) * 2.0h);
                        half floorBaseAo = lerp(0.78h, 1.0h, saturate((half)(i.positionWS.y / 0.28)));
                        half ceilMask = saturate(1.0h - max((half)nLightWS.y, 0.0h) * 1.6h);
                        half ceilBaseAo = lerp(1.0h, 0.82h, smoothstep(2.82h, 3.32h, (half)i.positionWS.y));
                        half cornerX = smoothstep(2.15h, 2.85h, (half)abs(i.positionWS.x));
                        half cornerZ = smoothstep(1.85h, 2.55h, (half)abs(i.positionWS.z));
                        half cornerAo = lerp(1.0h, 0.88h, cornerX * cornerZ);
                        half archAo = lerp(1.0h, floorBaseAo, verticalMask) * lerp(1.0h, ceilBaseAo, ceilMask) * cornerAo;
                        baseCol *= lerp(1.0h, archAo, localLightWeight);

                        half3 localLight = half3(0.0h, 0.0h, 0.0h);

                        // (a) Attic Oil Lantern warm amber pool on desk tabletop & right-hand relic edges
                        float3 toLamp = float3(-0.905, 1.115, -0.108) - i.positionWS;
                        float lampDistSq = dot(toLamp, toLamp);
                        if (lampDistSq < 0.88)
                        {
                            float lampDist = sqrt(lampDistSq + 1e-5);
                            float3 lampDir = toLamp / lampDist;
                            half lampAtten = (half)(smoothstep(0.92, 0.08, lampDist) / (1.0 + lampDistSq * 4.2));
                            half lampNdl = saturate((half)dot(nLightWS, lampDir) * 0.72h + 0.28h);
                            localLight += half3(1.00h, 0.65h, 0.28h) * (lampAtten * lampNdl * 0.23h);
                        }

                        // (b) Door 1 (Colossus City) warm sunlight trapezoid onto floor/rug edge + inner golden jamb bounce
                        float d1Dz = 1.65 - i.positionWS.z;
                        if (d1Dz > -0.22 && d1Dz < 1.85)
                        {
                            float d1HalfW = 0.68 + max(d1Dz, 0.0) * 0.24;
                            float d1XMask = smoothstep(d1HalfW + 0.18, d1HalfW - 0.10, abs(i.positionWS.x));
                            float d1FloorY = smoothstep(0.30, 0.03, abs(i.positionWS.y));
                            float d1FloorZ = smoothstep(-0.08, 0.12, d1Dz) * smoothstep(1.78, 0.18, d1Dz);
                            half d1Up = saturate((half)nLightWS.y);
                            localLight += half3(1.00h, 0.83h, 0.54h) * ((half)(d1XMask * d1FloorY * d1FloorZ) * d1Up * 0.18h);

                            float d1FrameZ = smoothstep(0.24, 0.02, abs(d1Dz));
                            float d1FrameY = smoothstep(2.48, 2.20, i.positionWS.y) * smoothstep(-0.05, 0.10, i.positionWS.y);
                            float d1JambRing = smoothstep(0.92, 0.66, abs(i.positionWS.x));
                            half d1FacingIn = saturate((half)(-nLightWS.x * sign(i.positionWS.x) * 0.65 + (-nLightWS.y) * 0.45 + (-nLightWS.z) * 0.30));
                            localLight += half3(1.00h, 0.79h, 0.46h) * ((half)(d1FrameZ * d1FrameY * d1JambRing) * d1FacingIn * 0.16h);
                        }

                        // (c) Door 2 (Still Sea) cool moonlit-blue rim onto floor, left doorframe & lower relic shelf
                        float2 d2Rel = i.positionWS.xz - float2(-2.15, 0.85);
                        float d2Fwd = dot(d2Rel, float2(0.76604, -0.64279));
                        float d2Side = dot(d2Rel, float2(0.64279, 0.76604));
                        if (d2Fwd > -0.22 && d2Fwd < 1.35)
                        {
                            float d2HalfW = 0.58 + max(d2Fwd, 0.0) * 0.24;
                            float d2XMask = smoothstep(d2HalfW + 0.20, d2HalfW - 0.12, abs(d2Side));
                            float d2DepthFade = smoothstep(-0.10, 0.12, d2Fwd) * smoothstep(1.28, 0.10, d2Fwd);
                            float d2HeightFade = smoothstep(2.35, 0.15, i.positionWS.y);
                            half d2DirDot = saturate((half)dot(nLightWS, float3(-0.76604, 0.38, 0.64279)) * 0.65h + 0.35h);
                            localLight += half3(0.32h, 0.56h, 0.96h) * ((half)(d2XMask * d2DepthFade * d2HeightFade) * d2DirDot * 0.13h);
                        }

                        // (d) Door 3 (Backstage) subtle magenta light leak seeping out around bottom/right seam
                        float2 d3Rel = i.positionWS.xz - float2(1.75, 0.85);
                        float d3Fwd = dot(d3Rel, float2(-0.86603, -0.50000));
                        float d3Side = dot(d3Rel, float2(-0.50000, 0.86603));
                        if (d3Fwd > -0.20 && d3Fwd < 0.72 && abs(d3Side) < 0.82)
                        {
                            float d3FloorCrack = smoothstep(0.28, 0.01, abs(i.positionWS.y))
                                               * smoothstep(0.66, 0.42, abs(d3Side))
                                               * smoothstep(-0.12, 0.08, d3Fwd) * smoothstep(0.68, 0.08, d3Fwd);
                            float d3RightSeam = smoothstep(0.16, 0.02, abs(d3Side - 0.56))
                                              * smoothstep(0.20, 0.02, abs(d3Fwd - 0.05))
                                              * smoothstep(1.65, 0.10, i.positionWS.y) * smoothstep(-0.02, 0.06, i.positionWS.y);
                            localLight += half3(0.88h, 0.24h, 0.94h) * ((half)saturate(d3FloorCrack * 0.85 + d3RightSeam * 1.15) * 0.14h);
                        }

                        // (e) Oblique West clerestory mullioned skylight patch matching fixed AtticSunbeamShaft
                        float3 relBeam = i.positionWS - float3(-2.55, 3.08, 0.10);
                        float3 beamDir = float3(0.71950, -0.69333, 0.03925);
                        float along = dot(relBeam, beamDir);
                        if (along > 0.35 && along < 5.55)
                        {
                            float uWin = dot(relBeam, float3(0.05446, 0.0, -0.99852));
                            float vWin = dot(relBeam, float3(0.69230, 0.72058, 0.03776));
                            float halfU = 0.78 + along * 0.045;
                            float halfV = 0.44 + along * 0.035;
                            float rectMask = smoothstep(halfU + 0.14, halfU - 0.08, abs(uWin))
                                           * smoothstep(halfV + 0.12, halfV - 0.06, abs(vWin));
                            float mullionV = smoothstep(0.030, 0.072, abs(uWin));
                            float mullionH = smoothstep(0.024, 0.062, abs(vWin));
                            float beamFade = smoothstep(0.40, 1.10, along) * smoothstep(5.45, 3.85, along);
                            half sunFace = saturate((half)dot(nLightWS, -beamDir));
                            half skyPatch = (half)(rectMask * mullionV * mullionH * beamFade) * smoothstep(0.06h, 0.45h, sunFace);
                            localLight += half3(1.00h, 0.90h, 0.68h) * (skyPatch * 0.18h);
                        }

                        baseCol = min(baseCol + localLight * localLightWeight, half3(0.94h, 0.92h, 0.88h));
                    }
                }

                // Controlled emissive accent (i.color.a allows subtle reflection attenuation while normal geometry stays 1.0)
                if (!appliedSelectiveEmission)
                {
                    baseCol += _EmissionColor.rgb * (_EmissionStrength * saturate(i.color.a));
                }

                // Exact horizon fog matched to LIMEN_SkyFog
                half fogFactor = LimenComputeFogFactor(dist, _FogStart, _FogDensity);
                half3 fogCol = LimenEvalSky(
                    viewDir,
                    _ZenithColor.rgb,
                    _MidSkyColor.rgb,
                    _HorizonColor.rgb,
                    _GroundFogColor.rgb,
                    _SunColor.rgb,
                    _SunDir.xyz,
                    _SunSize,
                    _HorizonGlow);

                half3 finalCol = lerp(baseCol, fogCol, fogFactor);
                finalCol = saturate(finalCol + LimenIGN(i.positionCS.xy));
                return half4(finalCol, 1.0h);
            }
            ENDHLSL
        }
    }
}

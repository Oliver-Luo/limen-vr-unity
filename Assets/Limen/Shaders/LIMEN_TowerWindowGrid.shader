Shader "Limen/TowerWindowGrid"
{
    Properties
    {
        _TopColor ("Top Face Color", Color) = (0.85, 0.81, 0.76, 1)
        _LitSideColor ("Lit Side Color", Color) = (0.72, 0.69, 0.64, 1)
        _DarkSideColor ("Dark Side Color", Color) = (0.29, 0.35, 0.42, 1)
        _BottomTint ("Vertical Bottom Tint", Color) = (0.24, 0.30, 0.37, 1)
        _LightDir ("Key Direction", Vector) = (0.42, 0.66, 0.62, 0)
        _HeightMin ("Gradient Height Min", Float) = -20.0
        _HeightMax ("Gradient Height Max", Float) = 90.0
        _HeightGradientStrength ("Height Gradient Strength", Range(0, 1)) = 0.28
        _AOStrength ("Vertex AO Strength", Range(0, 1)) = 1.0

        [Header(PBR Stone Facade Suite)]
        _UsePbrTex ("Use PBR Texture", Range(0, 1)) = 0.0
        _BaseMap ("PBR Albedo (RGB) + Smoothness (A)", 2D) = "white" {}
        _BumpMap ("PBR Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Range(0, 2)) = 1.0
        _Smoothness ("PBR Smoothness", Range(0.02, 0.85)) = 0.26
        _AlbedoGain ("PBR Linear Gain (RGB=Gain, W=AmbientLift)", Vector) = (0.60, 0.64, 0.72, 0.84)
        _TexTileScale ("Tile Scale (X=U, Y=V, Z=SwapFloorUV, W=SpecBoost)", Vector) = (0.075, 0.075, 0.0, 0.85)
        _KeyLightColor ("PBR Key Light Color", Color) = (1.18, 1.04, 0.86, 1)

        [Header(Architectural Window Grid Emission)]
        _WindowTex ("Window Grid Mask", 2D) = "black" {}
        _WindowColor ("Warm Window Glow", Color) = (0.94, 0.72, 0.38, 1)
        _WindowTile ("Window Tiling (X=Horiz, Y=Vert)", Vector) = (0.11, 0.055, 0, 0)
        _LitProgress ("Floor-by-Floor Lit Progress", Range(0, 1)) = 0.0
        _TowerLocalMaxY ("Tower Local Max Height", Float) = 156.0

        [Header(Blueprint Vignette Override)]
        _BlueprintMix ("Blueprint Wireframe Mix", Range(0, 1)) = 0.0
        _BlueprintColor ("Blueprint Rib Color", Color) = (0.85, 0.34, 0.94, 1)
        _CoreGlowColor ("Inner Golden Core Glow", Color) = (0.96, 0.76, 0.38, 1)

        [Header(Exact Horizon Fog)]
        _ZenithColor ("Sky Zenith", Color) = (0.24, 0.33, 0.43, 1)
        _MidSkyColor ("Sky Mid", Color) = (0.44, 0.53, 0.62, 1)
        _HorizonColor ("Sky Horizon", Color) = (0.79, 0.75, 0.70, 1)
        _GroundFogColor ("Ground Fog", Color) = (0.55, 0.58, 0.63, 1)
        _SunColor ("Sun Color", Color) = (0.91, 0.84, 0.72, 1)
        _SunDir ("Sun Direction", Vector) = (0.28, 0.32, 0.90, 0)
        _SunSize ("Sun Size", Range(0.001, 0.08)) = 0.009
        _HorizonGlow ("Horizon Glow", Range(0, 1.5)) = 0.74
        _FogStart ("Fog Start", Float) = 18.0
        _FogDensity ("Fog Density", Float) = 0.0068

        [Header(Portal Stencil)]
        _StencilRef ("Stencil Ref", Float) = 1
        [Enum(UnityEngine.Rendering.CompareFunction)] _StencilComp ("Stencil Comp", Float) = 3
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry+20"
        }

        Pass
        {
            Name "LimenTowerWindowGridForward"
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

            TEXTURE2D(_WindowTex);
            SAMPLER(sampler_WindowTex);
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap);
            SAMPLER(sampler_BumpMap);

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

                half _UsePbrTex;
                half _BumpScale;
                half _Smoothness;
                float4 _AlbedoGain;
                float4 _TexTileScale;
                half4 _KeyLightColor;

                float4 _WindowTex_ST;
                half4 _WindowColor;
                float4 _WindowTile;
                half _LitProgress;
                float _TowerLocalMaxY;

                half _BlueprintMix;
                half4 _BlueprintColor;
                half4 _CoreGlowColor;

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
                half4  color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 positionOS : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                float3 normalOS   : TEXCOORD3;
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
                o.positionOS = v.positionOS.xyz;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.normalOS = v.normalOS;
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
                if (_UsePbrTex > 0.5h)
                {
                    float3 nOS = normalize(i.normalOS + float3(1e-6, 1e-6, 1e-6));
                    float3 an = abs(nOS);
                    float3 w = pow(an, 8.0);
                    w /= max(w.x + w.y + w.z, 1e-5);

                    float2 tile = _TexTileScale.xy;
                    float2 uvX = float2(i.positionOS.z, i.positionOS.y) * tile;
                    float2 uvY = float2(i.positionOS.x, i.positionOS.z) * tile;
                    float2 uvZ = float2(i.positionOS.x, i.positionOS.y) * tile;

                    half4 albX = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvX);
                    half4 albY = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvY);
                    half4 albZ = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvZ);
                    half4 albMix = albX * (half)w.x + albY * (half)w.y + albZ * (half)w.z;
                    half3 albedo = albMix.rgb * (half3)_AlbedoGain.rgb;
                    half localSmooth = clamp(_Smoothness * albMix.a, 0.02h, 0.85h);

                    float3 tnX = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvX), _BumpScale);
                    float3 tnY = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvY), _BumpScale);
                    float3 tnZ = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvZ), _BumpScale);

                    float3 nX = float3(nOS.x, nOS.y + tnX.y, nOS.z + tnX.x);
                    float3 nY = float3(nOS.x + tnY.x, nOS.y, nOS.z + tnY.y);
                    float3 nZ = float3(nOS.x + tnZ.x, nOS.y + tnZ.y, nOS.z);

                    float3 nPerturbedOS = normalize(nX * w.x + nY * w.y + nZ * w.z);
                    float3 nWS = normalize(TransformObjectToWorldNormal(nPerturbedOS));

                    baseCol = LimenEvalPbrLighting(
                        albedo, nWS, -viewDir, _LightDir.xyz, _KeyLightColor.rgb,
                        localSmooth, (half)_AlbedoGain.w, (half)_TexTileScale.w,
                        ao, hT, _HeightGradientStrength);
                }
                else
                {
                    float3 n = normalize(i.normalWS);
                    float3 l = normalize(_LightDir.xyz + float3(1e-5, 1e-5, 0.0));

                    half upMask = smoothstep(0.32h, 0.78h, saturate((half)n.y));
                    float2 nXZ = n.xz;
                    float nXZLen = length(nXZ);
                    float2 lXZ = normalize(l.xz + float2(1e-5, 0.0));
                    half sideDot = (nXZLen > 0.001) ? (half)(dot(nXZ / nXZLen, lXZ) * 0.5 + 0.5) : 0.5h;
                    half sideLit = smoothstep(0.24h, 0.76h, sideDot);

                    half3 sideCol = lerp(_DarkSideColor.rgb, _LitSideColor.rgb, sideLit);
                    baseCol = lerp(sideCol, _TopColor.rgb, upMask);

                    baseCol = lerp(lerp(baseCol, _BottomTint.rgb, _HeightGradientStrength), baseCol, hT);
                    baseCol *= ao;
                }

                // Object-space box-projected illuminated architectural window grid on vertical walls ONLY
                float3 absNO = abs(normalize(i.normalOS));
                half wallMask = smoothstep(0.45h, 0.85h, (half)(1.0 - absNO.y));
                float horizCoord = (absNO.x > absNO.z) ? i.positionOS.z : i.positionOS.x;
                float2 winUV = float2(horizCoord * _WindowTile.x, i.positionOS.y * _WindowTile.y);
                half winSample = SAMPLE_TEXTURE2D(_WindowTex, sampler_WindowTex, winUV).r;

                // Floor-by-floor illumination from bottom to top as _LitProgress ramps 0 -> 1
                half localNormY = saturate((half)((i.positionOS.y - 45.0) / max(1.0, _TowerLocalMaxY - 58.0)));
                half floorReveal = smoothstep(localNormY - 0.06h, localNormY + 0.03h, _LitProgress * 1.08h);
                // Keep top spire cap architectural stone without windows
                half belowSpire = 1.0h - smoothstep((half)(_TowerLocalMaxY - 14.0), (half)(_TowerLocalMaxY - 8.0), (half)i.positionOS.y);
                half windowGlow = winSample * wallMask * floorReveal * belowSpire;

                // Replace stone with warm sunlit-amber luminous window glass
                baseCol = lerp(baseCol, _WindowColor.rgb, windowGlow * 0.92h);
                baseCol += _WindowColor.rgb * windowGlow * 0.25h;

                // Vignette 2: Magenta Cube strips concrete facade into luminous wireframe blueprint ribs + warm golden core
                if (_BlueprintMix > 0.005h)
                {
                    float gx = abs(frac(horizCoord * 0.28 + 0.5) - 0.5);
                    float gy = abs(frac(i.positionOS.y * 0.16 + 0.5) - 0.5);
                    float ribX = 1.0 - smoothstep(0.035, 0.085, gx);
                    float ribY = 1.0 - smoothstep(0.035, 0.090, gy);
                    half ribMask = saturate((half)max(ribX, ribY));
                    half scanWave = (half)(0.5 + 0.5 * sin(i.positionOS.y * 0.18 - _Time.y * 2.4));
                    half3 darkVoid = half3(0.09h, 0.11h, 0.18h);
                    half coreProximity = saturate((half)(1.0 - abs(horizCoord) * 0.095));
                    half3 coreCol = _CoreGlowColor.rgb * (0.45h + 0.55h * scanWave) * coreProximity;
                    half3 blueprintCol = lerp(darkVoid + coreCol * 0.65h, _BlueprintColor.rgb * (0.85h + 0.35h * scanWave), ribMask);
                    baseCol = lerp(baseCol, blueprintCol, _BlueprintMix);
                    windowGlow = max(windowGlow, ribMask * _BlueprintMix * 0.85h);
                }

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

                // Let glowing amber windows pierce slightly further through the morning mist!
                half effectiveFog = fogFactor * lerp(1.0h, 0.58h, windowGlow);
                half3 finalCol = lerp(baseCol, fogCol, effectiveFog);
                finalCol = saturate(finalCol + LimenIGN(i.positionCS.xy));
                return half4(finalCol, 1.0h);
            }
            ENDHLSL
        }
    }
}

Shader "Limen/Door4Arch"
{
    Properties
    {
        _TopColor ("Top Face Color", Color) = (0.34, 0.25, 0.19, 1)
        _LitSideColor ("Lit Side Color", Color) = (0.27, 0.20, 0.16, 1)
        _DarkSideColor ("Dark Side Color", Color) = (0.14, 0.14, 0.19, 1)
        _BottomTint ("Vertical Bottom Tint", Color) = (0.11, 0.12, 0.17, 1)
        _LightDir ("Key Direction", Vector) = (0.58, 0.65, -0.49, 0)
        _HeightMin ("Gradient Height Min", Float) = 0.0
        _HeightMax ("Gradient Height Max", Float) = 3.2
        _HeightGradientStrength ("Height Gradient Strength", Range(0, 1)) = 0.22
        _AOStrength ("Vertex AO Strength", Range(0, 1)) = 1.0

        [Header(Socket Ignition Glow)]
        _SocketUnlitColor ("Unlit Socket Bronze", Color) = (0.20, 0.19, 0.24, 1)
        _SocketLitColor ("Lit Socket Gold", Color) = (0.96, 0.84, 0.54, 1)
        _AwakenGlow ("Arch Awaken Warmth", Range(0, 1)) = 0.0

        [Header(PBR Texture Suite)]
        _UsePbrTex ("Use PBR Texture", Range(0, 1)) = 0.0
        _BaseMap ("PBR Albedo Map", 2D) = "white" {}
        _BumpMap ("PBR Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Range(0, 2)) = 1.0
        _Smoothness ("PBR Smoothness", Range(0.02, 0.85)) = 0.35
        _AlbedoGain ("PBR Linear Gain (RGB=Gain, W=AmbientLift)", Vector) = (1.85, 1.80, 1.72, 1.05)
        _TexTileScale ("Tile Scale (X=U, Y=V, Z=SwapFloorUV, W=SpecBoost)", Vector) = (0.50, 0.50, 0.0, 1.15)

        [Header(Exact Horizon Fog)]
        _ZenithColor ("Sky Zenith", Color) = (0.10, 0.13, 0.23, 1)
        _MidSkyColor ("Sky Mid", Color) = (0.19, 0.23, 0.36, 1)
        _HorizonColor ("Sky Horizon", Color) = (0.79, 0.59, 0.43, 1)
        _GroundFogColor ("Ground Fog", Color) = (0.32, 0.29, 0.35, 1)
        _SunColor ("Sun / Moon Color", Color) = (0.95, 0.79, 0.54, 1)
        _SunDir ("Sun / Moon Direction", Vector) = (0.45, 0.34, 0.82, 0)
        _SunSize ("Sun / Moon Size", Range(0.001, 0.08)) = 0.008
        _HorizonGlow ("Horizon Glow", Range(0, 1.5)) = 0.84
        _FogStart ("Fog Start", Float) = 26.0
        _FogDensity ("Fog Density", Float) = 0.0044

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
            Name "LimenDoor4ArchForward"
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
                half4 _SocketUnlitColor;
                half4 _SocketLitColor;
                half _AwakenGlow;

                half _UsePbrTex;
                half _BumpScale;
                half _Smoothness;
                float4 _AlbedoGain;
                float4 _TexTileScale;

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
                float3 normalWS   : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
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
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.positionOS = v.positionOS.xyz;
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

                // color.r = AO (0..1), color.g = socket-gem mask (0=arch wood, 1=socket core),
                // color.b = subtle brass trim mask, color.a = per-socket ignition level (0..1)
                float3 n = normalize(i.normalWS);
                float3 l = normalize(_LightDir.xyz + float3(1e-5, 1e-5, 0.0));

                half upMask = smoothstep(0.32h, 0.78h, saturate((half)n.y));
                float2 nXZ = n.xz;
                float nXZLen = length(nXZ);
                float2 lXZ = normalize(l.xz + float2(1e-5, 0.0));
                half sideDot = (nXZLen > 0.001) ? (half)(dot(nXZ / nXZLen, lXZ) * 0.5 + 0.5) : 0.5h;
                half sideLit = smoothstep(0.24h, 0.76h, sideDot);

                float span = max(0.001, _HeightMax - _HeightMin);
                half hT = saturate((half)((i.positionWS.y - _HeightMin) / span));
                half ao = lerp(1.0h, saturate(i.color.r), _AOStrength);

                half3 archCol;
                if (_UsePbrTex > 0.5h)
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

                    half3 albX = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvX).rgb;
                    half3 albY = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvY).rgb;
                    half3 albZ = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvZ).rgb;
                    half3 albedo = (albX * (half)w.x + albY * (half)w.y + albZ * (half)w.z) * (half3)_AlbedoGain.rgb;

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

                    archCol = LimenEvalPbrTwilightLighting(
                        albedo, nWS, -viewDir, _LightDir.xyz,
                        _Smoothness, (half)_AlbedoGain.w, (half)_TexTileScale.w,
                        ao, hT, _HeightGradientStrength);
                }
                else
                {
                    half3 sideCol = lerp(_DarkSideColor.rgb, _LitSideColor.rgb, sideLit);
                    archCol = lerp(sideCol, _TopColor.rgb, upMask);
                    archCol = lerp(lerp(archCol, _BottomTint.rgb, _HeightGradientStrength), archCol, hT);
                    archCol *= ao;
                }

                // Subtle brass inlay shimmer along inner arch moldings
                half trimMask = saturate(i.color.b);
                half3 brassTint = half3(0.76h, 0.62h, 0.36h) * (0.45h + 0.55h * sideLit);
                archCol = lerp(archCol, brassTint, trimMask * 0.78h);
                archCol += _SocketLitColor.rgb * (trimMask * _AwakenGlow * 0.16h);

                // Socket gem cores: unlit deep indigo-bronze -> ignited warm golden-ivory beacon
                half socketMask = saturate(i.color.g);
                half ignite = saturate(i.color.a);
                half pulse = 1.0h + (half)sin(_Time.y * 3.2 + i.positionWS.y * 4.0) * 0.08h * ignite;
                half3 socketCol = lerp(_SocketUnlitColor.rgb * (0.75h + 0.25h * _AwakenGlow), _SocketLitColor.rgb * pulse, ignite);
                socketCol += _SocketLitColor.rgb * (ignite * 0.38h);

                half3 baseCol = lerp(archCol, socketCol, socketMask);

                half fogFactor = LimenComputeFogFactor(dist, _FogStart, _FogDensity);
                half3 fogCol = LimenEvalSky(
                    viewDir, _ZenithColor.rgb, _MidSkyColor.rgb, _HorizonColor.rgb, _GroundFogColor.rgb,
                    _SunColor.rgb, _SunDir.xyz, _SunSize, _HorizonGlow);

                half3 finalCol = lerp(baseCol, fogCol, fogFactor);
                finalCol = min(saturate(finalCol + LimenIGN(i.positionCS.xy)), half3(0.95h, 0.92h, 0.84h));
                return half4(finalCol, 1.0h);
            }
            ENDHLSL
        }
    }
}

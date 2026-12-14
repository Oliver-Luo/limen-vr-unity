Shader "Limen/WaterMirror"
{
    Properties
    {
        _DeepColor ("Choppy Deep Water", Color) = (0.15, 0.20, 0.29, 1)
        _CrestColor ("Wave Crest Highlight", Color) = (0.38, 0.47, 0.60, 1)
        _MirrorTint ("Obsidian Mirror Tint", Color) = (0.12, 0.16, 0.25, 1)
        _CalmFactor ("Calm Factor (0=Choppy, 1=Mirror)", Range(0, 1)) = 0.0
        _WaveAmplitude ("Wave Amplitude", Range(0, 0.5)) = 0.17
        _WaveFrequency ("Wave Frequency", Range(0.1, 2.0)) = 0.55
        _WaveSpeed ("Wave Speed", Range(0, 4.0)) = 1.35
        _PrismQuantize ("Twilight Prism Quantization", Range(0, 1)) = 0.0
        _PrismTint ("Twilight Prism Tint", Color) = (0.64, 0.40, 0.88, 1)
        _LighthouseOriginWS ("Lighthouse Origin WS (W=Active)", Vector) = (0, 21.8, 48, 0)
        _LighthouseBeamDirWS ("Lighthouse Sweep Dir WS (W=Intensity)", Vector) = (0, -0.35, -0.93, 0.085)

        [Header(Exact Horizon Fog)]
        _ZenithColor ("Sky Zenith", Color) = (0.14, 0.18, 0.27, 1)
        _MidSkyColor ("Sky Mid", Color) = (0.18, 0.25, 0.36, 1)
        _HorizonColor ("Sky Horizon", Color) = (0.31, 0.38, 0.48, 1)
        _GroundFogColor ("Ground Fog", Color) = (0.15, 0.19, 0.28, 1)
        _SunColor ("Moon Color", Color) = (0.91, 0.87, 0.76, 1)
        _SunDir ("Moon Direction", Vector) = (-0.16, 0.30, 0.94, 0)
        _SunSize ("Moon Size", Range(0.001, 0.08)) = 0.0028
        _HorizonGlow ("Horizon Glow", Range(0, 1.5)) = 0.44
        _FogStart ("Fog Start", Float) = 18.0
        _FogDensity ("Fog Density", Float) = 0.0095

        [Header(Portal Stencil)]
        _StencilRef ("Stencil Ref", Float) = 2
        [Enum(UnityEngine.Rendering.CompareFunction)] _StencilComp ("Stencil Comp", Float) = 3
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
        }

        Pass
        {
            Name "LimenWaterMirrorForward"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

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

            CBUFFER_START(UnityPerMaterial)
                half4 _DeepColor;
                half4 _CrestColor;
                half4 _MirrorTint;
                half _CalmFactor;
                float _WaveAmplitude;
                float _WaveFrequency;
                float _WaveSpeed;
                half _PrismQuantize;
                half4 _PrismTint;
                float4 _LighthouseOriginWS;
                float4 _LighthouseBeamDirWS;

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
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                half   crest      : TEXCOORD2;
                float3 positionOS : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
                float distToCam = length(posWS - GetCameraPositionWS());

                // Attenuate wave amplitude smoothly to 0.0 BOTH with distance (zero horizon Moire!) AND with CalmFactor!
                float distFade = smoothstep(30.0, 5.0, distToCam);
                float chop = saturate(1.0 - smoothstep(0.0, 0.96, (float)_CalmFactor));
                float amp = _WaveAmplitude * chop * chop * distFade;
                float t = _Time.y * _WaveSpeed;

                float p1 = dot(posWS.xz, float2(0.86, 0.51)) * _WaveFrequency + t;
                float p2 = dot(posWS.xz, float2(-0.62, 0.78)) * (_WaveFrequency * 1.43) - t * 1.17;
                float p3 = dot(posWS.xz, float2(0.24, -0.97)) * (_WaveFrequency * 2.15) + t * 0.85;

                float h1 = sin(p1) * amp;
                float h2 = sin(p2) * (amp * 0.55);
                float h3 = sin(p3) * (amp * 0.25);

                float rawH = h1 + h2 + h3;
                if (_PrismQuantize > 0.005h)
                {
                    float prismAmp = max(amp, 0.18 * distFade * (float)_PrismQuantize);
                    float prismWave = sin(dot(posWS.xz, float2(0.55, 0.83)) * 0.62 + _Time.y * 0.35) * prismAmp;
                    float stepped = floor(prismWave * 14.0) / 14.0;
                    rawH = lerp(rawH, stepped, (float)_PrismQuantize);
                }

                posWS.y += rawH;

                float dHx = cos(p1) * 0.86 * _WaveFrequency * amp
                          + cos(p2) * (-0.62) * (_WaveFrequency * 1.43) * (amp * 0.55)
                          + cos(p3) * 0.24 * (_WaveFrequency * 2.15) * (amp * 0.25);
                float dHz = cos(p1) * 0.51 * _WaveFrequency * amp
                          + cos(p2) * 0.78 * (_WaveFrequency * 1.43) * (amp * 0.55)
                          + cos(p3) * (-0.97) * (_WaveFrequency * 2.15) * (amp * 0.25);

                float3 nWS = (amp < 1e-5) ? float3(0.0, 1.0, 0.0) : normalize(float3(-dHx, 1.0, -dHz));

                o.positionWS = posWS;
                o.positionCS = TransformWorldToHClip(posWS);
                o.normalWS = nWS;
                o.crest = (amp < 1e-5) ? 0.0h : saturate((half)((h1 + h2 + h3) / max(_WaveAmplitude, 0.001) * 0.5 + 0.5));
                o.positionOS = v.positionOS.xyz;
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
                float3 V = -viewDir;

                // Strictly flatten normal to pure +Y with distance & calm factor (eliminates all horizon Moire!)
                half normalDistFade = (half)smoothstep(24.0, 6.0, dist);
                half calm = saturate(_CalmFactor);
                half mirrorBlend = smoothstep(0.08h, 0.96h, calm);
                float3 N = normalize(lerp(float3(0.0, 1.0, 0.0), normalize(i.normalWS), normalDistFade * (1.0h - mirrorBlend)));

                half fresnel = pow(saturate(1.0h - (half)dot(N, V)), 3.6h);

                // Reflected sky hue for glass-mirror sheen
                float3 R = reflect(viewDir, N);
                R.y = abs(R.y);
                half3 reflSky = LimenEvalSky(
                    R,
                    _ZenithColor.rgb,
                    _MidSkyColor.rgb,
                    _HorizonColor.rgb,
                    _GroundFogColor.rgb,
                    _SunColor.rgb,
                    _SunDir.xyz,
                    _SunSize,
                    _HorizonGlow);

                half3 choppyCol = lerp(_DeepColor.rgb, _CrestColor.rgb, smoothstep(0.42h, 0.92h, i.crest));
                choppyCol = lerp(choppyCol, reflSky, fresnel * 0.42h);

                // Band-limited, soft-clamped moon reflection (ZERO clipped-white hotspot in lower-right water!)
                float3 L = normalize(_SunDir.xyz);
                float3 H = normalize(L + V);
                half specPower = lerp(28.0h, 240.0h, mirrorBlend);
                half spec = pow(saturate((half)dot(N, H)), specPower) * lerp(0.18h, 0.26h, mirrorBlend);

                float2 vXZ = normalize(viewDir.xz + float2(1e-5, 0.0));
                float2 lXZ = normalize(L.xz + float2(1e-5, 0.0));
                half azAlign = pow(saturate((half)dot(vXZ, lXZ)), 64.0h);
                // Smooth spatial envelope (ZERO high-frequency striping, soft pearl shimmer without clipping)
                half columnEnv = (half)(smoothstep(3.0, 12.0, dist) * smoothstep(90.0, 20.0, dist));
                half moonColumn = azAlign * columnEnv * mirrorBlend * 0.18h;

                half3 mirrorCol = lerp(_MirrorTint.rgb, reflSky, 0.20h + fresnel * 0.38h);
                half3 waterCol = lerp(choppyCol, mirrorCol, mirrorBlend);
                half3 safeMoonTint = min(_SunColor.rgb, half3(0.84h, 0.79h, 0.68h));
                waterCol += safeMoonTint * min(spec + moonColumn, 0.30h);

                // Final-second "Star Mirror Seal" (smoothstep 0.82 -> 1.0): fleeting golden ring vanishes cleanly at 1.0
                half seal = smoothstep(0.82h, 1.0h, calm);
                half ringEnv = sin(seal * 3.14159h);
                half sealRing = 0.0h;
                if (ringEnv > 0.004h)
                {
                    float rLocal = length(i.positionOS.xz - float2(0.0, 10.65));
                    float rTarget = lerp(1.5, 22.0, (float)seal);
                    float dr = (rLocal - rTarget) * 0.82;
                    sealRing = (half)exp(-(dr * dr)) * ringEnv;
                    waterCol += half3(0.92h, 0.74h, 0.40h) * (sealRing * 0.14h);
                }

                // Vig3 analytical warm lighthouse sweep band synchronized to aerial volumetric cone
                if (_LighthouseOriginWS.w > 0.01)
                {
                    float2 toFragXZ = i.positionWS.xz - _LighthouseOriginWS.xz;
                    float radialDist = length(toFragXZ);
                    float2 beamXZ = _LighthouseBeamDirWS.xz;
                    float beamXZLen = length(beamXZ);
                    if (radialDist > 2.0 && beamXZLen > 0.05)
                    {
                        float2 bDirXZ = beamXZ / beamXZLen;
                        float along = dot(toFragXZ, bDirXZ);
                        if (along > 0.0 && along < 68.0)
                        {
                            float perp = abs(toFragXZ.x * (-bDirXZ.y) + toFragXZ.y * bDirXZ.x);
                            float halfWidth = lerp(0.85, 2.25, saturate(along / 52.0));
                            float pw = perp / max(halfWidth, 0.2);
                            float lateralMask = exp(-(pw * pw));
                            float axialFade = smoothstep(2.5, 10.0, along) * smoothstep(66.0, 18.0, along);
                            half sweepMask = (half)(lateralMask * axialFade * _LighthouseOriginWS.w);
                            half sweepGain = min(sweepMask * (half)_LighthouseBeamDirWS.w, 0.095h);
                            waterCol += half3(0.94h, 0.74h, 0.40h) * sweepGain;
                        }
                    }
                }

                // Soft highlight shoulder guarantees zero clipped-white pixels on water reflection
                half peakC = max(waterCol.r, max(waterCol.g, waterCol.b));
                if (peakC > 0.76h)
                {
                    half compressed = 0.76h + (peakC - 0.76h) / (1.0h + (peakC - 0.76h) * 4.5h);
                    waterCol *= (compressed / max(peakC, 0.001h));
                }

                // Vignette 4: Quantized stepped geometric twilight prism facets across water
                if (_PrismQuantize > 0.005h)
                {
                    float cellX = abs(frac(i.positionWS.x * 0.35) - 0.5);
                    float cellZ = abs(frac(i.positionWS.z * 0.35) - 0.5);
                    half facetEdge = (half)(1.0 - smoothstep(0.02, 0.075, min(cellX, cellZ))) * normalDistFade;
                    waterCol = lerp(waterCol, _PrismTint.rgb * 0.62h + reflSky * 0.45h, _PrismQuantize * 0.45h);
                    waterCol += _PrismTint.rgb * facetEdge * _PrismQuantize * 0.55h;
                }

                // Soft atmospheric horizon mist band melting the sea invisibly into nocturnal sky
                half horizonMist = exp(-abs((half)viewDir.y) * 26.0h) * 0.72h;
                half fogFactor = saturate(max(LimenComputeFogFactor(dist, _FogStart, _FogDensity), horizonMist));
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

                waterCol = lerp(waterCol, fogCol, fogFactor);
                waterCol = saturate(waterCol + LimenIGN(i.positionCS.xy));

                // Choppy = dark ocean (0.91); Calm Mirror = crystal obsidian glass (0.14 -> 0.10 on Star Mirror seal) revealing crisp reflection below!
                half midClear = (half)(smoothstep(2.0, 9.0, dist) * smoothstep(55.0, 18.0, dist));
                half mirrorBaseAlpha = lerp(0.14h, 0.10h, seal) * lerp(1.0h, 0.88h, seal * midClear);
                half calmAlpha = saturate(mirrorBaseAlpha + fresnel * 0.25h + (spec + moonColumn) * 0.55h + sealRing * 0.12h);
                half baseAlpha = lerp(0.91h, calmAlpha, mirrorBlend);
                half finalAlpha = lerp(baseAlpha, 0.96h, fogFactor);

                return half4(waterCol, saturate(finalAlpha));
            }
            ENDHLSL
        }
    }
}

Shader "Limen/GridBackside"
{
    Properties
    {
        _CheckerLight ("Checker Light", Color) = (0.58, 0.58, 0.57, 1)
        _CheckerDark ("Checker Dark", Color) = (0.46, 0.47, 0.49, 1)
        _MajorLineColor ("Major Grid Line", Color) = (0.24, 0.27, 0.32, 1)
        _MinorLineColor ("Minor Grid Line", Color) = (0.35, 0.38, 0.42, 1)
        _GridScale ("Major Grid Size (m)", Float) = 1.0
        _Subdivisions ("Minor Subdivisions", Float) = 4.0
        _LineWidth ("Line Width", Range(0.01, 0.12)) = 0.032
        _AOStrength ("Vertex AO Strength", Range(0, 1)) = 0.85

        [Header(Exact Horizon Fog)]
        _ZenithColor ("Sky Zenith", Color) = (0.31, 0.34, 0.39, 1)
        _MidSkyColor ("Sky Mid", Color) = (0.44, 0.47, 0.51, 1)
        _HorizonColor ("Sky Horizon", Color) = (0.61, 0.62, 0.63, 1)
        _GroundFogColor ("Ground Fog", Color) = (0.42, 0.44, 0.47, 1)
        _SunColor ("Sun Color", Color) = (0.76, 0.75, 0.73, 1)
        _SunDir ("Sun Direction", Vector) = (-0.4, 0.65, -0.64, 0)
        _SunSize ("Sun Size", Range(0.001, 0.08)) = 0.008
        _HorizonGlow ("Horizon Glow", Range(0, 1.5)) = 0.25
        _FogStart ("Fog Start", Float) = 8.0
        _FogDensity ("Fog Density", Float) = 0.025

        [Header(Portal Stencil)]
        _StencilRef ("Stencil Ref", Float) = 3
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
            Name "LimenGridBacksideForward"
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

            CBUFFER_START(UnityPerMaterial)
                half4 _CheckerLight;
                half4 _CheckerDark;
                half4 _MajorLineColor;
                half4 _MinorLineColor;
                float _GridScale;
                float _Subdivisions;
                float _LineWidth;
                half _AOStrength;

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
                o.color = v.color;
                return o;
            }

            half ComputeGridLine(float2 coord, float width)
            {
                float2 deriv = max(fwidth(coord), float2(0.0005, 0.0005));
                float2 grid = abs(frac(coord - 0.5) - 0.5) / deriv;
                float lineDist = min(grid.x, grid.y);
                float halfPx = max(width / max(min(deriv.x, deriv.y), 0.0005), 0.75);
                return (half)(1.0 - smoothstep(halfPx * 0.5, halfPx * 0.5 + 1.0, lineDist));
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float3 n = normalize(i.normalWS);
                float3 absN = abs(n);

                // World-space box projection for crisp undistorted developer grid
                float2 uv;
                if (absN.y >= absN.x && absN.y >= absN.z)
                    uv = i.positionWS.xz;
                else if (absN.x >= absN.z)
                    uv = i.positionWS.zy;
                else
                    uv = i.positionWS.xy;

                float scale = max(_GridScale, 0.05);
                float2 majorCoord = uv / scale;
                float2 minorCoord = majorCoord * max(_Subdivisions, 1.0);

                // Subtle alternating checker squares
                float2 cell = floor(majorCoord);
                half checker = (half)fmod(abs(cell.x + cell.y), 2.0);
                half3 baseCol = lerp(_CheckerDark.rgb, _CheckerLight.rgb, checker);

                // Subtle tri-face directional differentiation so greybox shapes read crisply
                half faceShade = lerp(0.86h, 1.06h, smoothstep(0.2h, 0.8h, (half)(n.y * 0.5 + 0.5)));
                baseCol *= faceShade;

                half minorLine = ComputeGridLine(minorCoord, _LineWidth * 0.45);
                half majorLine = ComputeGridLine(majorCoord, _LineWidth);

                baseCol = lerp(baseCol, _MinorLineColor.rgb, minorLine * 0.55h);
                baseCol = lerp(baseCol, _MajorLineColor.rgb, majorLine * 0.88h);

                half ao = lerp(1.0h, saturate(i.color.r), _AOStrength);
                baseCol *= ao;

                float3 camPos = GetCameraPositionWS();
                float3 toFrag = i.positionWS - camPos;
                float dist = length(toFrag);
                float3 viewDir = toFrag / max(dist, 0.0001);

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

Shader "Limen/MissingShader"
{
    Properties
    {
        _MagentaColor ("Missing Magenta", Color) = (0.85, 0.275, 0.937, 1)
        _DarkChecker ("Dark Checker", Color) = (0.17, 0.11, 0.22, 1)
        _CheckerCells ("Checker Density", Float) = 6.0
        _EmissionStrength ("Pulse Glow", Range(0, 1.5)) = 0.35

        [Header(Exact Horizon Fog)]
        _ZenithColor ("Sky Zenith", Color) = (0.31, 0.34, 0.39, 1)
        _MidSkyColor ("Sky Mid", Color) = (0.44, 0.47, 0.51, 1)
        _HorizonColor ("Sky Horizon", Color) = (0.61, 0.62, 0.63, 1)
        _GroundFogColor ("Ground Fog", Color) = (0.42, 0.44, 0.47, 1)
        _SunColor ("Sun Color", Color) = (0.76, 0.75, 0.73, 1)
        _SunDir ("Sun Direction", Vector) = (-0.45, 0.65, -0.61, 0)
        _SunSize ("Sun Size", Range(0.001, 0.08)) = 0.009
        _HorizonGlow ("Horizon Glow", Range(0, 1.5)) = 0.28
        _FogStart ("Fog Start", Float) = 7.0
        _FogDensity ("Fog Density", Float) = 0.022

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
            Name "LimenMissingShaderForward"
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
                half4 _MagentaColor;
                half4 _DarkChecker;
                float _CheckerCells;
                half _EmissionStrength;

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
                o.color = v.color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                // Crisp iconic 3D "missing shader" magenta/obsidian checker
                float3 p = floor((i.positionOS + 0.5) * _CheckerCells);
                half chk = (half)fmod(abs(p.x + p.y + p.z), 2.0);
                half3 col = lerp(_DarkChecker.rgb, _MagentaColor.rgb, chk);

                // Subtle rim highlight & breathing pulse so it pops cleanly as the focal interactable
                float3 camPos = GetCameraPositionWS();
                float3 toFrag = i.positionWS - camPos;
                float dist = length(toFrag);
                float3 viewDir = toFrag / max(dist, 0.0001);
                half ndv = saturate((half)dot(normalize(i.normalWS), -viewDir));
                half rim = pow(1.0h - ndv, 2.5h);
                half pulse = 0.85h + 0.15h * (half)sin(_Time.y * 3.1);

                col = col * lerp(0.86h, 1.05h, i.color.r) + _MagentaColor.rgb * (rim * 0.35h + _EmissionStrength * 0.28h * pulse);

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

                half3 finalCol = lerp(col, fogCol, fogFactor);
                finalCol = saturate(finalCol + LimenIGN(i.positionCS.xy));
                return half4(finalCol, 1.0h);
            }
            ENDHLSL
        }
    }
}

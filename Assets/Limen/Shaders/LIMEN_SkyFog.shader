Shader "Limen/SkyFog"
{
    Properties
    {
        _ZenithColor ("Sky Zenith", Color) = (0.25, 0.34, 0.45, 1)
        _MidSkyColor ("Sky Mid", Color) = (0.45, 0.54, 0.64, 1)
        _HorizonColor ("Sky Horizon", Color) = (0.76, 0.72, 0.66, 1)
        _GroundFogColor ("Ground Fog", Color) = (0.42, 0.46, 0.52, 1)
        _SunColor ("Sun / Moon Color", Color) = (0.91, 0.83, 0.68, 1)
        _SunDir ("Sun / Moon Direction", Vector) = (0.35, 0.42, 0.84, 0)
        _SunSize ("Sun / Moon Size", Range(0.001, 0.08)) = 0.012
        _HorizonGlow ("Horizon Glow", Range(0, 1.5)) = 0.55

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
            "Queue" = "Geometry+30"
        }

        Pass
        {
            Name "LimenSkyFogForward"
            Tags { "LightMode" = "UniversalForward" }

            Cull Front
            ZWrite Off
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
                half4 _ZenithColor;
                half4 _MidSkyColor;
                half4 _HorizonColor;
                half4 _GroundFogColor;
                half4 _SunColor;
                float4 _SunDir;
                half _SunSize;
                half _HorizonGlow;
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
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float3 viewDir = normalize(i.positionWS - GetCameraPositionWS());
                half3 sky = LimenEvalSky(
                    viewDir,
                    _ZenithColor.rgb,
                    _MidSkyColor.rgb,
                    _HorizonColor.rgb,
                    _GroundFogColor.rgb,
                    _SunColor.rgb,
                    _SunDir.xyz,
                    _SunSize,
                    _HorizonGlow);

                sky = saturate(sky + LimenIGN(i.positionCS.xy));
                return half4(sky, 1.0h);
            }
            ENDHLSL
        }
    }
}

Shader "Limen/StickyNote"
{
    Properties
    {
        _MainTex ("Sticky Note Texture", 2D) = "white" {}
        _Tint ("Paper Tint", Color) = (0.94, 0.91, 0.78, 1)
        _EdgeColor ("Bevel Edge Color", Color) = (0.68, 0.64, 0.52, 1)
        _LightDir ("Key Direction", Vector) = (-0.4, 0.7, -0.58, 0)
        _UseTopFaceUV ("Use +Y Top Face (1=Ruler, 0=Note)", Float) = 0.0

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
            Name "LimenStickyNoteForward"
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

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Tint;
                half4 _EdgeColor;
                float4 _LightDir;
                half _UseTopFaceUV;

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
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float3 normalOS   : TEXCOORD2;
                float2 uv         : TEXCOORD3;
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
                o.normalOS = v.normalOS;
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.color = v.color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                // Show crisp printed graphic on +/-Z faces (sticky notes) or +Y face (wooden ruler)
                half axisMask = (_UseTopFaceUV > 0.5h) ? saturate((half)i.normalOS.y) : (half)abs(i.normalOS.z);
                half faceMask = smoothstep(0.55h, 0.85h, axisMask);
                half3 texCol = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).rgb * _Tint.rgb;

                float3 n = normalize(i.normalWS);
                float3 l = normalize(_LightDir.xyz);
                half shade = lerp(0.84h, 1.04h, saturate((half)(dot(n, l) * 0.5 + 0.5)));

                half3 baseCol = lerp(_EdgeColor.rgb * shade, texCol * shade, faceMask);
                baseCol *= lerp(0.88h, 1.0h, saturate(i.color.r));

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

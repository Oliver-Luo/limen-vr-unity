Shader "Limen/Door4AlcovePortal"
{
    Properties
    {
        _ZenithColor ("Alcove Deep Zenith", Color) = (0.025, 0.042, 0.105, 1)
        _MidColor ("Alcove Mid Indigo", Color) = (0.055, 0.095, 0.215, 1)
        _HorizonColor ("Alcove Warm Starlight Horizon", Color) = (0.115, 0.165, 0.305, 1)
        _NebulaTint ("Alcove Nebula Hint", Color) = (0.28, 0.24, 0.44, 1)
        _StencilRef ("Stencil Ref", Float) = 5
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry+6"
        }

        // Pass 0: Write Stencil Ref 5 strictly inside the unoccluded Door 4 opening
        Pass
        {
            Name "LimenDoor4PortalMask"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            ColorMask 0
            ZWrite Off
            ZTest LEqual
            Cull Back

            Stencil
            {
                Ref [_StencilRef]
                Comp Always
                Pass Replace
            }

            HLSLPROGRAM
            #pragma vertex vertMask
            #pragma fragment fragMask
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct AttributesMask
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct VaryingsMask
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            VaryingsMask vertMask(AttributesMask v)
            {
                VaryingsMask o = (VaryingsMask)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                return o;
            }

            half4 fragMask(VaryingsMask i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                return half4(0.0h, 0.0h, 0.0h, 0.0h);
            }
            ENDHLSL
        }

        // Pass 1: Clear depth to far plane & paint deep-indigo celestial sanctuary backdrop inside Stencil Ref 5
        Pass
        {
            Name "LimenDoor4PortalBackdrop"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest Always

            Stencil
            {
                Ref [_StencilRef]
                Comp Equal
                Pass Keep
            }

            HLSLPROGRAM
            #pragma vertex vertBg
            #pragma fragment fragBg
            #pragma multi_compile_instancing
            #include "LimenCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor;
                half4 _MidColor;
                half4 _HorizonColor;
                half4 _NebulaTint;
            CBUFFER_END

            struct AttributesBg
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct VaryingsBg
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv         : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            VaryingsBg vertBg(AttributesBg v)
            {
                VaryingsBg o = (VaryingsBg)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs posInputs = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = posInputs.positionCS;
                o.positionWS = posInputs.positionWS;
                o.uv = v.uv;
                return o;
            }

            half4 fragBg(VaryingsBg i, out float outDepth : SV_Depth) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float3 viewDir = normalize(i.positionWS - GetCameraPositionWS());
                half yT = saturate((half)(viewDir.y * 1.4 + 0.35));
                half3 col = lerp(_HorizonColor.rgb, _MidColor.rgb, smoothstep(0.0h, 0.45h, yT));
                col = lerp(col, _ZenithColor.rgb, smoothstep(0.35h, 0.95h, yT));

                // Soft celestial depth vignette & subtle swirling starlight nebula
                float2 centered = (i.uv - float2(0.5, 0.52)) * float2(1.4, 1.1);
                half radial = saturate(1.0h - (half)dot(centered, centered) * 1.25h);
                half band = (half)(0.5 + 0.5 * sin(viewDir.x * 7.0 + viewDir.y * 5.0 + _Time.y * 0.25));
                col += _NebulaTint.rgb * (radial * band * 0.24h);
                col = saturate(col + LimenIGN(i.positionCS.xy));

                #if defined(UNITY_REVERSED_Z)
                    outDepth = 0.00001;
                #else
                    outDepth = 0.99999;
                #endif

                return half4(col, 1.0h);
            }
            ENDHLSL
        }
    }
}

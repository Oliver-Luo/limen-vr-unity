Shader "Limen/SkyHand"
{
    Properties
    {
        _BaseColor ("Alabaster Lit Color", Color) = (0.957, 0.925, 0.886, 0.92)
        _RimColor ("Warm Ivory Rim Color", Color) = (1.0, 0.973, 0.933, 1.0)
        _ShadowTint ("Alabaster Shadow Color", Color) = (0.671, 0.620, 0.580, 1.0)
        _LightDir ("Key Light Direction", Vector) = (0.42, 0.74, 0.52, 0)
        _RimPower ("Rim Power", Range(0.5, 6.0)) = 3.4
        _RimStrength ("Rim Strength", Range(0, 1.6)) = 0.55
        _AlphaScale ("Master Opacity", Range(0, 1)) = 1.0

        [Header(Portal Stencil)]
        _StencilRef ("Stencil Ref", Float) = 1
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

        // Pass 0: Depth-only prepass (eliminates internal overlapping digit seams in ONE renderer)
        Pass
        {
            Name "LimenSkyHandDepthPrepass"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            ColorMask 0
            ZWrite On
            ZTest LEqual
            Cull Back
            Offset 2, 2

            Stencil
            {
                Ref [_StencilRef]
                Comp [_StencilComp]
                Pass Keep
            }

            HLSLPROGRAM
            #pragma vertex vertDepth
            #pragma fragment fragDepth
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _RimColor;
                half4 _ShadowTint;
                float4 _LightDir;
                half _RimPower;
                half _RimStrength;
                half _AlphaScale;
            CBUFFER_END

            struct AttributesDepth
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct VaryingsDepth
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            VaryingsDepth vertDepth(AttributesDepth v)
            {
                VaryingsDepth o = (VaryingsDepth)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs posInputs = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = posInputs.positionCS;
                return o;
            }

            half4 fragDepth(VaryingsDepth i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                return half4(0.0h, 0.0h, 0.0h, 0.0h);
            }
            ENDHLSL
        }

        // Pass 1: Porcelain-smooth translucent alabaster outer shell with golden rim
        Pass
        {
            Name "LimenSkyHandForward"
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
                half4 _BaseColor;
                half4 _RimColor;
                half4 _ShadowTint;
                float4 _LightDir;
                half _RimPower;
                half _RimStrength;
                half _AlphaScale;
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

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float3 viewDir = normalize(GetCameraPositionWS() - i.positionWS);
                float3 n = normalize(i.normalWS);
                float3 l = normalize(_LightDir.xyz + float3(1e-5, 1e-5, 0.0));

                half ndv = saturate((half)abs(dot(n, viewDir)));
                half ndl = saturate((half)(dot(n, l) * 0.5 + 0.5));
                half rim = pow(saturate(1.0h - ndv), _RimPower) * _RimStrength;

                // Museum-grade carved warm alabaster (#F4ECE2 lit / #AB9E94 shadow) with vertex crease AO + honey-warm backlight SSS
                half wrapLit = smoothstep(0.10h, 0.88h, ndl);
                half3 sculpted = lerp(_ShadowTint.rgb, _BaseColor.rgb, wrapLit);
                half aoSoft = lerp(0.70h, 1.0h, saturate(i.color.r));
                half thinMask = saturate(i.color.g);

                // Subtle polished alabaster key sheen
                float3 hVec = normalize(l + viewDir);
                half sheen = pow(saturate((half)dot(n, hVec)), 24.0h) * 0.08h * aoSoft;

                // Honey-warm subsurface backlight transmission through thin fingertips & finger edges
                half back = saturate((half)dot(-n, l));
                half transmission = back * back * thinMask;
                half3 sssCol = half3(1.0h, 0.72h, 0.46h) * (transmission * 0.10h);

                half3 col = sculpted * aoSoft + _RimColor.rgb * (saturate(rim) * 0.34h + sheen) + sssCol;
                col = lerp(col, _RimColor.rgb, saturate(rim * 0.36h));
                half alpha = saturate(_BaseColor.a * _AlphaScale + saturate(rim) * 0.08h);

                col = saturate(col + LimenIGN(i.positionCS.xy));
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}

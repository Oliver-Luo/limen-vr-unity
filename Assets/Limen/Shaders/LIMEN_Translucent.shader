Shader "Limen/Translucent"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.85, 0.76, 0.62, 0.45)
        _RimColor ("Rim / Glow Color", Color) = (0.91, 0.80, 0.60, 1.0)
        _RimPower ("Rim Power", Range(0.5, 6.0)) = 2.4
        _RimStrength ("Rim Strength", Range(0, 1.5)) = 0.65
        _SoftEdgePower ("Grazing Edge Softness (0=Off, >0=Soft Cone)", Range(0, 4.0)) = 0.0
        _PulseSpeed ("Pulse Speed", Float) = 0.0
        _PulseAmount ("Pulse Amount", Range(0, 0.5)) = 0.0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull Mode", Float) = 2
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 10

        [Header(Portal Stencil)]
        _StencilRef ("Stencil Ref", Float) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _StencilComp ("Stencil Comp", Float) = 8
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
            Name "LimenTranslucentForward"
            Tags { "LightMode" = "UniversalForward" }

            Cull [_Cull]
            ZWrite Off
            ZTest LEqual
            Blend [_SrcBlend] [_DstBlend]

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
                half _RimPower;
                half _RimStrength;
                half _SoftEdgePower;
                float _PulseSpeed;
                half _PulseAmount;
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
                half ndv = abs((half)dot(n, viewDir));
                half rim = pow(saturate(1.0h - ndv), _RimPower) * _RimStrength;

                half edgeFade = (_SoftEdgePower > 0.01h) ? pow(saturate(ndv), _SoftEdgePower) : 1.0h;

                half pulse = 1.0h;
                if (_PulseSpeed > 0.001)
                {
                    pulse = 1.0h + (half)sin(_Time.y * _PulseSpeed + i.positionWS.x * 2.3 + i.positionWS.z * 1.9) * _PulseAmount;
                }

                half3 col = lerp(_BaseColor.rgb, _RimColor.rgb, saturate(rim)) * i.color.rgb * pulse;
                half alpha = saturate(_BaseColor.a * i.color.a * (1.0h + rim * 0.45h) * edgeFade * pulse);
                col = saturate(col + LimenIGN(i.positionCS.xy));
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}

Shader "Limen/EchoGlow"
{
    Properties
    {
        _Intensity ("Glow Intensity", Range(0, 2.0)) = 1.0
        _PulseSpeed ("Twinkle Speed", Float) = 2.4
        _PulseAmount ("Twinkle Amount", Range(0, 0.5)) = 0.16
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
            "Queue" = "Transparent+10"
        }

        Pass
        {
            Name "LimenEchoGlowAdditive"
            Tags { "LightMode" = "UniversalForward" }

            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha One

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
                half _Intensity;
                float _PulseSpeed;
                half _PulseAmount;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                half4  color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv         : TEXCOORD1;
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
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                // uv in [-1..+1]: soft radial starlight orb (for fireflies & starlight map)
                // or uv.x in [2..3]: ribbon silk-trail mode (uv.y = cross-section [-1..+1])
                half mask;
                if (i.uv.x > 1.5)
                {
                    half across = abs((half)i.uv.y);
                    mask = pow(saturate(1.0h - across), 1.8h);
                }
                else
                {
                    half r2 = (half)dot(i.uv, i.uv);
                    half softHalo = exp(-r2 * 3.8h);
                    half core = smoothstep(0.32h, 0.0h, r2);
                    mask = saturate(softHalo * 0.72h + core * 0.55h);
                }

                half twinkle = 1.0h;
                if (_PulseSpeed > 0.001)
                {
                    float phase = i.positionWS.x * 3.7 + i.positionWS.y * 2.9 + i.positionWS.z * 4.1;
                    twinkle = 1.0h + (half)sin(_Time.y * _PulseSpeed + phase) * _PulseAmount;
                }

                // Smooth stereo-safe near-camera proximity fade (0..1 over 0.25m..0.65m) prevents lens-blinding bloom
                float camDist = length(i.positionWS - GetCameraPositionWS());
                half nearFade = saturate((half)((camDist - 0.25) / 0.40));
                nearFade *= nearFade;

                half3 col = min(i.color.rgb * (_Intensity * twinkle), half3(0.95h, 0.92h, 0.85h));
                half alpha = saturate(i.color.a * mask * twinkle * nearFade);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}

Shader "Limen/LighthouseBeam"
{
    Properties
    {
        _BeamColor ("Warm Amber Beam Color", Color) = (0.86, 0.68, 0.36, 1.0)
        _Intensity ("Clamped Beam Intensity", Range(0, 0.55)) = 0.26
        _FresnelPower ("Edge Softness Power", Range(0.8, 5.0)) = 2.3
        _NoiseScale ("Scrolling Dust Noise Scale", Float) = 0.14
        _NoiseSpeed ("Noise Scroll Speed", Float) = 0.45
        _NoiseStrength ("Noise Modulation", Range(0, 0.6)) = 0.28
        _BeamLength ("Beam Axial Length", Float) = 54.0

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
            Name "LimenLighthouseBeamForward"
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
                half4 _BeamColor;
                half _Intensity;
                half _FresnelPower;
                float _NoiseScale;
                float _NoiseSpeed;
                half _NoiseStrength;
                float _BeamLength;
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

            inline float LimenHash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            inline float LimenValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = LimenHash21(i);
                float b = LimenHash21(i + float2(1.0, 0.0));
                float c = LimenHash21(i + float2(0.0, 1.0));
                float d = LimenHash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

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

                float3 viewDir = normalize(GetCameraPositionWS() - i.positionWS);
                float3 n = normalize(i.normalWS);

                // Smooth Fresnel fade eliminates hard polygon cone silhouettes
                half ndv = saturate((half)abs(dot(n, viewDir)));
                half edgeFade = pow(ndv, _FresnelPower);

                // Smooth axial fade (soft launch at lantern cupola -> graceful feathering at far tip)
                float axialT = saturate(-i.positionOS.y / max(_BeamLength, 1.0));
                half nearFade = (half)smoothstep(0.0, 0.07, axialT);
                half farFade = (half)smoothstep(1.0, 0.14, axialT);
                half axialMask = nearFade * farFade;

                // Gently scrolling 2-octave volumetric dust/mist noise along cone axis
                float2 uv1 = float2(atan2(i.positionOS.z, i.positionOS.x) * 1.6, i.positionOS.y * _NoiseScale - _Time.y * _NoiseSpeed);
                float2 uv2 = uv1 * 1.9 + float2(3.1, -_Time.y * (_NoiseSpeed * 0.65));
                half nVal = (half)(LimenValueNoise(uv1) * 0.65 + LimenValueNoise(uv2) * 0.35);
                half noiseMod = lerp(1.0h - _NoiseStrength, 1.0h + _NoiseStrength * 0.5h, nVal);

                // Strict clamped luminance ceiling prevents ANY blown-out white hotspot when crossing moon or sea
                half safeIntensity = min(_Intensity, 0.36h);
                half alpha = saturate(edgeFade * axialMask * i.color.a * safeIntensity * noiseMod);
                half3 col = min(_BeamColor.rgb, half3(0.86h, 0.72h, 0.44h));
                col = saturate(col + LimenIGN(i.positionCS.xy));

                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}

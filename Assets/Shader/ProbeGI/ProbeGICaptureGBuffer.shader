Shader "Hidden/ProbeGI/CaptureGBuffer"
{
    Properties
    {
        _MainTex ("Albedo (RGB)", 2D) = "white" {}
        _BumpMap ("Normal Map", 2D) = "bump" {}
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" }

        Pass
        {
            Name "ProbeGI_CaptureOpaque"
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _PROBE_CAPTURE_NORMAL _PROBE_CAPTURE_DEPTH

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/SpaceTransforms.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
            CBUFFER_END

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_BumpMap);
            SAMPLER(sampler_BumpMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float3 tangentWS  : TEXCOORD2;
                float3 bitangentWS: TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);

                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(posWS);
                o.uv = input.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.tangentWS = TransformObjectToWorldDir(input.tangentOS.xyz);
                o.bitangentWS = cross(o.normalWS, o.tangentWS) * input.tangentOS.w;
                return o;
            }

            float4 Frag(Varyings input) : SV_Target0
            {
                #ifdef _PROBE_CAPTURE_DEPTH
                    return float4(input.positionCS.z, 0, 0, 1);
                #endif

                float4 albedo = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);

                float3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv));
                float3x3 tbn = float3x3(
                    normalize(input.tangentWS),
                    normalize(input.bitangentWS),
                    normalize(input.normalWS)
                );
                float3 normalWS = normalize(mul(normalTS, tbn));

                float2 octNormal = PackNormalOctQuadEncode(normalWS);
                octNormal = octNormal * 0.5 + 0.5;

                #ifdef _PROBE_CAPTURE_NORMAL
                    return float4(octNormal, 0, 0);
                #else
                    return float4(albedo.rgb, 128.0 / 255.0);
                #endif
            }
            ENDHLSL
        }
    }

    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" }

        Pass
        {
            Name "ProbeGI_CaptureCutout"
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _PROBE_CAPTURE_NORMAL _PROBE_CAPTURE_DEPTH

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/SpaceTransforms.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float _Cutoff;
            CBUFFER_END

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_BumpMap);
            SAMPLER(sampler_BumpMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float3 tangentWS  : TEXCOORD2;
                float3 bitangentWS: TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);

                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(posWS);
                o.uv = input.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.tangentWS = TransformObjectToWorldDir(input.tangentOS.xyz);
                o.bitangentWS = cross(o.normalWS, o.tangentWS) * input.tangentOS.w;
                return o;
            }

            float4 Frag(Varyings input) : SV_Target0
            {
                float4 albedo = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                clip(albedo.a - _Cutoff);

                #ifdef _PROBE_CAPTURE_DEPTH
                    return float4(input.positionCS.z, 0, 0, 1);
                #endif

                float3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv));
                float3x3 tbn = float3x3(
                    normalize(input.tangentWS),
                    normalize(input.bitangentWS),
                    normalize(input.normalWS)
                );
                float3 normalWS = normalize(mul(normalTS, tbn));

                float2 octNormal = PackNormalOctQuadEncode(normalWS);
                octNormal = octNormal * 0.5 + 0.5;

                #ifdef _PROBE_CAPTURE_NORMAL
                    return float4(octNormal, 0, 0);
                #else
                    float transInterior = saturate(albedo.a) * (128.0 / 255.0);
                    return float4(albedo.rgb, transInterior);
                #endif
            }
            ENDHLSL
        }
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" }

        Pass
        {
            Name "ProbeGI_CaptureTransparent"
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _PROBE_CAPTURE_NORMAL _PROBE_CAPTURE_DEPTH

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/SpaceTransforms.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
            CBUFFER_END

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(posWS);
                o.uv = input.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return o;
            }

            float4 Frag(Varyings input) : SV_Target0
            {
                #ifdef _PROBE_CAPTURE_DEPTH
                    clip(-1);
                    return float4(0, 0, 0, 0);
                #endif

                float4 albedo = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                float3 normalWS = normalize(input.normalWS);

                float2 octNormal = PackNormalOctQuadEncode(normalWS);
                octNormal = octNormal * 0.5 + 0.5;

                #ifdef _PROBE_CAPTURE_NORMAL
                    return float4(octNormal, 0, 0);
                #else
                    float transInterior = saturate(albedo.a) * (128.0 / 255.0);
                    return float4(albedo.rgb, transInterior);
                #endif
            }
            ENDHLSL
        }
    }

    Fallback Off
}

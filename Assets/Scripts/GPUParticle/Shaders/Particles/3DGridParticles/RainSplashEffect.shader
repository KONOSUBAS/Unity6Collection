Shader "Environment/RainSplashEffect"
{
    Properties
    {
        _MainTex ("Splash Texture", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (0.85, 0.9, 1.0, 0.85)
        _SplashScale ("Splash Scale", Float) = 1.0
        _NormalOffset ("Normal Offset", Float) = 0.005
        [Toggle(_FLIPBOOK_MODE)] _FlipbookMode ("Flipbook Mode", Float) = 0
        _FlipbookSize ("Flipbook Grid (NxN)", Int) = 4
        [Toggle(_FLIPBOOK_BLENDING)] _FlipbookBlending ("Flipbook Blending", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
        }

        Pass
        {
            Name "Rain Splash Effect"
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma shader_feature_local _FLIPBOOK_MODE
            #pragma shader_feature_local _FLIPBOOK_BLENDING

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Scripts/GPUParticle/Shaders/Particles/3DGridParticles/RainSplashEffectCommon.hlsl"

            StructuredBuffer<SplashData> _SplashBuffer;

            sampler2D _MainTex;
            float4 _BaseColor;
            float  _SplashScale;
            float  _NormalOffset;

            #ifdef _FLIPBOOK_MODE
            int _FlipbookSize;
            #endif

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                uint instanceID : SV_InstanceID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float  alpha : TEXCOORD1;
                #if defined(_FLIPBOOK_MODE) && defined(_FLIPBOOK_BLENDING)
                float2 uv2 : TEXCOORD2;
                float  blendFactor : TEXCOORD3;
                #endif
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = float4(0, 0, 0, 1); // degenerate default
                OUT.uv = float2(0, 0);
                OUT.alpha = 0;
                #if defined(_FLIPBOOK_MODE) && defined(_FLIPBOOK_BLENDING)
                OUT.uv2 = float2(0, 0);
                OUT.blendFactor = 0;
                #endif

                SplashData s = _SplashBuffer[IN.instanceID];
                float currentTime = _Time.y;
                float lifeNorm = SplashGetLifeNorm(s, currentTime);

                // Per-instance animation driven by lifeNorm
                float alpha = (1.0 - lifeNorm) * s.intensity;
                float size = s.size * _SplashScale * lerp(0.8, 1.35, lifeNorm);

                // TBN with per-instance rotation
                float3 tangentWS, bitangentWS;
                SplashBuildRotatedBasis(s.normalWS, s.rotation, tangentWS, bitangentWS);
                float3 n = normalize(s.normalWS);

                // Transform vertex — same pattern as DrawSingleProbeEffect / debug draw
                float3 scaledOS = IN.positionOS * size;
                float3 worldPos = s.positionWS
                                + n * _NormalOffset
                                + tangentWS  * scaledOS.x
                                + n          * scaledOS.y
                                + bitangentWS * scaledOS.z;

                OUT.positionCS = TransformWorldToHClip(worldPos);
                OUT.alpha = alpha;

                // UV — flipbook driven by lifeNorm, or pass through
                #ifdef _FLIPBOOK_MODE
                {
                    int N = max(_FlipbookSize, 1);
                    int totalFrames = N * N;
                    float frameF = lifeNorm * float(totalFrames - 1);
                    int frame0 = clamp(int(frameF), 0, totalFrames - 1);

                    int row0 = frame0 / N;
                    int col0 = frame0 % N;
                    float invN = 1.0 / float(N);
                    OUT.uv = float2(float(col0), float(N - 1 - row0)) * invN + IN.uv * invN;

                    #ifdef _FLIPBOOK_BLENDING
                    {
                        int frame1 = min(frame0 + 1, totalFrames - 1);
                        int row1 = frame1 / N;
                        int col1 = frame1 % N;
                        OUT.uv2 = float2(float(col1), float(N - 1 - row1)) * invN + IN.uv * invN;
                        OUT.blendFactor = frac(frameF);
                    }
                    #endif
                }
                #else
                {
                    OUT.uv = IN.uv;
                }
                #endif

                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half4 texColor = tex2D(_MainTex, IN.uv);
                return 1;
                #if defined(_FLIPBOOK_MODE) && defined(_FLIPBOOK_BLENDING)
                {
                    half4 texColor2 = tex2D(_MainTex, IN.uv2);
                    texColor = lerp(texColor, texColor2, IN.blendFactor);
                }
                #endif

                float alpha = IN.alpha * texColor.a * _BaseColor.a;
                clip(alpha - 0.001);

                return half4(_BaseColor.rgb * texColor.rgb, alpha);
            }
            ENDHLSL
        }
    }
}

Shader "Environment/RainSplashEffect"
{
    Properties
    {
        _MainTex ("Splash Texture", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (0.85, 0.9, 1.0, 0.85)
        _NormalIntensity ("Screen Distortion", Range(0, 0.1)) = 0.02
        _DepthFade ("Depth Fade", Float) = 0.5
        _ErosionSmoothness ("Erosion Smoothness", Range(0.01, 1)) = 0.3
        _EmissionIntensity ("Emission Intensity", Float) = 1.0
        _Specular ("Specular", Range(0, 1)) = 0.02
        _Smoothness ("Smoothness", Range(0, 1)) = 0.9
        _SplashScale ("Splash Scale", Float) = 1.0
        [Toggle(_FLIPBOOK_MODE)] _FlipbookMode ("Flipbook Mode", Float) = 0
        _FlipbookSize ("Flipbook Grid (NxN)", Int) = 4
        [Toggle(_FLIPBOOK_BLENDING)] _FlipbookBlending ("Flipbook Blending", Float) = 0
        [Toggle(_SIZE_ANIM)] _SizeAnim ("Size Animation", Float) = 0
        [Toggle(_ANGLE_ANIM)] _AngleAnim ("Angle Animation", Float) = 0
        _AnimLUT ("Anim LUT (Nx1: size multiplier XYZ)", 2D) = "white" {}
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
            #pragma shader_feature_local _SIZE_ANIM
            #pragma shader_feature_local _ANGLE_ANIM
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "Assets/Scripts/GPUParticle/Shaders/Particles/3DGridParticles/RainSplashEffectCommon.hlsl"

            StructuredBuffer<SplashData> _SplashBuffer;

            sampler2D _MainTex;
            half4  _BaseColor;
            float  _SplashScale;
            float  _NormalIntensity;
            float  _DepthFade;
            float  _ErosionSmoothness;
            float  _EmissionIntensity;
            float  _Specular;
            float  _Smoothness;

            #ifdef _SIZE_ANIM
            sampler2D _AnimLUT;
            #endif

            #ifdef _FLIPBOOK_MODE
            int _FlipbookSize;
            #endif

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                half4  color      : COLOR;      // r = erosion mask (0=center, 1=edge)
                uint   instanceID : SV_InstanceID;
            };

            struct Varyings
            {
                float4 positionCS  : SV_POSITION;
                float2 uv          : TEXCOORD0;
                float  alpha       : TEXCOORD1;
                float  lifeNorm    : TEXCOORD2;
                half3  normalWS    : TEXCOORD3;
                float3 positionWS  : TEXCOORD4;
                float4 screenPos   : TEXCOORD5;
                half4  vertexColor : TEXCOORD6;
                float  fogFactor   : TEXCOORD7;
                #if defined(_FLIPBOOK_MODE) && defined(_FLIPBOOK_BLENDING)
                float2 uv2         : TEXCOORD8;
                float  blendFactor : TEXCOORD9;
                #endif
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;

                SplashData s = _SplashBuffer[IN.instanceID];
                float currentTime = _Time.y;
                float lifeNorm = SplashGetLifeNorm(s, currentTime);

                // Per-instance animation
                #ifdef _SIZE_ANIM
                    float3 lutScale = tex2Dlod(_AnimLUT, float4(lifeNorm, 0.5, 0, 0)).rgb;
                    float3 size = s.startsize * lutScale;
                #else
                    float3 size = s.startsize;
                #endif

                #ifdef _ANGLE_ANIM
                    float3 eulerAngle = lerp(s.startangle, s.endangle, lifeNorm);
                #else
                    float3 eulerAngle = s.startangle;
                #endif

                // World position — same rotation applied to position and normal
                float3 posOS    = SplashRotate(eulerAngle, IN.positionOS * size);
                float3 normalWS = normalize(SplashRotate(eulerAngle, IN.normalOS));
                float3 worldPos = s.positionWS + posOS;

                float4 posCS = TransformWorldToHClip(worldPos);

                OUT.positionCS  = posCS;
                OUT.positionWS  = worldPos;
                OUT.normalWS    = normalWS;
                OUT.alpha       = (1.0 - lifeNorm) * s.intensity;
                OUT.lifeNorm    = lifeNorm;
                OUT.vertexColor = IN.color;
                OUT.screenPos   = ComputeScreenPos(posCS);
                OUT.fogFactor   = ComputeFogFactor(posCS.z);

                // UV / flipbook
                #ifdef _FLIPBOOK_MODE
                {
                    int N = max(_FlipbookSize, 1);
                    int totalFrames = N * N;
                    float frameF  = lifeNorm * float(totalFrames - 1);
                    int frame0    = clamp(int(frameF), 0, totalFrames - 1);
                    int row0 = frame0 / N, col0 = frame0 % N;
                    float invN = 1.0 / float(N);
                    OUT.uv = float2(float(col0), float(N - 1 - row0)) * invN + IN.uv * invN;
                    #ifdef _FLIPBOOK_BLENDING
                    {
                        int frame1 = min(frame0 + 1, totalFrames - 1);
                        int row1 = frame1 / N, col1 = frame1 % N;
                        OUT.uv2        = float2(float(col1), float(N - 1 - row1)) * invN + IN.uv * invN;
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
                float2 screenUV = IN.screenPos.xy / IN.screenPos.w;

                // ── Depth Fade ──────────────────────────────────────────────
                float sceneDepth = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                float depthFade  = saturate((sceneDepth - IN.screenPos.w) / max(_DepthFade, 1e-5));

                // ── Erosion ─────────────────────────────────────────────────
                // vertex.r: 0 = center (last to erode), 1 = edge (first to erode)
                // as lifeNorm rises the smoothstep window sweeps across the mask
                float erosion = smoothstep(IN.lifeNorm, IN.lifeNorm + _ErosionSmoothness,
                                           1.0 - IN.vertexColor.r);

                // ── Base texture ─────────────────────────────────────────────
                half4 texColor = tex2D(_MainTex, IN.uv);
                #if defined(_FLIPBOOK_MODE) && defined(_FLIPBOOK_BLENDING)
                {
                    half4 texColor2 = tex2D(_MainTex, IN.uv2);
                    texColor = lerp(texColor, texColor2, IN.blendFactor);
                }
                #endif

                // ── Alpha ────────────────────────────────────────────────────
                float alpha = saturate(IN.alpha * texColor.a * _BaseColor.a
                                       * IN.vertexColor.a * erosion * depthFade);
                clip(alpha - 0.001);

                // ── Screen Color Grab + Emission ─────────────────────────────
                // Distort screen UV along view-space normal, scaled by erosion mask
                half3 viewNormal   = TransformWorldToViewDir(normalize((float3)IN.normalWS));
                float2 distortedUV = screenUV + viewNormal.xy * IN.vertexColor.r * _NormalIntensity;
                half3 screenColor  = SampleSceneColor(distortedUV);
                half3 emission     = _BaseColor.rgb * _EmissionIntensity * screenColor;

                // ── PBR ──────────────────────────────────────────────────────
                InputData inputData = (InputData)0;
                inputData.positionWS              = IN.positionWS;
                inputData.normalWS                = normalize((float3)IN.normalWS);
                inputData.viewDirectionWS         = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                inputData.shadowCoord             = float4(0, 0, 0, 0); // transparent particles skip shadows
                inputData.fogCoord                = IN.fogFactor;
                inputData.vertexLighting          = half3(0, 0, 0);
                inputData.bakedGI                 = SampleSH(inputData.normalWS);
                inputData.normalizedScreenSpaceUV = screenUV;
                inputData.shadowMask              = half4(1, 1, 1, 1);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo     = 0;             // color driven entirely through emission
                surfaceData.metallic   = 0;
                surfaceData.specular   = _Specular.xxx;
                surfaceData.smoothness = _Smoothness;
                surfaceData.normalTS   = half3(0, 0, 1);
                surfaceData.emission   = emission;
                surfaceData.occlusion  = 1;
                surfaceData.alpha      = alpha;

                half4 color = UniversalFragmentPBR(inputData, surfaceData);
                color.rgb = MixFog(color.rgb, IN.fogFactor);
                color.a   = alpha;
                return color;
            }
            ENDHLSL
        }
    }
}

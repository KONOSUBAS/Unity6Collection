Shader "Environment/Foliage/AdvancedTree"
{
    Properties
    {
        //////////// Surface Options ////////////
        [Main(SurfaceOptions)] _SurfaceOptions ("Surface Options", Float) = 0.0
        [SubEnum(SurfaceOptions, UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 0.0
        [SubToggle(SurfaceOptions, FOG_ON)]_EnableFog ("Enable Fog", Float) = 0
        [SubToggle(SurfaceOptions, _ALPHATEST_ON)] _AlphaClip("Alpha Clip", Float) = 1.0
        [Sub(SurfaceOptions)][ShowIf(_AlphaClip, Equal, 1)] _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5
        [SubToggle(SurfaceOptions, CLIP_NORMAL)]_ClipNormal ("插片渐隐（侧视消隐）", Float) = 1
        [Sub(SurfaceOptions)][ShowIf(_ClipNormal, Equal, 1)] _ClipFadeIntensity("渐隐强度", Range(0.0, 1.0)) = 0.8
        [SubToggle(SurfaceOptions, MAIN_LIGHT_CALCULATE_SHADOWS)] _RecieveShadows("Receive Shadows", Float) = 1.0
        [HideInInspector][Sub(SurfaceOptions)]_PivotPositionOffset("Pivot Position Offset",vector) = (0,0,0,0)
//        [SubToggle(SurfaceOptions , CROSS_CLIP_FADE)]_CrossClipFade ("模型插片感减弱(需要模型的片法线)", Float) = 0

        //////////// Transluency Settings //////////
        [Main(TranslucencyOptions)] _PlantTranslucencyOptions("植被透射", Float) = 1.0
        [SubToggle(TranslucencyOptions , LEAF_MASK)]_LeafMask("树叶遮罩（Mask的R通道）" , float ) = 0.0
        [Sub(TranslucencyOptions)]_SubsurfaceColor("散射颜色" , color) = (0.9,0.7,0.2)
        [Sub(TranslucencyOptions)]_TransmissionIntensity("透射强度" , Range( 0, 1 ) )=0.6
        [Sub(TranslucencyOptions)]_SubsurfaceIntensity("次表面散射强度" , float )=0.2
        [Sub(TranslucencyOptions)]_SubsurfaceNormalBlend("次表面法线平滑" , Range(0, 1)) = 0.5

        //////////// Wind Settings ////////////
        [Main(WindOptions)] _WindOptions ("风力设置", Float) = 0.0
        [SubToggle(WindOptions, GLOBAL_WIND_3D)]_UseGlobalWind3D("使用3D全局风场", Float) = 0
        [Sub(WindOptions)]_GlobalNoise("Wind Noise Tex" ,2D) = "white"{}
        [Sub(WindOptions)]_WindDirWS("风向 XZ (x=WorldX, y=WorldZ)" , vector) = (1,0,0,0)
        [Sub(WindOptions)]_WindPower("风力强度 windStrength" , Range(0,100)) = 1.0
        [Sub(WindOptions)]_WindTimeSpeed("风速（时间缩放）windTimeSpeed" , float) = 1.0
        [Sub(WindOptions)]_WindNoiseUVScale("风噪声UV缩放 windNoiseUVScale" , float) = 0.08
        [Sub(WindOptions)]_TrunkFrequency("主干摆动频率 trunkFrequency" , float) = 0.5
        [Sub(WindOptions)]_TrunkAmplitude("主干摆动幅度（度）trunkAmplitude" , float) = 3.0
        [Sub(WindOptions)]_TrunkMaskThreshold("主干根部遮罩 trunkMaskThreshold" , Range(0,1)) = 0.1
        [Sub(WindOptions)]_BranchMultiplier("枝干摆动幅度 branchMultiplier" , float) = 0.2
        [Sub(WindOptions)]_LeafAmplitude("叶片颤动幅度 leafAmplitude" , float) = 0.4
        [Sub(WindOptions)]_LeafFrequency("叶片颤动频率 leafFrequency" , float) = 2.0
        [Sub(WindOptions)][HDR]_TintHighlightColor("运动高光颜色" ,color ) = (1 ,1 ,1)

        //////////// PlantColor Settings ////////////
        [Main(PlantColorOptions)] _PlantColorOptions ("植被基础颜色", Float) = 0.0
        [Sub(PlantColorOptions)]_BaseMap("Albedo(rgb) Alpha(a)" ,2D) = "white"{}
        [Sub(PlantColorOptions)]_Color("Color" , Color) = (1,1,1)
        [Sub(PlantColorOptions)]_ColorBlend("Color 混合比" , Range(0,1)) = 0.0
        [SubToggle(PlantColorOptions, NORMAL_TEX)]_NormalTex_ON ("Enable Normal Tex", Float) = 0
        [Tex(PlantColorOptions,_NormalScale)][ShowIf(_NormalTex_ON, Equal, 1)]_NormalMap("Normal Map" ,2D) = "bump"{}
        [HideInInspector]_NormalScale("Scale", Float) = 1.0
        [Sub(PlantColorOptions)]_OcclusionColor("内部AO颜色" , Color) = (0.2,0.3,0.1)

        //////////// Plant PBR Settings ////////////
        [Main(PlantPBROptions)] _PlantPBROptions ("植被PBR设置", Float) = 0.0
        [Sub(PlantPBROptions)]_MaskMap("MROA Map" ,2D) = "white"{}
        [Sub(PlantPBROptions)]_Roughness("叶片粗糙度" , Range(0.0,1.0)) = 0.5
        [MinMaxSlider(PlantPBROptions, _AOMin, _AOMax)] _BlendRange("模型AO", Range(-1.0 ,1.0)) = 1.0
        [HideInInspector] _AOMin("Blend Min Range", Range(-1.0 ,1.0)) = 0.0
        [HideInInspector] _AOMax("Blend Max Range", Range(-1.0 ,1.0)) = 1.0
        [Sub(PlantPBROptions)]_OcclusionStrength("叶片Ao" , Range(0.0,1.0)) = 0.2
        [Sub(PlantPBROptions)][HDR]_EmissionColor("自发光颜色" , Color) = (0,0,0)

        //////////// 3D Noise ////////////
        [Main(NoiseOptions , USE_3DNOISE_COLOR , off)] _NoiseSetting ("3D噪声混合颜色", Float) = 0.0
        [Sub(NoiseOptions)]_NoiseScale("噪声缩放" , Range(0.01,10) ) = 0.2
        [Sub(NoiseOptions)]_NoiseJitter("噪声偏移" , Range(0,1)) = 0.4
        [Sub(NoiseOptions)]_NoiseSize("噪点大小" , Range(0,1)) = 0.3
        [Sub(NoiseOptions)][HDR]_NoiseColor("噪声混合颜色" , Color) = (0,0,0)

        [HideInInspector][NoScaleOffset] unity_Lightmaps("unity_Lightmaps", 2DArray) = "" {}
        [HideInInspector][NoScaleOffset] unity_LightmapsInd("unity_LightmapsInd", 2DArray) = "" {}
        [HideInInspector][NoScaleOffset] unity_ShadowMasks("unity_ShadowMasks", 2DArray) = "" {}
    }
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType"="Opaque"
            "Queue"="AlphaTest+0"
        }

        Cull[_Cull]
        ZWrite On
        ZTest LEqual

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile _ DYNAMICLIGHTMAP_ON

            #pragma shader_feature MAIN_LIGHT_CALCULATE_SHADOWS
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature CLIP_NORMAL
            #pragma shader_feature NORMAL_TEX
            #pragma shader_feature FOG_ON
            #pragma shader_feature USE_3DNOISE_COLOR
            #pragma shader_feature LEAF_MASK
            #pragma shader_feature GLOBAL_WIND_3D

            #define ALPHA_DITHER
            #define PLANTS_FLUTTER

            #include "PlantsLib.hlsl"

            VertexOutput vert(VertexInput v)
            {
                VertexOutput o = (VertexOutput)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);

                half3 positionOS = v.positionOS.xyz;
                half ao = v.vertexCol.r;
                // 顶点色通道：g=枝干权重, b=叶片权重, a=主干距离（根部AO）
                // UV2(v.uv3.xyz)：对象空间叶片枝端 pivot 偏移

                float3 positionWS = TransformObjectToWorld(positionOS);
                half3 normalWS = TransformObjectToWorldNormal(v.normalOS);
                #ifdef NORMAL_TEX
                half3 tangentWS = TransformObjectToWorldDir(v.tangentOS.xyz);
                #endif

                half4 noise = NoiseSample(positionWS);
                float3 pivotPosWS = TransformObjectToWorld(float3(0, 0, 0));
                float3 leafPivotOS = v.uv3.xyz;
                positionWS = ApplyFoliageTreeWind(positionWS, pivotPosWS, leafPivotOS, v.vertexCol);

                o.tintHighlight = CalculateTintHighLight(positionWS, noise.a, ao);

                #ifdef NORMAL_TEX
                    half3 bitangentWS = cross(normalWS, tangentWS) * v.tangentOS.w;
                    o.normalWS = float4(normalWS, positionWS.x);
                    o.tangentWS = float4(tangentWS, positionWS.y);
                    o.bitangentWS = float4(bitangentWS, positionWS.z);
                #else
                    o.normalWS = normalWS;
                    o.positionWS = positionWS;
                #endif

                o.positionCS = TransformWorldToHClip(positionWS);

                #if defined(LIGHTMAP_ON)
                    OUTPUT_LIGHTMAP_UV(v.staticLightmapUV, unity_LightmapST, o.lightmapUVOrVertexSH.xy);
                #else
                    OUTPUT_SH(normalWS.xyz, o.lightmapUVOrVertexSH.xyz);
                #endif
                #if defined(DYNAMICLIGHTMAP_ON)
                    o.dynamicLightmapUV.xy = v.dynamicLightmapUV.xy * unity_DynamicLightmapST.xy + unity_DynamicLightmapST.zw;
                #endif

                half3 vertexLight = VertexLighting(positionWS, normalWS);
                #ifdef FOG_ON
                    half fogFactor = ComputeFogFactor(o.positionCS.z);
                #else
                    half fogFactor = 0;
                #endif
                o.fogFactorAndVertexLight = half4(fogFactor, vertexLight);

                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                    o.shadowCoord = GetShadowCoord(positionWS, o.positionCS);
                #endif

                o.color = v.vertexCol;
                o.uv = TRANSFORM_TEX(v.uv.xy, _BaseMap);
                return o;
            }

            half4 frag(VertexOutput IN, half facing : VFACE) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                #ifdef LOD_FADE_CROSSFADE
                    LODDitheringTransition(uint2(IN.positionCS.xy), unity_LODFade.x);
                #endif
                return float4(IN.color.aaa, 1);

                half3 normalWS = IN.normalWS.xyz;
                half3 srcNormal = IN.normalWS.xyz;

                #ifdef NORMAL_TEX
                    float3 WorldPosition = float3(IN.normalWS.w, IN.tangentWS.w, IN.bitangentWS.w);
                #else
                    float3 WorldPosition = IN.positionWS.xyz;
                #endif

                float3 WorldViewDirection = normalize(_WorldSpaceCameraPos.xyz - WorldPosition);

                half4 mainCol = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv.xy);
                half alpha = mainCol.a;
                #ifdef _ALPHATEST_ON
                    #ifdef CLIP_NORMAL
                        alpha = ApplyCardNormalFade(alpha, WorldPosition, WorldViewDirection, IN.positionCS);
                    #endif
                    AlphaCutOff(alpha, IN.positionCS);
                #endif

                #ifdef NORMAL_TEX
                    half3 normalT = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, IN.uv), _NormalScale);
                    half3x3 TBN = half3x3(IN.tangentWS.xyz, IN.bitangentWS.xyz, normalWS);
                    normalWS = normalize(mul(normalT, TBN));
                #endif

                half3 viewN = TransformWorldToViewDir(normalWS);
                viewN.z = abs(viewN.z);
                // normalWS = TransformViewToWorldDir(viewN);
                normalWS = lerp(srcNormal, normalWS, 1);
                // half3 viewsrcN = TransformWorldToViewDir(srcNormal);
                // viewsrcN.z = abs(viewsrcN.z);
                // srcNormal = TransformViewToWorldDir(viewsrcN);

                InputData inputData = (InputData)0;
                InitializeInputData(inputData, IN, WorldPosition, WorldViewDirection, normalWS);
                Light mainLight = GetMainLight(inputData.shadowCoord);

                half ao = RangeRemap(_AOMin, _AOMax, IN.color.a);
                half2 maskUV = TRANSFORM_TEX(IN.uv.xy, _MaskMap);
                half4 packedData = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, maskUV);
                half4 specGloss = CalculateRMO(packedData, _Roughness, 0.5, _OcclusionStrength);

                half3 baseColor;
                half3 color;
                #ifdef LEAF_MASK
                    if (packedData.r > 0.5)
                    {
                        baseColor = SetBaseColor(mainCol.xyz, ao, IN.tintHighlight);
                        #ifdef USE_3DNOISE_COLOR
                            baseColor *= SampleNoise(WorldPosition);
                        #endif
                        specGloss.r = ao * saturate(1.0 - pow(dot(inputData.normalWS, mainLight.direction) * 0.5 + 0.5, 1.25) * 0.45);
                        color = PlantsBRDF(inputData, mainLight, baseColor, specGloss, srcNormal);
                    }
                    else
                    {
                        baseColor = lerp(mainCol.xyz, _Color, _ColorBlend);
                        specGloss.r = ao;
                        color = BranchBRDF(inputData, mainLight, baseColor, specGloss);
                    }
                #else
                    baseColor = SetBaseColor(mainCol.xyz, ao, IN.tintHighlight);
                    #ifdef USE_3DNOISE_COLOR
                        baseColor *= SampleNoise(WorldPosition);
                    #endif
                    specGloss.r = ao * saturate(1.0 - pow(dot(inputData.normalWS, mainLight.direction) * 0.5 + 0.5, 1.25) * 0.45);
                    color = PlantsBRDF(inputData, mainLight, baseColor, specGloss, srcNormal);
                #endif

                color += baseColor * specGloss.a * _EmissionColor;

                #ifdef FOG_ON
                    color.rgb = MixFog(color.rgb, IN.fogFactorAndVertexLight.x);
                #endif

                return float4(color, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PlantsShadowPassVertex
            #pragma fragment PlantsShadowPassFragment
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing

            #pragma shader_feature GLOBAL_WIND_3D
            #define PLANTS_SHADOW
            #define SHADERPASS SHADERPASS_SHADOWCASTER
            #define ALPHA_DITHER
            #define PLANTS_FLUTTER
            #include "PlantsLib.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode" = "DepthNormalsOnly" }
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma exclude_renderers gles gles3 glcore
            #pragma target 4.5
            #pragma vertex PlantsDepthNormalPassVertex
            #pragma fragment PlantsDepthNormalPassFragment
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #pragma shader_feature GLOBAL_WIND_3D

            #define PLANTS_SHADOW
            #define ALPHA_DITHER
            #define PLANTS_FLUTTER
            #include "PlantsLib.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma exclude_renderers gles gles3 glcore
            #pragma target 4.5
            #pragma vertex PlantsDepthNormalPassVertex
            #pragma fragment PlantsDepthNormalPassFragment
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #pragma shader_feature GLOBAL_WIND_3D

            #define PLANTS_SHADOW
            #define ALPHA_DITHER
            #define PLANTS_FLUTTER
            #include "PlantsLib.hlsl"
            ENDHLSL
        }
    }
    CustomEditor "Yongshi.Rendering.M03.BaseGUI"
}

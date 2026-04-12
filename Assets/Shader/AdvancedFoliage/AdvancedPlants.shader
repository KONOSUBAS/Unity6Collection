Shader "Environment/Foliage/AdvancedPlants"
{
    Properties
    {
        [Main(SurfaceOptions)] _SurfaceOptions ("Surface Options", Float) = 0.0
        [SubEnum(SurfaceOptions, UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 0.0
        [SubToggle(SurfaceOptions, FOG_ON)]_EnableFog ("Enable Fog", Float) = 0
        
        [Header(AlphaSetting)]
        [Cutout(SurfaceOptions)] _AlphaClip("Alpha Clip", Float) = 1.0
        [Sub(SurfaceOptions)][ShowIf(_AlphaClip, Equal, 1)] _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5
        [Sub(SurfaceOptions)] _ClipFadeIntensity("削弱插片强度", Range(0.0, 1.0)) = 0.5
        
        [Header(ShaodowSettings)]
        [SubToggle(SurfaceOptions, MAIN_LIGHT_CALCULATE_SHADOWS)] _RecieveShadows("Receive Shadows", Float) = 1.0
        [Sub(SurfaceOptions)][ShowIf(_RecieveShadows, Equal, 1)] _ShadowStrength("Shadow Strength", Range(0.0, 1.0)) = 0.6
        [Sub(SurfaceOptions)]_PivotPositionOffset("Pivot Position Offset",vector) = (0,0,0,0)
        
        ///////////// Wind Settings //////////////
        [Main(WindOptions)] _WindOptions("风力设置", Float) = 0.0
        [Sub(WindOptions)]_GlobalNoise("Global Noise" ,2D) = "white"{}
        [Sub(WindOptions)]_MotionNoiseTilling("Global Noise Tilling" , float) = 1
        [Sub(WindOptions)]_WindPower("风力" , Range(0,2)) = 0.6
        [Sub(WindOptions)]_MotionSpeed("风速" , float) = 1
        [Sub(WindOptions)]_WindDirWS("风力方向" , vector) = (0,1,0,0)
        [HideInInspector] _WindDirY("", Float) = 0
        [Sub(WindOptions)]_PivotAOStrength("根部固定范围" , Range(0,1)) = 0.3
        [Sub(WindOptions)]_InteractionAmplitude("交互强度" , Range(0,1)) = 0.1
        [Sub(WindOptions)]_BendAmplitude("弯曲幅度" , float) = 0.6
        [Sub(WindOptions)][HDR]_TintHighlightColor("运动高光颜色(纯白代表无运动高光)" ,color ) = (1 ,1 ,1)
        
        //////////// Transluency Settings //////////
        [Main(TranslucencyOptions , _PLANT_TRANSLUCENCY , on)] _PlantTranslucencyOptions("植被透射", Float) = 0.0
        [SubToggle(TranslucencyOptions , LEAF_MASK)]_LeafMask("树叶遮罩（Mask的R通道）" , float ) = 0.0
        [Sub(TranslucencyOptions)]_SubsurfaceColor("次表面散射颜色" , color) = (0.9,0.7,0.2)
        [Sub(TranslucencyOptions)]_TransShadow( "透射阴影强弱", Range( 0, 1 ) ) = 0.5
        [Sub(TranslucencyOptions)]_TransmissionIntensity("透射强度" , Range(0,1) )=0.2
        [Sub(TranslucencyOptions)]_SubsurfaceIntensity("次表面散射强度" , Range(0,1) )=0.2
        
        ////////////  PlantColor Settings ////////////
        [Main(PlantColorOptions)] _PlantColorOptions ("ֲ植被基础颜色", Float) = 0.0
        [Sub(PlantColorOptions)]_BaseMap("Albedo(rgb) Alpha(a)" ,2D) = "white"{}
        [SubToggle(PlantColorOptions, NORMAL_TEX)]_NormalTex_ON ("Enable Normal Tex", Float) = 0
        [Tex(PlantColorOptions,_NormalScale)][ShowIf(_NormalTex_ON, Equal, 1)]_NormalMap("Normal Map" ,2D) = "bump"{}
        [HideInInspector]_NormalScale("Scale", Float) = 1.0

        [Space(5)]
        [Sub(PlantColorOptions)]_Color("Color" , Color) = (1,1,1)
        [Sub(PlantColorOptions)]_ColorBlend("Color 混合比" , Range(0,1)) = 0.0
        [AdvancedHeaderProperty][SubToggle(PlantColorOptions, _TERRAIN_COLOR_BLEND)] _TerrainBlend("开启地形颜色混合", Float) = 0
        [Advanced][Tex(PlantColorOptions)][ShowIf(_TerrainBlend, Equal, 1)]_TerrainColorMap("地形颜色贴图" ,2D) = "black"{}
        [Advanced][Sub(PlantColorOptions)][ShowIf(_TerrainBlend, Equal, 1)]_TerrainPos("地形位置(XY) 地形长宽(ZW)" ,Vector) = (0,0,500,500)
        [Advanced][Sub(PlantColorOptions)][ShowIf(_TerrainBlend, Equal, 1)]_TerrainColorBlend("地形颜色混合比" ,Range(0,1)) = 0.6
        [Sub(PlantColorOptions)]_OcclusionColor("内部AO颜色" , Color) = (0.2,0.3,0.1)
        
        ///////////// Plant PBR Settings ///////////////////
        [Main(PlantPBROptions)] _PlantPBROptions ("植被PBR设置", Float) = 0.0
        [Sub(PlantPBROptions)]_MaskMap("MROA Map" ,2D) = "white"{}
//        [Sub(PlantPBROptions)]_Metallic("叶片金属度" , Range(0.0,1.0)) = 0.0
        [Sub(PlantPBROptions)]_Roughness("叶片粗糙度" , Range(0.0,1.0)) = 0.5
        [MinMaxSlider(PlantPBROptions, _AOMin, _AOMax)] _BlendRange("模型AO", Range(-1.0 ,1.0)) = 1.0
        [HideInInspector] _AOMin("Blend Min Range", Range(0.0 ,1.0)) = 0.0
        [HideInInspector] _AOMax("Blend Max Range", Range(0.0 ,1.0)) = 1.0
        [Sub(PlantPBROptions)]_OcclusionStrength("叶片AO" , Range(0.0,1.0)) = 1.0
        [Sub(PlantPBROptions)][HDR]_EmissionColor("自发光颜色" , Color) = (0,0,0)
        
        [Toggle(SIM_PROCEDURAL_INSTANCING_ENABLED)]_EnableGPUInstancing ("Enable GPU Instrance Indirect", Float) = 1
        [HideInInspector][NoScaleOffset] unity_Lightmaps("unity_Lightmaps", 2DArray) = "" {}
        [HideInInspector][NoScaleOffset] unity_LightmapsInd("unity_LightmapsInd", 2DArray) = "" {}
        [HideInInspector][NoScaleOffset] unity_ShadowMasks("unity_ShadowMasks", 2DArray) = "" {}
        
        [HideInInspector] _NEAR_FADE_MODE_AUTO("", Float) = 0.0
        [HideInInspector] _NEAR_FADE_MODE_FRAG("", Float) = 0.0
        [HideInInspector] _NEAR_FADE_MODE_OBJECT("", Float) = 0.0
        [HideInInspector] _NearFadeAlpha("", Float) = 0.0
        [HideInInspector]_DissolveTexture("", 2D) = "white" {}
        [HideInInspector]_DissolveDistortTexture("", 2D) = "white" {}
        [HideInInspector]_DissolveSliceDistortTexture("", 2D) = "white" {}
        [HideInInspector]_DissolveSliceDistortTexture2("", 2D) = "white" {}
        [HideInInspector]_DissolveTextureOffsetSpeed("", Vector) = (0, 0, 0, 0)
        [HideInInspector]_DissolveDistortTextureOffsetSpeed("", Vector) = (0, 0, 0, 0)
        [HideInInspector]_DissolveDistortStrength("", Vector) = (0, 0, 0, 0)
        [HideInInspector]_DissolveSliceDistortTextureOffsetSpeed("", Vector) = (0, 0, 0, 0)
        [HideInInspector]_DissolveSliceDistortStrength("", Vector) = (0, 0, 0, 0)
        [HideInInspector]_DissolveSliceDistortTextureOffsetSpeed2("", Vector) = (0, 0, 0, 0)
        [HideInInspector]_DissolveSliceDistortStrength2("", Vector) = (0, 0, 0, 0)
        [HideInInspector]_DissolveFactor("", Float) = 0
        [HideInInspector]_DissolveWidth("", Float) = 0
        [HideInInspector]_DissolveAnimationSpeed("", Float) = 0
        [HideInInspector]_DissolveType("", Float) = 0
        [HideInInspector]_DissolveColor("", Color) = (0, 0, 0, 0)
        [HideInInspector]_DissolveSliceColor("", Color) = (0, 0, 0, 0)
        [HideInInspector]_DissolveSliceColor2("", Color) = (0, 0, 0, 0)
        [HideInInspector]_DissolveSliceMatrix0("", Vector) = (0, 0, 0, 0)
        [HideInInspector]_DissolveSliceMatrix1("", Vector) = (0, 0, 0, 0)
        [HideInInspector]_DissolveSliceMatrix2("", Vector) = (0, 0, 0, 0)
        [HideInInspector]_DissolveSliceParams("", Vector) = (0, 0, 0, 0)
        [HideInInspector]_DissolveSliceBoundParams("", Vector) = (0, 0, 0, 0)
        [HideInInspector]_UseDissolveSlice("", Float) = 0
        [HideInInspector]_DissolveSliceType("", Float) = 0
        [HideInInspector] _FillOuter("", Vector) = (0, 0, 0, 0)
        [HideInInspector] _FillInner("", Vector) = (0, 0, 0, 0)
        [HideInInspector] _FillSoft("", Float) = 0.0
        [HideInInspector] _EffectDstBlend("", Float) = 0.0
        [HideInInspector] _SnowEnable("Enable Terrain Coverage (Demo)", Float) = 0.0
        [HideInInspector] _SnowFoliageUpDotFloor("Foliage Snow Up Dot Floor", Range(0,1)) = 0.95
        [HideInInspector] _SnowFoliageStableMask("Foliage Snow Stable Mask", Range(0,1)) = 0.88
    }
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType"="Opaque"
            "Queue"="AlphaTest+1"
        }

        Cull[_Cull]
        ZWrite On
        ZTest LEqual

        Pass
        {
            Name "Forward"
            Tags
            {
                "LightMode" = "UniversalForward"
            }

            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
           #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma multi_compile _ DOTS_INSTANCING_ON

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS

            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile _ DYNAMICLIGHTMAP_ON

            
            #pragma shader_feature _PLANT_TRANSLUCENCY
            // #pragma shader_feature SIM_PROCEDURAL_INSTANCING_ENABLED
            #pragma shader_feature MAIN_LIGHT_CALCULATE_SHADOWS
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            
            #pragma shader_feature NORMAL_TEX
            #pragma shader_feature LEAF_MASK
            #pragma shader_feature _TERRAIN_COLOR_BLEND
            #pragma shader_feature FOG_ON
            
            #include "PlantsLib.hlsl"

            
            // #define SIM_PROCEDURAL_INSTANCING_ENABLED
            VertexOutput vert(VertexInput v
                #ifdef SIM_PROCEDURAL_INSTANCING_ENABLED
	            , uint ID: SV_InstanceID
                #endif
	            )
            {
                VertexOutput o = (VertexOutput)0;
                #ifdef SIM_PROCEDURAL_INSTANCING_ENABLED
                    o.instanceID = ID;
                #else
	                UNITY_SETUP_INSTANCE_ID(v);
                    UNITY_TRANSFER_INSTANCE_ID(v, o);
                #endif

                half3 positionOS = v.positionOS;
               
                half ao = v.vertexCol.a;
                
                ao = RangeRemap(_PivotAOStrength,1,ao);
                // Reset Object WorldMatrix
                #ifdef SIM_PROCEDURAL_INSTANCING_ENABLED
				SetupMatrix(ID);
                #endif

                float3 positionWS = TransformObjectToWorld(positionOS);
                half3 normalWS = TransformObjectToWorldNormal( v.normalOS );
                
                half4 noise = NoiseSample(positionWS);
                float3 pivotPosOS = _PivotPositionOffset ;
                float3 scale = float3(
			        length(UNITY_MATRIX_M._m00_m10_m20),
			        0,
			        length(UNITY_MATRIX_M._m02_m12_m22)
		        );
                float3 perPivotPos = float3(1-v.uv3.x*2 ,0, v.uv3.y*2-1) * scale ;
                // pivotPosOS += perPivotPos;
               
                float3 pivotPosWS = TransformObjectToWorld(pivotPosOS) ;
                half3 relativePos = positionWS - pivotPosWS;
                #ifdef NORMAL_TEX
                    half3 tangentWS = TransformObjectToWorldDir(v.tangentOS.xyz);
                    positionWS = CalculateOffsetPos(pivotPosWS , relativePos, noise.xy, ao, normalWS, tangentWS);
                #else
                    positionWS = CalculateOffsetPos(pivotPosWS , relativePos, noise.xy, ao, normalWS, normalWS);
                #endif
                positionWS += pivotPosWS;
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
					OUTPUT_LIGHTMAP_UV( v.staticLightmapUV, unity_LightmapST, o.lightmapUVOrVertexSH.xy );
                #endif

                #if !defined(LIGHTMAP_ON)
                    OUTPUT_SH(normalWS.xyz, o.lightmapUVOrVertexSH.xyz);
                #endif

                #if defined(DYNAMICLIGHTMAP_ON)
					o.dynamicLightmapUV.xy = v.dynamicLightmapUV.xy * unity_DynamicLightmapST.xy + unity_DynamicLightmapST.zw;
                #endif

                half3 vertexLight = VertexLighting(positionWS, normalWS);

                #ifdef FOG_ON
					half fogFactor = ComputeFogFactor(o.positionCS.z );
                #else
                half fogFactor = 0;
                #endif
                o.fogFactorAndVertexLight = half4(fogFactor, vertexLight);

                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
					o.shadowCoord = GetShadowCoord(positionWS, o.positionCS);
                #endif

                o.color = v.vertexCol;
                o.uv = TRANSFORM_TEX(v.uv.xy ,_BaseMap);
                o.positionOS_Coverage = v.positionOS.xyz;
                o.normalOS_Coverage = v.normalOS;
                
                #if DISSOLVE_OBJECT_SLICE
                    APPLY_DISSOLVE_SLICE_VERTEX(o, positionWS);
                #endif
                
                return o;
            }

            half4 frag(VertexOutput IN, half facing : VFACE) : SV_Target
            {
                #ifndef SIM_PROCEDURAL_INSTANCING_ENABLED
	                UNITY_SETUP_INSTANCE_ID(IN);
                #endif
                // return half4(IN.color.xy,0,1);
                #ifdef LOD_FADE_CROSSFADE
					LODDitheringTransition(uint2(IN.positionCS.xy), unity_LODFade.x);
                #endif

                #if DISSOLVE_OBJECT
                    APPLY_DISSOLVE_CLIP(IN.uv);
                #endif

                #if DISSOLVE_OBJECT_SLICE
                    APPLY_DISSOLVE_SLICE_CLIP(IN.slicePos, IN.uv);
                #endif

                //////////  NORMAL SETTING  //////////
                // 球形法线
                half3 normalWS = IN.normalWS.xyz;
                
                #ifdef NORMAL_TEX
                    float3 WorldPosition = float3(IN.normalWS.w, IN.tangentWS.w, IN.bitangentWS.w);
                #else
                    float3 WorldPosition = IN.positionWS.xyz;
                #endif
                
                float3 WorldViewDirection = normalize(_WorldSpaceCameraPos.xyz - WorldPosition);
                half4 mainCol = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv.xy);
                half alpha = mainCol.a;
               #ifdef _ALPHATEST_ON
                    half nov = abs(dot(normalWS, WorldViewDirection));
	                float2 screenPixPos = GetNormalizedScreenSpaceUV(IN.positionCS).xy * _ScreenParams.xy;
	                float dither = Dither8x8Bayer( fmod(screenPixPos.x, 8), fmod(screenPixPos.y, 8) );
	                alpha = lerp(alpha , alpha* lerp(1,dither,_ClipFadeIntensity) ,pow(1-nov,4));
                    AlphaCutOff(alpha,IN.positionCS);
                #endif
                normalWS = normalize(lerp(normalWS, WorldViewDirection,0.2));

                
                normalWS = facing > 0 ? normalWS : -normalWS;
                #ifdef NORMAL_TEX
                    half3 normalT = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap , sampler_NormalMap , IN.uv),_NormalScale);
                    // half3 binormal = normalize(cross(WorldViewDirection, half3(0,1,0)));
                    // half3 tangent = normalize(cross(binormal, normalWS));
                    // binormal = normalize(cross(normalWS ,tangent ));
                    // half3x3 TBN = half3x3(tangent.xyz, binormal.xyz, normalWS);
                    half3x3 TBN = half3x3(IN.tangentWS.xyz, IN.bitangentWS.xyz, normalWS);
                    normalWS = normalize(mul(normalT, TBN));
                #endif
                
                InputData inputData = (InputData)0;
                InitializeInputData(inputData, IN, WorldPosition, WorldViewDirection, normalWS );
                #ifdef _TERRAIN_COLOR_BLEND
                    half3 terrainCol = SAMPLE_TEXTURE2D(_TerrainColorMap , sampler_TerrainColorMap , (WorldPosition.xz - _TerrainPos.xy)/_TerrainPos.zw);
                    mainCol.xyz = lerp(mainCol.xyz , terrainCol , _TerrainColorBlend);
                #endif

                Light mainLight = GetMainLight(inputData.shadowCoord);
                half ao = RangeRemap(_AOMin ,  _AOMax, IN.color.a);
                half2 maskUV = TRANSFORM_TEX(IN.uv.xy, _MaskMap);
                half4 packedData = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, maskUV);
                half4 specGloss = CalculateRMO(packedData, _Roughness, 0.5, _OcclusionStrength);
                half3 baseColor = SetBaseColor(mainCol.xyz, ao, IN.tintHighlight);
                half smoothness = specGloss.g;
                half3 normalTS = half3(0, 0, 1);
                #ifdef NORMAL_TEX
                    normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, IN.uv), _NormalScale);
                #endif
                if (_SnowEnable > 0.5)
                {
                    half3 normalWSForCoverage;
                    #ifdef NORMAL_TEX
                        half3x3 tangentToWorld = half3x3(IN.tangentWS.xyz, IN.bitangentWS.xyz, IN.normalWS.xyz);
                        normalWSForCoverage = normalize(TransformTangentToWorld(normalTS, tangentToWorld));
                    #else
                        normalWSForCoverage = IN.normalWS.xyz;
                    #endif
                    // Use world-space height for snow mask so different LOD pivots don't desync.
                    float heightForCoverage = WorldPosition.y;
                    half coverageMetallic = 0.0h;
                    ApplyGlobalSnow(WorldPosition, WorldPosition, normalWSForCoverage, normalWSForCoverage, heightForCoverage, baseColor, smoothness, normalTS, ao, 1.0h, _SnowFoliageUpDotFloor, _SnowFoliageStableMask, coverageMetallic);
                    specGloss.g = smoothness;
                    #ifdef NORMAL_TEX
                        normalWS = normalize(TransformTangentToWorld(normalTS, tangentToWorld));
                    #endif
                    inputData.normalWS = normalWS;
                }
                half3 color = PlantsBRDF(inputData, mainLight, baseColor, ao, specGloss);
                
                //Emission
	            color += baseColor * _EmissionColor * specGloss.a;

                #if DISSOLVE_OBJECT
                    APPLY_DISSOLVE_COLOR(color);
                #endif

                #if DISSOLVE_OBJECT_SLICE
                    APPLY_DISSOLVE_SLICE_COLOR(color);
                #endif
                
                #ifdef FOG_ON
					color.rgb = MixFog(color.rgb, IN.fogFactorAndVertexLight.x);
                #endif

                return float4(color.rgb,1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags
            {
                "LightMode" = "ShadowCaster"
            }

            ColorMask 0

            HLSLPROGRAM
           #pragma target 4.5
            #pragma vertex PlantsShadowPassVertex
            #pragma fragment PlantsShadowPassFragment
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            // #pragma shader_feature SIM_PROCEDURAL_INSTANCING_ENABLED

            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing
            #pragma multi_compile _ DOTS_INSTANCING_ON
            
            #define SHADERPASS SHADERPASS_SHADOWCASTER
            #define GRASS_SHADOW
            
            #include "PlantsLib.hlsl"
            ENDHLSL
        }
        Pass
        {
           Name "DepthNormalsOnly"
            Tags{"LightMode" = "DepthNormalsOnly"}

            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma exclude_renderers gles gles3 glcore
           #pragma target 4.5

            #pragma vertex PlantsDepthNormalPassVertex
            #pragma fragment PlantsDepthNormalPassFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _ALPHATEST_ON
           #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            // #pragma shader_feature SIM_PROCEDURAL_INSTANCING_ENABLED

            //--------------------------------------
            // GPU Instancing
            #pragma multi_compile_instancing
            #pragma multi_compile _ DOTS_INSTANCING_ON
            #define GRASS_SHADOW

            #include "PlantsLib.hlsl"

            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags{"LightMode" = "DepthOnly"}

            ZWrite On
            ColorMask R
            Cull[_Cull]

            HLSLPROGRAM
            #pragma exclude_renderers gles gles3 glcore
           #pragma target 4.5

            #pragma vertex PlantsDepthOnlyPassVertex
            #pragma fragment PlantsDepthOnlyPassFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _ALPHATEST_ON
           #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            // #pragma shader_feature SIM_PROCEDURAL_INSTANCING_ENABLED
            
            //--------------------------------------
            // GPU Instancing
            #pragma multi_compile_instancing
            #pragma multi_compile _ DOTS_INSTANCING_ON
            #define GRASS_SHADOW
            #pragma shader_feature_local _ALPHATEST_ON

            #include "PlantsLib.hlsl"

            ENDHLSL
        }

        Pass
        {
            //特殊需求, 草地无AO
            Name "AO Mask"
            Tags{"LightMode" = "AoMask"}

            ZWrite Off
            ZTest Always //只能用_CameraDepthTexture自己判断
            ZClip Off
            ColorMask R
            Cull[_Cull]

            HLSLPROGRAM
            #pragma exclude_renderers gles gles3 glcore
           #pragma target 4.5

            #pragma vertex PlantsDepthNormalPassVertex
            #pragma fragment PlantsAoMaskPassFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            // #pragma shader_feature SIM_PROCEDURAL_INSTANCING_ENABLED
            
            //--------------------------------------
            // GPU Instancing
            #pragma multi_compile_instancing
            #pragma multi_compile _ DOTS_INSTANCING_ON
            #define GRASS_SHADOW
            #pragma shader_feature_local _ALPHATEST_ON

            #include "PlantsLib.hlsl"

            ENDHLSL
        }
    }
    CustomEditor "Yongshi.Rendering.M03.BaseGUI"
}
Shader "Hidden/ProbeGI/DebugSphere"
{
    // 在每个探针位置画一个球，球面像素根据 worldNormal 反推 octahedral 方向，
    // 从 atlas 对应 tile 取数据，可视化烘焙的 16x16 G-Buffer 内容。
    // 类似 ReflectionProbe 的可视化球，但显示的是 ProbeGI 的烘焙数据。

    Properties
    {
        _ProbeIndex ("Probe Index", Int) = 0
        _DebugMode  ("Debug Mode (0=Albedo, 1=Normal, 2=Distance, 3=SkyVis, 4=Interior, 5=Trans, 6=Irradiance)", Int) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+100" }

        Pass
        {
            Name "ProbeGIDebugSphere"
            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "ProbeGI.hlsl"

            // Irradiance RT: 由 ProbeGISystem 在 debug 时全局绑定
            // 仅 Mode=6(Irradiance) 时使用
            Texture2D<float4> _ProbeGIIrradianceAtlas;

            int _ProbeIndex;
            int _DebugMode;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 dir = normalize(input.normalWS);

                // 双分辨率 atlas 寻址：通过 probeIndex 自动判断 8×8 还是 16×16
                int2 tileOrigin;
                int  octRes;
                GetProbeAtlasInfo(_ProbeIndex, tileOrigin, octRes);

                float2 octUV = DirectionToOctUV(dir);
                int2 localCoord = clamp(int2(octUV * octRes), 0, octRes - 1);
                int2 atlasCoord = tileOrigin + localCoord;

                // Mode 6: Irradiance（relighting 之后的 HDR 中间结果）
                if (_DebugMode == 6)
                {
                    float3 irradiance = _ProbeGIIrradianceAtlas.Load(int3(atlasCoord, 0)).rgb;
                    // 简单 tonemap 防爆
                    irradiance = irradiance / (1.0 + irradiance);
                    return half4(irradiance, 1);
                }

                // 其他模式：解码 atlas 烘焙数据
                ProbeGITexelData texel = LoadProbeGITexel(_ProbeIndex, localCoord);

                if (_DebugMode == 0) return half4(texel.albedo, 1);                          // Albedo
                if (_DebugMode == 1) return half4(texel.normal * 0.5 + 0.5, 1);              // Normal (世界空间)
                if (_DebugMode == 2) return half4(texel.distanceToSurface.xxx, 1);            // Distance (归一化 [0,1])
                if (_DebugMode == 3) return half4(texel.skyVisibility.xxx, 1);                // SkyVis
                if (_DebugMode == 4) return half4(0, texel.interiorMask, 0, 1);               // Interior (绿色越亮越室内)
                if (_DebugMode == 5) return half4(texel.translucency, 0, 0, 1);               // Translucency (红色越亮越透)

                return half4(1, 0, 1, 1); // magenta = unknown mode
            }
            ENDHLSL
        }
    }

    Fallback Off
}

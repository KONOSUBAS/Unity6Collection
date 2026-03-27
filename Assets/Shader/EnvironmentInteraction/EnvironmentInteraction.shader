Shader "Environment/Interaction"
{
    Properties
    {
        [Main(RenderSettingGroup, _, on, off)] _RenderSettingGroup ("Render Settings", Float) = 1.0
        [Preset(RenderSettingGroup, environment_interaction)] _Mode ("模式", Float) = 0
        [Space(5)]
        
        
        [ShowIf(_Mode, Equal, 0)]
        [Main(ForceShapeGroup, _, on, off)] _ForceShapeGroup ("作用力", Float) = 1.0
        [Sub(ForceShapeGroup)][Helpbox(Vertex Color)] _HelpBoxWave ("无作用变量%顶点色控制强度%( R - 作用力, G - 颜色 )", Float) = 1
        
        [SubTitle(ForceShapeGroup, Force)]
//        [Sub(ForceShapeGroup)]_BumpScale("遗留作用力强度", Float) = 1.0
        [Sub(ForceShapeGroup)]_BrushNormalScale("作用力强度", Float) = 1.0
        [Space(2)]
//        [Sub(ForceShapeGroup)]_BumpMap ("遗留法线贴图", 2D) = "bump" {}
        [Sub(ForceShapeGroup)]_BrushNormalMap ("法线贴图(RGB法线, A显隐)", 2D) = "blue" {} //因为a通道存显隐值, 不设置为法线
        
        [SubTitle(ForceShapeGroup, Color)]
        [Sub(ForceShapeGroup)]_FoamMap ("颜色贴图(单通道R)", 2D) = "white" {}
        [Sub(ForceShapeGroup)][HDR]_FoamColor("颜色", Color) = (0, 0, 0, 1)
        
        
        [ShowIf(_Mode, Equal, 1)]
        [Main(BlueTearGroup, _, on, off)] _BlueTearGroup ("蓝眼泪", Float) = 1.0
        [Sub(BlueTearGroup)][Helpbox(Vertex Color)] _HelpBoxBlueTear ("无作用变量%顶点色控制强度%( R - 蓝眼泪 )", Float) = 1
        [Sub(BlueTearGroup)]_Mask1Map ("Mask贴图", 2D) = "white" {}
        [Sub(BlueTearGroup)]_BlueTearIntensity("蓝眼泪强度", Range(0, 1)) = 1
//        [Sub(BlueTearGroup)]_BlueTearSize("大小", Range(0, 1)) = 0.2
//        [Sub(BlueTearGroup)]_BlueTearMaxValue("最大值", Range(0, 1)) = 0.2
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline"="UniversalPipeline"
            "Queue"="Transparent"
        }

        Pass
        {
            Name "Environment Interaction Force & Foam"
            Tags
            {
                "LightMode"="EnvironmentInteraction0"
            }

            Cull Off
            Blend One One, One One
            BlendOp Add, Max
            ZTest Off
            ZWrite Off

            HLSLPROGRAM
            // #pragma enable_d3d11_debug_symbols

            #pragma vertex vert
            #pragma fragment fragRt0
            #pragma multi_compile_instancing

            #include "EnvironmentInteractionInput.hlsl"
            #include "EnvironmentInteractionPass.hlsl"
            
            ENDHLSL
        }

        Pass
        {
            Name "WaterAdditions Mask"
            Tags
            {
                "LightMode"="EnvironmentInteraction1"
            }

            Cull Off
            Blend One OneMinusSrcColor, One OneMinusSrcAlpha
            BlendOp Max
            ZTest Off
            ZWrite Off
            
            ColorMask R

            HLSLPROGRAM
            // #pragma enable_d3d11_debug_symbols

            #pragma vertex vert
            #pragma fragment fragRt1
            #pragma multi_compile_instancing

            #include "EnvironmentInteractionInput.hlsl"
            #include "EnvironmentInteractionPass.hlsl"
            
            ENDHLSL
        }
    }

    CustomEditor "Yongshi.Rendering.M03.BaseGUI"
}
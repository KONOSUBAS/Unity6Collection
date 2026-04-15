Shader "Custom/Debug/Debug_Global_Wind_3D"
{
    Properties
    {
        _BaseSize("Base Size", Float) = 0.5
        _MaxSpeed("Max Speed (for stretch)", Float) = 5.0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }

        Pass
        {
            Name "ForwardUnlitDebug"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma exclude_renderers gles gles3 glcore
            #pragma target 4.5
            #pragma vertex DebugWindPassVertex
            #pragma fragment DebugWindPassFragment
            #include "DebugGlobalWind3DPass.hlsl"
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}

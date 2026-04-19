Shader "Hidden/Environment/RainSplashProbeIndirectSample"
{
    Properties
    {
        _BaseColor("Base Color", Color) = (0.85, 0.9, 1.0, 0.85)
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
            Name "Rain Splash Probe Indirect Sample"
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Scripts/GPUParticle/Shaders/Particles/3DGridParticles/RainSplashProbeIndirectCommon.hlsl"

            float4 _BaseColor;

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                uint instanceID : SV_InstanceID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float upDot : TEXCOORD2;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                RainSplashProbePoint probePoint = RainSplashGetProbePoint(IN.instanceID);
                float3 positionWS = RainSplashTransformVertexToWS(probePoint, IN.positionOS);
                OUT.positionCS = TransformWorldToHClip(positionWS);
                OUT.normalWS = RainSplashTransformDirectionToWS(probePoint, IN.normalOS);
                OUT.uv = IN.uv;
                OUT.upDot = probePoint.upDot;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float fresnel = 1.0 - saturate(IN.normalWS.y * 0.5 + 0.5);
                float alpha = saturate(_BaseColor.a * lerp(0.75, 1.0, IN.upDot) * (0.65 + fresnel * 0.35));
                return half4(_BaseColor.rgb, alpha);
            }
            ENDHLSL
        }
    }
}

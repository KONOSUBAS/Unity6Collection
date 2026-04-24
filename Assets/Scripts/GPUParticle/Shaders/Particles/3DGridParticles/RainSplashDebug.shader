Shader "Hidden/Environment/RainSplashDebug"
{
    Properties
    {
        _BaseColor("Base Color", Color) = (1, 0.2, 0.9, 0.9)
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
            Name "Splash Debug"
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Scripts/GPUParticle/Shaders/Particles/3DGridParticles/RainSplashEffectCommon.hlsl"

            StructuredBuffer<SplashData> _SplashBuffer;
            float4 _BaseColor;
            float _CurrentTime;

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
                float  lifeNorm : TEXCOORD1;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                SplashData s = _SplashBuffer[IN.instanceID];

                float3 tangentWS, bitangentWS;
                SplashBuildRotatedBasis(s.normalWS, s.rotation, tangentWS, bitangentWS);
                float3 n = normalize(s.normalWS);
                float3 scaledOS = IN.positionOS * s.size;
                float3 worldPos = s.positionWS + n * 0.01
                                + tangentWS   * scaledOS.x
                                + n           * scaledOS.y
                                + bitangentWS * scaledOS.z;

                OUT.positionCS = TransformWorldToHClip(worldPos);
                OUT.uv = IN.uv;
                OUT.lifeNorm = SplashGetLifeNorm(s, _CurrentTime);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                
                float brightness = lerp(1.0, 0.3, IN.lifeNorm);
                float3 color = float3(0.2, 1.0, 0.3) * brightness;
                return half4(color, _BaseColor.a);
            }
            ENDHLSL
        }
    }
}

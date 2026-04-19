Shader "Hidden/Environment/RainDirectionDepthCapture"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "RainDirectionDepth"
            Tags { "LightMode"="SRPDefaultUnlit" }
            ZWrite On
            ZTest LEqual
            Cull Back
            Blend Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float depthN : TEXCOORD0;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 ws = TransformObjectToWorld(IN.positionOS.xyz);
                float3 vs = TransformWorldToView(ws);
                OUT.positionCS = TransformWorldToHClip(ws);
                OUT.depthN = saturate((-vs.z) / max(_ProjectionParams.z, 1e-5));
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                return half4(IN.depthN, 0, 0, 1);
            }
            ENDHLSL
        }
    }
}

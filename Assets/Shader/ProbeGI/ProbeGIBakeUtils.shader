Shader "Hidden/ProbeGI/BakeUtils"
{
    // Utility passes for ProbeGI baking pipeline.
    // Pass 0: Copy depth buffer to R32_Float color texture
    // Pass 1: Resolve stencil buffer to R8 interior mask (stencil > 127 → 1.0)

    Properties
    {
        _MainTex ("Source", 2D) = "black" {}
    }

    SubShader
    {
        // =============================================
        // Pass 0: Depth → Color (R32_Float)
        // Blit from depth RT to a color RT for compute shader access.
        // =============================================
        Pass
        {
            Name "DepthToColor"
            ZTest Always
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragDepth

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings   { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionCS = float4(input.positionOS.xy * 2.0 - 1.0, 0.5, 1.0);
                #if UNITY_UV_STARTS_AT_TOP
                    o.positionCS.y = -o.positionCS.y;
                #endif
                o.uv = input.uv;
                return o;
            }

            float4 FragDepth(Varyings input) : SV_Target
            {
                float depth = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).r;
                return float4(depth, 0, 0, 1);
            }
            ENDHLSL
        }

        // =============================================
        // Pass 1: Stencil Resolve → Interior Mask
        // Fullscreen quad with stencil test: stencil > 127 → interior (1.0)
        // The color RT is pre-cleared to 0 (exterior).
        // Depth/stencil buffer from the G-Buffer capture must be bound.
        // =============================================
        Pass
        {
            Name "StencilResolve"
            ZTest Always
            ZWrite Off
            Cull Off

            Stencil
            {
                Ref 127
                Comp Greater
                ReadMask 255
            }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragResolve

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"

            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings Vert(uint vertexID : SV_VertexID)
            {
                Varyings o;
                // Fullscreen triangle from vertex ID
                float2 uv = float2((vertexID << 1) & 2, vertexID & 2);
                o.positionCS = float4(uv * 2.0 - 1.0, 0.5, 1.0);
                return o;
            }

            float4 FragResolve(Varyings input) : SV_Target
            {
                return float4(1, 0, 0, 1); // interior
            }
            ENDHLSL
        }
    }

    Fallback Off
}

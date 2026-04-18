Shader "Hidden/ProbeGI/InteriorStencil"
{
    // Two-pass stencil volume shader for interior detection.
    // Rendered AFTER the G-Buffer capture (depth buffer is filled with scene geometry).
    // Uses the existing depth buffer for depth testing, ZWrite is off.
    //
    // Algorithm:
    //   Pass 0 (front faces): When front face FAILS depth test (behind scene geometry) → Stencil +1
    //   Pass 1 (back faces):  When back face FAILS depth test (behind scene geometry) → Stencil -1
    //
    // Result:
    //   Stencil 0   → Probe is outside the volume at this texel direction (Exterior)
    //   Stencil 255 → Probe is inside the volume (wrapped -1) (Interior)

    SubShader
    {
        // Pass 0: Front faces — increment stencil on depth fail
        Pass
        {
            Name "InteriorStencil_FrontFace"
            Cull Back
            ZTest LEqual
            ZWrite Off
            ColorMask 0

            Stencil
            {
                Comp Always
                Pass Keep
                ZFail IncrWrap
            }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/SpaceTransforms.hlsl"

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings   { float4 positionCS : SV_POSITION; };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return o;
            }

            half4 Frag(Varyings input) : SV_Target { return 0; }
            ENDHLSL
        }

        // Pass 1: Back faces — decrement stencil on depth fail
        Pass
        {
            Name "InteriorStencil_BackFace"
            Cull Front
            ZTest LEqual
            ZWrite Off
            ColorMask 0

            Stencil
            {
                Comp Always
                Pass Keep
                ZFail DecrWrap
            }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/SpaceTransforms.hlsl"

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings   { float4 positionCS : SV_POSITION; };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return o;
            }

            half4 Frag(Varyings input) : SV_Target { return 0; }
            ENDHLSL
        }
    }

    Fallback Off
}

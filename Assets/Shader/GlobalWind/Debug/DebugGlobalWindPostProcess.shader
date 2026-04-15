Shader "PostProcess/DebugGlobalWind"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Render Image", 2D) = "Grey" {}
    }
    
    HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Assets/Shader/GlobalWind/SampleGlobalWind3D.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

        TEXTURE2D(_MainTex);
        float4 _MainTex_TexelSize;

        struct appdata
        {
            uint vertexID : SV_VertexID;
        };

        struct v2f
        {
            float4 positionCS : SV_POSITION;
            float2 texcoord   : TEXCOORD0;
        };

        v2f FullscreenVert(appdata v)
        {
            v2f o;
            o.positionCS = GetFullScreenTriangleVertexPosition(v.vertexID);
            o.texcoord   = GetFullScreenTriangleTexCoord(v.vertexID);
            return o;
        }

        float4 Fragment(v2f input) : SV_Target
        {
            uint2 positionSS = input.texcoord * _ScreenSize.xy;
            uint sliceNumber = 16;
            uint2 centerXY = uint2(_ScreenSize.x / 2.0f, _ScreenSize.y * 0.8f);
            uint sliceWidth = 108;
            uint2 leftBottomBoundarySS = centerXY - half2(sliceNumber/2, 0.5f) * sliceWidth;
            uint2 rightTopBoundarySS = centerXY + half2(sliceNumber/2, 0.5f) * sliceWidth;
            
            uint2 greaterThanLeftBottomBoundary = step(leftBottomBoundarySS, positionSS);
            uint2 lessThanRightTopBoundary = step(positionSS, rightTopBoundarySS);
            uint2 inside = lessThanRightTopBoundary * greaterThanLeftBottomBoundary;
            uint inside2 = inside.x * inside.y;

            uint sliceDepth = (positionSS.x - leftBottomBoundarySS.x) / sliceWidth;
            half2 sliceUV = half2(
                frac((positionSS.x - leftBottomBoundarySS.x) / (half)sliceWidth),
                frac((positionSS.y - leftBottomBoundarySS.y) / (half)sliceWidth));
            half sliceBorder = step(0.99f, sliceUV.x);

            half4 debugColor = 0;
            float3 uvw = float3(sliceUV.x, frac(half(sliceDepth)/(half)sliceNumber), sliceUV.y);
            float4 windParameters = SAMPLE_TEXTURE3D_LOD(_GlobalWindVolume3D, sampler_GlobalWindVolume3D, uvw, 0);

            #if DEBUG_DIRECTION
            debugColor = half4((windParameters.xyz + 1) / 2, 1);
            #elif DEBUG_SPEED
            float lerpMeter = clamp((windParameters.w - 0.1f) / (5.0f - 0.1f), 0.0, 1.0);
            debugColor = lerp(half4(0, 1, 0, 1), half4(1, 0, 0, 1), lerpMeter);
            #endif

            debugColor = lerp(debugColor, half4(0, 0, 0, 1), sliceBorder);
            
            float2 uv = input.texcoord;
            #if UNITY_UV_STARTS_AT_TOP
                if (_MainTex_TexelSize.y < 0)
                    uv.y = 1 - uv.y;
            #endif
            
            return lerp(SAMPLE_TEXTURE2D(_MainTex, sampler_LinearClamp, uv), debugColor, inside2);
        }
    
    ENDHLSL
    
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            Name "Debug Global Wind"
            HLSLPROGRAM
            #pragma multi_compile DEBUG_DIRECTION DEBUG_SPEED
            #pragma vertex FullscreenVert
            #pragma fragment Fragment
            ENDHLSL
        }
    }
}

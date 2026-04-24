Shader "Hidden/Environment/RainSplashIndirect"
{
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
            Name "Rain Splash Indirect"
            ZWrite Off
            Cull Off
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct SplashParticle
            {
                float3 positionWS;
                float startTime;
                float3 normalWS;
                float lifeTime;
                float size;
                float rotation;
                float intensity;
                float _padding;
            };

            StructuredBuffer<SplashParticle> _SplashBuffer;

            float4 _SplashColor;
            float _GlobalSplashScale;
            float _CurrentTime;

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                uint instanceID : SV_InstanceID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float alpha : TEXCOORD1;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                SplashParticle p = _SplashBuffer[IN.instanceID];

                float age = _CurrentTime - p.startTime;
                float lifeNorm = saturate(age / max(p.lifeTime, 1e-5));
                float alive = step(age, p.lifeTime - 1e-5);
                float alpha = alive * (1.0 - lifeNorm) * p.intensity;

                float size = p.size * _GlobalSplashScale * alive * lerp(0.8, 1.35, lifeNorm);
                float3 n = normalize(p.normalWS);
                float3 refAxis = abs(n.y) < 0.95 ? float3(0.0, 1.0, 0.0) : float3(1.0, 0.0, 0.0);
                float3 tangent = normalize(cross(refAxis, n));
                float3 bitangent = normalize(cross(n, tangent));
                float2 centered = IN.positionOS.xy;
                float3 offset = (tangent * centered.x + bitangent * centered.y) * size;
                float3 worldPos = p.positionWS + offset;

                OUT.positionCS = TransformWorldToHClip(worldPos);
                OUT.uv = IN.uv;
                OUT.alpha = alpha;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float2 d = IN.uv * 2.0 - 1.0;
                float r2 = dot(d, d);
                float body = saturate(1.0 - r2);
                float ring = saturate(1.0 - abs(sqrt(saturate(r2)) - 0.65) * 8.0);
                float alpha = IN.alpha * saturate(body * 0.65 + ring * 0.75);

                clip(alpha - 0.001);
                float3 rgb = _SplashColor.rgb * alpha;
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}

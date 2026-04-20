using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace GPUScreenSpaceParticles
{
    public class RainSplashGpuDrivenRendererFeature : ScriptableRendererFeature
    {
        [System.Serializable]
        public class Settings
        {
            public RenderPassEvent passEvent = RenderPassEvent.AfterRenderingDeferredLights;
        }

        private class RainSplashGpuDrivenPass : ScriptableRenderPass
        {
            private class PassData
            {
                public Camera camera;
                public TextureHandle depthTexture;
                public TextureHandle normalsTexture;
                public TextureHandle activeColorTexture;
                public TextureHandle activeDepthTexture;
                public int normalEncodingMode;
            }

            public void Setup(RenderPassEvent passEvent)
            {
                renderPassEvent = passEvent;
                ConfigureInput(ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Normal);
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
                UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();

                using (var builder = renderGraph.AddUnsafePass<PassData>("RainSplashBlindProbePass", out var passData))
                {
                    passData.camera = cameraData.camera;
                    passData.depthTexture = resourceData.cameraDepthTexture;
                    passData.normalsTexture = resourceData.cameraNormalsTexture;
                    passData.activeColorTexture = resourceData.activeColorTexture;
                    passData.activeDepthTexture = resourceData.activeDepthTexture;
                    // Mode 0 = raw normalWS in [-1,+1]. Matches URP cameraNormalsTexture (SNorm)
                    // and GBuffer2 when _GBUFFER_NORMALS_OCT is disabled.
                    passData.normalEncodingMode = 0;

                    if (!passData.normalsTexture.IsValid() &&
                        resourceData.gBuffer != null &&
                        resourceData.gBuffer.Length > 2 &&
                        resourceData.gBuffer[2].IsValid())
                    {
                        passData.normalsTexture = resourceData.gBuffer[2];
                        // Flip to URP oct packing only when the project actually enabled
                        // _GBUFFER_NORMALS_OCT on the active deferred renderer.
                        passData.normalEncodingMode = Shader.IsKeywordEnabled("_GBUFFER_NORMALS_OCT") ? 1 : 0;
                    }

                    if (passData.depthTexture.IsValid())
                        builder.UseTexture(passData.depthTexture, AccessFlags.Read);
                    if (passData.normalsTexture.IsValid())
                        builder.UseTexture(passData.normalsTexture, AccessFlags.Read);
                    if (passData.activeColorTexture.IsValid())
                        builder.UseTexture(passData.activeColorTexture, AccessFlags.WriteAll);
                    if (passData.activeDepthTexture.IsValid())
                        builder.UseTexture(passData.activeDepthTexture, AccessFlags.Read);

                    builder.AllowPassCulling(false);
                    builder.SetRenderFunc(static (PassData data, UnsafeGraphContext context) =>
                    {
                        if (data.camera == null || !data.depthTexture.IsValid())
                            return;

                        CommandBuffer nativeCmd = CommandBufferHelpers.GetNativeCommandBuffer(context.cmd);
                        RTHandle depthHandle = data.depthTexture;
                        RTHandle normalsHandle = data.normalsTexture;
                        RTHandle activeColor = data.activeColorTexture;
                        RTHandle activeDepth = data.activeDepthTexture;

                        if (activeColor != null)
                        {
                            if (activeDepth != null)
                                context.cmd.SetRenderTarget(activeColor, activeDepth);
                            else
                                context.cmd.SetRenderTarget(activeColor);
                        }

                        foreach (RainSplashGpuDrivenSystem system in RainSplashGpuDrivenSystem.ActiveInstances)
                        {
                            if (system == null || !system.isActiveAndEnabled)
                                continue;

                            system.ExecuteForCameraWithRTHandles(nativeCmd, data.camera, depthHandle, normalsHandle, data.normalEncodingMode);
                        }
                    });
                }
            }
        }

        public Settings settings = new Settings();
        private RainSplashGpuDrivenPass _pass;

        public override void Create()
        {
            _pass = new RainSplashGpuDrivenPass();
            _pass.Setup(settings.passEvent);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (_pass == null)
                return;

            renderer.EnqueuePass(_pass);
        }
    }
}

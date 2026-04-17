using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.RenderGraphModule;

namespace ProbeGI
{
    /// <summary>
    /// ScriptableRendererFeature that injects the combined ProbeGI pipeline:
    ///   1. Relighting (baked G-Buffer → transient irradiance RT)
    ///   2. SH conversion (transient irradiance → SH buffer, globally bound)
    /// Executes after shadows are rendered so shadow maps and light data are available.
    /// </summary>
    public class ProbeGIRelightingFeature : ScriptableRendererFeature
    {
        ProbeGIRelightingPass m_Pass;

        public override void Create()
        {
            m_Pass = new ProbeGIRelightingPass
            {
                renderPassEvent = RenderPassEvent.AfterRenderingShadows + 1
            };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            var system = ProbeGISystem.Instance;
            if (system == null || !system.IsLoaded)
                return;

            renderer.EnqueuePass(m_Pass);
        }

        protected override void Dispose(bool disposing)
        {
            m_Pass = null;
        }

        class ProbeGIRelightingPass : ScriptableRenderPass
        {
            [System.Obsolete]
            public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
            {
                var system = ProbeGISystem.Instance;
                if (system == null || !system.IsLoaded)
                    return;

                var cmd = CommandBufferPool.Get("ProbeGI Relighting+SH");
                system.DispatchRelightingAndSH(cmd);
                context.ExecuteCommandBuffer(cmd);
                CommandBufferPool.Release(cmd);
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var system = ProbeGISystem.Instance;
                if (system == null || !system.IsLoaded)
                    return;

                using (var builder = renderGraph.AddUnsafePass<PassData>("ProbeGI Relighting+SH", out var passData))
                {
                    passData.system = system;
                    builder.AllowPassCulling(false);

                    builder.SetRenderFunc(static (PassData data, UnsafeGraphContext ctx) =>
                    {
                        data.system.DispatchRelightingAndSH(ctx.cmd);
                    });
                }
            }

            class PassData
            {
                public ProbeGISystem system;
            }
        }
    }
}

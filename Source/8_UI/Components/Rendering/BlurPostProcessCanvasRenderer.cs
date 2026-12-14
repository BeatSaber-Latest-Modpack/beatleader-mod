using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace BeatLeader.UI.Rendering {
    /// <summary>
    /// A post-process renderer for a camera space canvas.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    internal class BlurPostProcessCanvasRenderer : MonoBehaviour {
        public int lodFactor = 1;

        private static readonly int blurredTexPropertyId = Shader.PropertyToID("_BlurredTex");
        private static readonly int blurTempRTPropertyId = Shader.PropertyToID("_BlurTempRT");

        private RenderTexture? _blurredTexture;
        private BlurPass? _blurPass;
        private Camera _camera = null!;

        private void Start() {
            _camera = GetComponent<Camera>();
            _blurredTexture = CreateTexture(lodFactor);
            _blurPass = new BlurPass(_blurredTexture, BundleLoader.Materials.blurMaterial);
            Shader.SetGlobalTexture(blurredTexPropertyId, _blurredTexture);
            RenderPipelineManager.beginCameraRendering += HandleBeginCameraRendering;
        }

        private void OnDestroy() {
            RenderPipelineManager.beginCameraRendering -= HandleBeginCameraRendering;
            _blurredTexture?.Release();
        }

        private void HandleBeginCameraRendering(ScriptableRenderContext context, Camera camera) {
            if (camera != _camera || _blurPass == null || !enabled) return;
            camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(_blurPass);
        }

        public static void SetFallbackTexture(Color color) {
            var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            texture.SetPixel(0, 0, color);
            texture.Apply();
            Shader.SetGlobalTexture(blurredTexPropertyId, texture);
        }

        private static RenderTexture CreateTexture(int factor) {
            var renderTexture = new RenderTexture(
                Mathf.Max(Screen.width / factor, 1),
                Mathf.Max(Screen.height / factor, 1),
                0,
                RenderTextureFormat.ARGB32
            );
            renderTexture.Create();
            return renderTexture;
        }

        private class BlurPass : ScriptableRenderPass {
            private class PassData {
                public TextureHandle source;
                public RenderTexture blurredTexture = null!;
                public Material material = null!;
            }

            private readonly RenderTexture _blurredTexture;
            private readonly Material _material;

            public BlurPass(RenderTexture blurredTexture, Material material) {
                _blurredTexture = blurredTexture;
                _material = material;
                renderPassEvent = RenderPassEvent.BeforeRenderingOpaques;
                requiresIntermediateTexture = true;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData) {
                var resourceData = frameData.Get<UniversalResourceData>();
                if (resourceData.isActiveTargetBackBuffer) return;

                using var builder = renderGraph.AddUnsafePass<PassData>("BeatLeader.OverlayCanvas", out var passData);
                passData.source = resourceData.activeColorTexture;
                passData.blurredTexture = _blurredTexture;
                passData.material = _material;

                builder.UseTexture(passData.source);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (PassData data, UnsafeGraphContext context) => {
                    var cmd = CommandBufferHelpers.GetNativeCommandBuffer(context.cmd);
                    var blurred = data.blurredTexture;
                    cmd.GetTemporaryRT(blurTempRTPropertyId, blurred.width, blurred.height, 0, FilterMode.Bilinear, GraphicsFormat.R32G32B32A32_SFloat);
                    cmd.Blit(data.source, blurTempRTPropertyId);
                    cmd.Blit(blurTempRTPropertyId, blurred, data.material);
                    cmd.ReleaseTemporaryRT(blurTempRTPropertyId);
                });
            }
        }
    }
}
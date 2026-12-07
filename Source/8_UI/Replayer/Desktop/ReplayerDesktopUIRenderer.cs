using BeatLeader.Models;
using BeatLeader.UI.Rendering;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Zenject;

namespace BeatLeader.UI.Replayer.Desktop {
    internal class ReplayerDesktopUIRenderer : MonoBehaviour {
        [Inject] private readonly ICameraController _cameraController = null!;
        [Inject] private readonly ReplayLaunchData _launchData = null!;

        /// <summary>
        /// The camera the UI is rendered with, null when the UI is drawn as a screen space overlay.
        /// </summary>
        public Camera? RenderCamera { get; private set; }

        private void Awake() {
            if (_launchData.DisableBuiltinCamera) {
                // No replayer camera to stack onto (e.g. Camera2 is rendering instead). Camera2 shows its
                // output through a screen space overlay canvas, so the UI has to be an overlay too to stay on top,
                // which leaves no scene image to blur behind it
                BlurPostProcessCanvasRenderer.SetFallbackTexture(new Color(0.1f, 0.1f, 0.1f, 1f));
                return;
            }

            RenderCamera = gameObject.AddComponent<Camera>();
            RenderCamera.cullingMask = 1 << 5;
            RenderCamera.clearFlags = CameraClearFlags.Depth;
            RenderCamera.nearClipPlane = 0.1f;
            RenderCamera.farClipPlane = 1f;
            RenderCamera.enabled = false;
        }

        private void Start() {
            var baseCamera = _cameraController.Camera;
            if (RenderCamera == null || baseCamera == null) return;

            // URP ignores depth-only clearing on standalone cameras, so the UI camera has to be
            // stacked as an overlay on top of the replayer camera instead of rendered manually
            RenderCamera.GetUniversalAdditionalCameraData().renderType = CameraRenderType.Overlay;
            baseCamera.GetUniversalAdditionalCameraData().cameraStack.Add(RenderCamera);

            var postProcessRenderer = gameObject.AddComponent<BlurPostProcessCanvasRenderer>();
            postProcessRenderer.lodFactor = 2;

            RenderCamera.enabled = true;
        }
    }
}

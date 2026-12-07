using BeatLeader.Models;
using BeatLeader.UI.Rendering;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Zenject;

namespace BeatLeader.UI.Replayer.Desktop {
    internal class ReplayerDesktopUIRenderer : MonoBehaviour {
        [Inject] private readonly ICameraController _cameraController = null!;

        public Camera RenderCamera { get; private set; } = null!;

        private void Awake() {
            RenderCamera = gameObject.AddComponent<Camera>();
            RenderCamera.cullingMask = 1 << 5;
            RenderCamera.clearFlags = CameraClearFlags.Depth;
            RenderCamera.nearClipPlane = 0.1f;
            RenderCamera.farClipPlane = 1f;
            RenderCamera.enabled = false;
        }

        private void Start() {
            var baseCamera = _cameraController.Camera;
            if (baseCamera == null) {
                // No replayer camera to stack onto (e.g. Camera2 is rendering instead)
                var postProcessRenderer = gameObject.AddComponent<BlurPostProcessCanvasRenderer>();
                postProcessRenderer.lodFactor = 2;
                return;
            }

            // URP ignores depth-only clearing on standalone cameras, so the UI camera has to be
            // stacked as an overlay on top of the replayer camera instead of rendered manually
            RenderCamera.GetUniversalAdditionalCameraData().renderType = CameraRenderType.Overlay;
            baseCamera.GetUniversalAdditionalCameraData().cameraStack.Add(RenderCamera);
            RenderCamera.enabled = true;
        }
    }
}

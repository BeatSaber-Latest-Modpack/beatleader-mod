using BeatLeader.Models;
using BeatLeader.UI.Rendering;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Zenject;

namespace BeatLeader.UI.Replayer.Desktop {
    internal class ReplayerDesktopUIRenderer : MonoBehaviour {
        [Inject] private readonly ICameraController _cameraController = null!;
        [Inject] private readonly ReplayLaunchData _launchData = null!;

        public Camera? RenderCamera { get; private set; }

        private void Awake() {
            if (_launchData.DisableBuiltinCamera) {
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

            RenderCamera.GetUniversalAdditionalCameraData().renderType = CameraRenderType.Overlay;
            baseCamera.GetUniversalAdditionalCameraData().cameraStack.Add(RenderCamera);

            var postProcessRenderer = gameObject.AddComponent<BlurPostProcessCanvasRenderer>();
            postProcessRenderer.lodFactor = 2;

            RenderCamera.enabled = true;
        }
    }
}
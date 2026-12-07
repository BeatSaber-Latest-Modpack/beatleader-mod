using BeatLeader.Models;
using BeatLeader.Utils;
using UnityEngine;
using VRUIControls;
using Zenject;

namespace BeatLeader.Replayer.Tweaking {
    internal class GarbageDisablerTweak : GameTweak {
        [Inject] private readonly MainCamera _mainCamera;
        [InjectOptional] private readonly ICameraController? _cameraController;

        [FirstResource(RequireActiveInHierarchy = true)]
        private readonly SaberBurnMarkArea _burnMarkArea;

        [FirstResource]
        private readonly VRLaserPointer _pointer;

        private AudioListener? _audioListener;

        public override void Initialize() {
            this.LoadResources();

            _pointer.gameObject.SetActive(!InputUtils.UsesFPFC);
            _burnMarkArea.gameObject.SetActive(!InputUtils.UsesFPFC);

            // The audio listener lives on the main camera, so it has to be moved before disabling it
            var hadAudioListener = _mainCamera.GetComponentInChildren<AudioListener>() != null;
            _mainCamera.gameObject.SetActive(false);
            if (hadAudioListener) {
                var camera = _cameraController?.Camera;
                var listenerObject = camera != null ? camera.gameObject : new GameObject("ReplayerAudioListener");
                if (!listenerObject.TryGetComponent(out _audioListener)) {
                    _audioListener = listenerObject.AddComponent<AudioListener>();
                }
            }
        }
        public override void Dispose() {
            if (_pointer != null)
                _pointer.gameObject.SetActive(true);

            if (_burnMarkArea != null)
                _burnMarkArea.gameObject.SetActive(true);

            if (_audioListener != null)
                Object.Destroy(_audioListener);

            if (_mainCamera != null)
                _mainCamera.gameObject.SetActive(true);
        }
    }
}

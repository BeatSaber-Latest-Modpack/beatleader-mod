using BeatLeader.Models;
using BeatLeader.Models.AbstractReplay;
using Zenject;

namespace BeatLeader.Replayer.Tweaking {
    internal class ReplayFailTweak : GameTweak {
        [Inject] private readonly IReplayTimeController _timeController = null!;
        [Inject] private readonly GameEnergyCounter _energyCounter = null!;
        [Inject] private readonly ReplayLaunchData _launchData = null!;

        public override void Initialize() {
            _timeController.SongReachedReplayEndEvent += HandleReplayFinished;
        }

        public override void Dispose() {
            _timeController.SongReachedReplayEndEvent -= HandleReplayFinished;
        }

        private void HandleReplayFinished() {
            //TODO: add br support
            if (_launchData.IsBattleRoyale || _launchData.MainReplay.ReplayData.FinishType is not ReplayFinishType.Failed) return;
            //a single change takes only one life when playing with the battery energy
            for (var i = _energyCounter.batteryLives; i > 0; i--) {
                _energyCounter.ProcessEnergyChange(-1f);
            }
        }
    }
}
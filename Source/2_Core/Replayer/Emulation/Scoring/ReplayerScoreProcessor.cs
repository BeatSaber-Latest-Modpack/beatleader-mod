using System;
using System.Collections.Generic;
using System.Reflection;
using BeatLeader.Interop;
using BeatLeader.Models;
using BeatLeader.Models.AbstractReplay;
using BeatLeader.Utils;
using IPA.Utilities;
using UnityEngine;
using Zenject;

namespace BeatLeader.Replayer.Emulation {
    public class ReplayerScoreProcessor : MonoBehaviour {
        #region Injection

        [Inject] private readonly ScoreController _scoreController = null!;
        [Inject] private readonly ComboController _comboController = null!;
        [Inject] private readonly GameEnergyCounter _gameEnergyCounter = null!;
        [Inject] private readonly IReplayBeatmapEventsProcessor _beatmapEventsProcessor = null!;
        [Inject] private readonly IReplayBeatmapData _replayBeatmapData = null!;
        [Inject] private readonly IBeatmapTimeController _beatmapTimeController = null!;
        [Inject] private readonly IVirtualPlayersManager _playersManager = null!;
        [Inject] private readonly PlayerHeadAndObstacleInteraction _headAndObstacleInteraction = null!;

        #endregion

        #region Setup

        private int _lastEventIndex;

        private void Awake() {
            _noteControllerEmulator = new GameObject("NoteControllerEmulator").AddComponent<NoteControllerEmulator>();

            _beatmapEventsProcessor.NoteEventDequeuedEvent += HandleNoteBeatmapEventDequeued;
            _beatmapEventsProcessor.WallEventDequeuedEvent += HandleWallBeatmapEventDequeued;
            _beatmapEventsProcessor.EventQueueAdjustStartedEvent += HandleQueueAdjustStarted;
            _beatmapEventsProcessor.EventQueueAdjustFinishedEvent += HandleQueueAdjustFinished;
        }

        private void OnDestroy() {
            _noteWasCutEnergyCounterPatch.Dispose();
            _noteWasMissedEnergyCounterPatch.Dispose();
            _finishSwingRatingCounterPatch.Dispose();
            _scoringMultisilencer.Dispose();

            _beatmapEventsProcessor.NoteEventDequeuedEvent -= HandleNoteBeatmapEventDequeued;
            _beatmapEventsProcessor.WallEventDequeuedEvent -= HandleWallBeatmapEventDequeued;
            _beatmapEventsProcessor.EventQueueAdjustStartedEvent -= HandleQueueAdjustStarted;
            _beatmapEventsProcessor.EventQueueAdjustFinishedEvent -= HandleQueueAdjustFinished;
        }

        private bool SetupEmulator(NoteEvent noteEvent, IReplayNoteComparator noteComparator) {
            _lastEventIndex = _replayBeatmapData.FindNoteDataForEvent(noteEvent, noteComparator, _lastEventIndex, out var noteData);
            if (noteData is null) return false;
            var noteCutInfo = noteEvent.noteCutInfo.SaturateNoteCutInfo(noteData!);
            _noteControllerEmulator.Setup(noteData!, noteCutInfo);
            return true;
        }

        #endregion

        #region Simulation

        private NoteControllerEmulator _noteControllerEmulator = null!;

        private static bool _lastCutIsGood;
        private static float _lastCutBeforeCutRating;
        private static float _lastCutAfterCutRating;
        private static LinkedListNode<NoteEvent>? _lastNoteEvent;

        private void SimulateNoteWasCut(NoteEvent noteEvent, IReplayNoteComparator noteComparator, bool isGoodCut) {
            if (!SetupEmulator(noteEvent, noteComparator)) return;
            if (isGoodCut) {
                _lastCutBeforeCutRating = noteEvent.beforeCutRating;
                _lastCutAfterCutRating = noteEvent.afterCutRating;
                _lastCutIsGood = true;
            }
            _scoringMultisilencer.Enabled = false;
            try {
                _scoreController.HandleNoteWasSpawned(_noteControllerEmulator);
                _scoreController.HandleNoteWasCut(_noteControllerEmulator, _noteControllerEmulator.CutInfo);
                _scoreController.LateUpdate();

                _gameEnergyCounter.HandleNoteWasCut(_noteControllerEmulator, _noteControllerEmulator.CutInfo);
                _comboController.HandleNoteWasCut(_noteControllerEmulator, _noteControllerEmulator.CutInfo);
            } catch (Exception e) {
                Plugin.Log.Debug(e);
            } finally {
                _scoringMultisilencer.Enabled = true;
            }
        }

        private void SimulateNoteWasMissed(NoteEvent noteEvent, IReplayNoteComparator noteComparator) {
            if (!SetupEmulator(noteEvent, noteComparator)) return;
            _scoringMultisilencer.Enabled = false;
            try {
                _scoreController.HandleNoteWasSpawned(_noteControllerEmulator);
                _scoreController.HandleNoteWasMissed(_noteControllerEmulator);
                _scoreController.LateUpdate();

                _gameEnergyCounter.HandleNoteWasMissed(_noteControllerEmulator);
                _comboController.HandleNoteWasMissed(_noteControllerEmulator);
            } catch (Exception e) {
                Plugin.Log.Debug(e);
            } finally {
                _scoringMultisilencer.Enabled = true;
            }
        }

        private static void FinishSaberSwingRatingCounter(SaberSwingRatingCounter? counter, float beforeCutRating, float afterCutRating) {
            if (counter == null) return;
            counter.SetField("_beforeCutRating", Mathf.Clamp01(beforeCutRating));
            counter.SetField("_afterCutRating", Mathf.Clamp01(afterCutRating));
            counter.Finish();
        }

        #endregion

        #region Wall Energy

        private const float WallEnergyDrainPerSecond = 1.3f;

        private WallEvent? _currentWall;
        private float _wallEnterEnergy;
        private float _wallDrainPerSongSecond;
        private float _wallExitTime;

        private void StartWall(LinkedListNode<WallEvent> node) {
            _currentWall = null;
            var wall = node.Value;
            var replayData = _playersManager.PrimaryPlayer.Replay.ReplayData;
            if (!HasValidEnergy(node, replayData)) return;

            var speed = replayData.GameplayModifiers.songSpeedMul * (replayData.PracticeSettings?.songSpeedMul ?? 1f);
            _currentWall = wall;
            _wallEnterEnergy = _gameEnergyCounter.energy;
            _wallDrainPerSongSecond = WallEnergyDrainPerSecond / speed;
            //replays have no exit time, so it is restored from the lost energy. Batteries drain in a few frames
            var lostEnergy = _gameEnergyCounter.energyType is GameplayModifiers.EnergyType.Battery ? 0f : _wallEnterEnergy - wall.energy;
            _wallExitTime = wall.time + Mathf.Max(0f, lostEnergy) / _wallDrainPerSongSecond;
        }

        private void FinishWall(float time) {
            if (_currentWall is not { } wall || time < _wallExitTime) return;
            _currentWall = null;
            //during the playback energy is drained by the game itself
            if (_beatmapEventsProcessor.QueueIsBeingAdjusted) SetEnergy(wall.energy);
        }

        private void SetEnergy(float energy) {
            if (_gameEnergyCounter.energyType is GameplayModifiers.EnergyType.Battery) {
                for (var i = _gameEnergyCounter.batteryLives; i > 0 && _gameEnergyCounter.energy - energy > 0.01f; i--) {
                    _gameEnergyCounter.ProcessEnergyChange(-1f);
                }
            } else {
                _gameEnergyCounter.ProcessEnergyChange(energy - _gameEnergyCounter.energy);
            }
        }

        private static bool HasValidEnergy(LinkedListNode<WallEvent> node, IReplayData replayData) {
            if (node.Value.energy > 0f) return true;
            //zero is also written when the energy is unknown, so make sure that the player could have died there
            var couldDie = replayData.FinishType is ReplayFinishType.Failed || replayData.GameplayModifiers.noFailOn0Energy;
            return couldDie && !(node.Next?.Value.energy > 0f);
        }

        #endregion

        #region Callbacks

        private void HandleNoteBeatmapEventDequeued(LinkedListNode<NoteEvent> noteEventNode, IReplayNoteComparator noteComparator) {
            FinishWall(noteEventNode.Value.CutTime);
            _lastNoteEvent = noteEventNode;
            var noteEvent = noteEventNode.Value;
            switch (noteEvent.eventType) {
                case NoteEvent.NoteEventType.GoodCut:
                    SimulateNoteWasCut(noteEvent, noteComparator, true);
                    break;
                case NoteEvent.NoteEventType.BadCut:
                case NoteEvent.NoteEventType.BombCut:
                    SimulateNoteWasCut(noteEvent, noteComparator, false);
                    break;
                case NoteEvent.NoteEventType.Miss:
                    SimulateNoteWasMissed(noteEvent, noteComparator);
                    break;
            }
            if (!_beatmapEventsProcessor.QueueIsBeingAdjusted) return;
            CountersPlusInterop.HandleMissedCounterNoteWasCut(_noteControllerEmulator.CutInfo);
        }

        private void HandleWallBeatmapEventDequeued(LinkedListNode<WallEvent> wallEventNode) {
            FinishWall(wallEventNode.Value.time);
            StartWall(wallEventNode);
            _scoringMultisilencer.Enabled = false;
            _scoreController.HandlePlayerHeadDidEnterObstacles();
            _comboController.HandlePlayerHeadDidEnterObstacles();
            _scoringMultisilencer.Enabled = true;
        }

        private void HandleQueueAdjustStarted() {
            _lastEventIndex = 0;
            //despawned walls never leave this list, so the game would keep draining energy
            _headAndObstacleInteraction._intersectingObstacles.Clear();
            if (!_beatmapEventsProcessor.CurrentEventHasTimeMismatch) return;

            _currentWall = null;
            _scoreController.SetField("_modifiedScore", 0);
            _scoreController.SetField("_multipliedScore", 0);
            _scoreController.SetField("_immediateMaxPossibleMultipliedScore", 0);
            _scoreController.SetField("_immediateMaxPossibleModifiedScore", 0);
            _scoreController.SetField("_prevMultiplierFromModifiers", 0f);
            _scoreController.GetField<ScoreMultiplierCounter, ScoreController>("_maxScoreMultiplierCounter").Reset();
            _scoreController.GetField<ScoreMultiplierCounter, ScoreController>("_scoreMultiplierCounter").Reset();
            _scoreController.GetField<List<float>, ScoreController>("_sortedNoteTimesWithoutScoringElements").Clear();
            _scoreController.GetField<List<ScoringElement>, ScoreController>("_sortedScoringElementsWithoutMultiplier").Clear();
            _scoreController.GetField<List<ScoringElement>, ScoreController>("_scoringElementsWithMultiplier").Clear();
            _scoreController.GetField<List<ScoringElement>, ScoreController>("_scoringElementsToRemove").Clear();

            _gameEnergyCounter.SetField("_batteryLives", _gameEnergyCounter._initData.instaFail ? 1 : 4);
            _gameEnergyCounter.SetField("_didReach0Energy", false);
            _gameEnergyCounter.SetField("_nextFrameEnergyChange", 0f);
            _gameEnergyCounter.SetProperty("energy", _gameEnergyCounter.energyType != GameplayModifiers.EnergyType.Battery ? 0.5f : 1f);
            _gameEnergyCounter.ProcessEnergyChange(0f);

            _comboController.SetField("_combo", 0);
            _comboController.SetField("_maxCombo", 0);

            CountersPlusInterop.ResetMissedCounter();
        }

        private void HandleQueueAdjustFinished() {
            var time = _beatmapTimeController.SongTime;
            if (_currentWall is not { } wall) return;
            if (time >= _wallExitTime) {
                _currentWall = null;
                SetEnergy(wall.energy);
                return;
            }
            //stopped inside of the wall, the game drains the rest
            var energy = _wallEnterEnergy - (time - wall.time) * _wallDrainPerSongSecond;
            if (energy < _gameEnergyCounter.energy) SetEnergy(energy);
        }

        #endregion

        #region Harmony

        private static readonly IReadOnlyList<MethodInfo> silencedMethods = new[] {
            // <------ ScoreController -------------
            typeof(ScoreController).GetMethod(nameof(ScoreController.LateUpdate), ReflectionUtils.DefaultFlags),
            typeof(ScoreController).GetMethod(nameof(ScoreController.HandleNoteWasSpawned), ReflectionUtils.DefaultFlags),
            typeof(ScoreController).GetMethod(nameof(ScoreController.HandleNoteWasCut), ReflectionUtils.DefaultFlags),
            typeof(ScoreController).GetMethod(nameof(ScoreController.HandleNoteWasMissed), ReflectionUtils.DefaultFlags),
            typeof(ScoreController).GetMethod(nameof(ScoreController.HandlePlayerHeadDidEnterObstacles), ReflectionUtils.DefaultFlags),
            // <------ GameEnergyCounter -----------
            typeof(GameEnergyCounter).GetMethod(nameof(GameEnergyCounter.HandleNoteWasCut), ReflectionUtils.DefaultFlags),
            typeof(GameEnergyCounter).GetMethod(nameof(GameEnergyCounter.HandleNoteWasMissed), ReflectionUtils.DefaultFlags),
            // <------ ComboController -------------
            typeof(ComboController).GetMethod(nameof(ComboController.HandleNoteWasCut), ReflectionUtils.DefaultFlags),
            typeof(ComboController).GetMethod(nameof(ComboController.HandleNoteWasMissed), ReflectionUtils.DefaultFlags),
            typeof(ComboController).GetMethod(nameof(ComboController.HandlePlayerHeadDidEnterObstacles), ReflectionUtils.DefaultFlags),
        };

        private static readonly HarmonyPatchDescriptor finishSwingRatingCounterPatchDescriptor = new(
            typeof(GoodCutScoringElement).GetMethod(
                nameof(GoodCutScoringElement.Init),
                ReflectionUtils.DefaultFlags
            )!,
            postfix:
            typeof(ReplayerScoreProcessor).GetMethod(
                nameof(GoodCutScoringInitPostfix),
                BindingFlags.NonPublic | BindingFlags.Static
            )
        );

        private static readonly HarmonyPatchDescriptor noteWasCutEnergyCounterPatchDescriptor = new(
            typeof(GameEnergyCounter).GetMethod(
                nameof(GameEnergyCounter.HandleNoteWasCut),
                ReflectionUtils.DefaultFlags
            )!,
            postfix:
            typeof(ReplayerScoreProcessor).GetMethod(
                nameof(NoteWasProcessedPostfix),
                ReflectionUtils.StaticFlags
            )
        );

        private static readonly HarmonyPatchDescriptor noteWasMissedEnergyCounterPatchDescriptor = new(
            typeof(GameEnergyCounter).GetMethod(
                nameof(GameEnergyCounter.HandleNoteWasMissed),
                ReflectionUtils.DefaultFlags
            )!,
            postfix:
            typeof(ReplayerScoreProcessor).GetMethod(
                nameof(NoteWasProcessedPostfix),
                ReflectionUtils.StaticFlags
            )
        );

        private readonly HarmonyAutoPatch _finishSwingRatingCounterPatch = new(finishSwingRatingCounterPatchDescriptor);
        private readonly HarmonyAutoPatch _noteWasCutEnergyCounterPatch = new(noteWasCutEnergyCounterPatchDescriptor);
        private readonly HarmonyAutoPatch _noteWasMissedEnergyCounterPatch = new(noteWasMissedEnergyCounterPatchDescriptor);
        private readonly HarmonyMultisilencer _scoringMultisilencer = new(silencedMethods);

        private static void GoodCutScoringInitPostfix(GoodCutScoringElement __instance) {
            if (!_lastCutIsGood) return;

            var buffer = (CutScoreBuffer)__instance.cutScoreBuffer;
            var swingCounter = buffer.GetField<SaberSwingRatingCounter, CutScoreBuffer>("_saberSwingRatingCounter");

            FinishSaberSwingRatingCounter(swingCounter, _lastCutBeforeCutRating, _lastCutAfterCutRating);
            _lastCutIsGood = false;
        }

        private static void NoteWasProcessedPostfix(GameEnergyCounter __instance) {
            if (_lastNoteEvent == null) return;
            var currentTime = _lastNoteEvent.Value.eventTime;
            var nextTime = _lastNoteEvent.Next?.Value.eventTime ?? 0;
            //if does not have more notes on this frame updating the energy
            if (Mathf.Abs(currentTime - nextTime) > 1e-6) {
                __instance.ProcessEnergyChange(__instance._nextFrameEnergyChange);
                __instance._nextFrameEnergyChange = 0f;
            }
        }

        #endregion
    }
}
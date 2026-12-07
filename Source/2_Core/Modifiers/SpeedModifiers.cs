using ModifiersCore;
using System.Collections.Generic;
using UnityEngine;

namespace BeatLeader {
    public static class SpeedModifiers {
        public static CustomModifier BFS = new CustomModifier(
            "BFS",
            "Better Faster Song",
            "Increases song speed by 20%, note speed by 10%",
            BundleLoader.BFSIcon,
            Color.blue,
            Color.yellow,
            0.1f,
            new string[] { ModifierCategories.Speed },
            new string[] { ModifierCategories.Speed }
        );

        public static CustomModifier BSF = new CustomModifier(
            "BSF",
            "Better Super Fast Song",
            "Increases song speed by 50%, note speed by 25%",
            BundleLoader.BSFIcon,
            Color.blue,
            Color.yellow,
            0.2f,
            new string[] { ModifierCategories.Speed },
            new string[] { ModifierCategories.Speed }
        );

        public static float SongSpeed() {
            if (ModifiersManager.GetModifierState(BFS.Id)) {
                return 1.2f;
            } else if (ModifiersManager.GetModifierState(BSF.Id)) {
                return 1.5f;
            }
            return 1f;
        }

        // Notes only get half of the song speed-up
        public static float NoteSpeed() {
            return 1 + (SongSpeed() - 1) / 2;
        }

        // We want to compensate the speed of the AudioTimeSyncController by doing the opposite with the NJS,
        // so notes get only half of the speed-up: njs * NoteSpeed() / SongSpeed()
        // Public so other mods (JDFixer) can recover the map NJS and scale their jump distance
        public static float NoteJumpSpeedMultiplier() {
            var setupData = BS_Utils.Plugin.LevelData?.GameplayCoreSceneSetupData;
            // Practice speed replaces the modifier one in GameplayCoreInstaller, so there is nothing to compensate
            if (setupData == null || setupData.practiceSettings != null) return 1f;

            return NoteSpeed() / SongSpeed();
        }
    }
}
namespace BeatLeader.Utils {
    internal static class VRPlatformHelperExtensions {
        public static bool IsOpenXR(this IVRPlatformHelper helper) {
            return helper is UnityXRHelper;
        }
    }
}

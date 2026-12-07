using BeatLeader.Utils;
using System;
using System.Linq;
using System.Reflection;

namespace BeatLeader.Interop {
    internal static class PlaylistsLibInterop {
        private static Assembly? GetAssembly() {
            var assembly = AppDomain.CurrentDomain.GetAssemblies().SingleOrDefault(assembly => assembly.GetName().Name == "BeatSaberPlaylistsLib");
            if (assembly == null) {
                Plugin.Log.Debug("BeatSaberPlaylistsLib is not loaded, skipping playlist interop");
            }
            return assembly;
        }

        #region TryRefreshSongs

        public static bool TryRefreshPlaylists(bool fullRefresh) {
            try {
                var assembly = GetAssembly();
                if (assembly == null) return false;
                var playlistManagerType = assembly.GetType("BeatSaberPlaylistsLib.PlaylistManager");
                var defaultManagerField = playlistManagerType.GetProperty("DefaultManager", BindingFlags.Static | BindingFlags.Public);
                var refreshMethodInfo = playlistManagerType.GetMethod("RefreshPlaylists", BindingFlags.Instance | BindingFlags.Public);

                var manager = defaultManagerField!.GetValue(null);
                refreshMethodInfo!.Invoke(manager, new object[] {fullRefresh});
                return true;
            } catch (Exception e) {
                Plugin.Log.Debug($"RefreshPlaylists failed: {e}");
                return false;
            }
        }

        #endregion

        #region TryRefreshSongs

        public static BeatmapLevelPack? TryFindPlaylist(string filename) {
            try {
                var assembly = GetAssembly();
                if (assembly == null) return null;
                var playlistManagerType = assembly.GetType("BeatSaberPlaylistsLib.PlaylistManager");
                
                var defaultManagerField = playlistManagerType.GetProperty("DefaultManager", BindingFlags.Static | BindingFlags.Public);
                
                var getAllMethodInfo = playlistManagerType.GetMethod("GetAllPlaylists", 
                    ReflectionUtils.DefaultFlags, Array.Empty<Type>());

                var manager = defaultManagerField!.GetValue(null);
                var playlists = (object[])getAllMethodInfo!.Invoke(manager, Array.Empty<object>());

                var playlistType = assembly!.GetType("BeatSaberPlaylistsLib.Types.Playlist");
                var filenameField = playlistType.GetProperty("Filename", BindingFlags.Instance | BindingFlags.Public);

                var playlistWrapper = playlists.FirstOrDefault(p => (string)filenameField!.GetValue(p) == filename);
                if (playlistWrapper == null) {
                    return null;
                }

                var levelPackField = playlistType.GetProperty("PlaylistLevelPack", BindingFlags.Instance | BindingFlags.Public);

                return (BeatmapLevelPack)levelPackField.GetValue(playlistWrapper);
            } catch (Exception e) {
                Plugin.Log.Debug($"TryFindPlaylist failed: {e}");
                return null;
            }
        }

        #endregion
    }
}
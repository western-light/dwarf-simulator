// Compiled into com.playeveryware.eos.core via the adjacent asmref.
// Keep the Linux editor's SDK loaded, but release its per-play-session platform.
// The upstream EOS_CAN_SHUTDOWN guard excludes Linux from OnApplicationShutdown.
#if UNITY_EDITOR_LINUX && !EOS_DISABLE
using UnityEditor;
using UnityEngine;

namespace PlayEveryWare.EpicOnlineServices
{
    public partial class EOSManager
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void RegisterLinuxPlatformCleanup()
        {
            Application.quitting -= ReleaseLinuxPlayPlatform;
            Application.quitting += ReleaseLinuxPlayPlatform;
            AssemblyReloadEvents.beforeAssemblyReload -= ReleaseLinuxReloadPlatform;
            AssemblyReloadEvents.beforeAssemblyReload += ReleaseLinuxReloadPlatform;
        }

        private static void ReleaseLinuxPlayPlatform()
        {
            // Do not instantiate an EOSManager while the editor is exiting.
            if (s_EOSManagerInstance == null) return;
            Instance.ReleaseLinuxPlatformForProject(false);
        }

        private static void ReleaseLinuxReloadPlatform()
        {
            if (s_EOSManagerInstance == null) return;
            Instance.ReleaseLinuxPlatformForProject(true);
        }

        public partial class EOSSingleton
        {
            private bool _projectPlatformReleased;
            internal void ReleaseLinuxPlatformForProject(bool notifyShutdown)
            {
                if (_projectPlatformReleased || GetEOSPlatformInterface() == null) return;
                _projectPlatformReleased = true;
                // At normal quit EOSManager has already notified its shutdown listeners.
                // Script reload has no upstream quit event, so notify them here.
                if (notifyShutdown) OnShutdown();
                // Dispose callbacks while their native platform still exists. Setting them to
                // null also lets a new platform install fresh handlers without domain reload.
                s_notifyLoginStatusChangedCallbackHandle?.Dispose();
                s_notifyConnectLoginStatusChangedCallbackHandle?.Dispose();
                s_notifyConnectAuthExpirationCallbackHandle?.Dispose();
                s_notifyLoginStatusChangedCallbackHandle = null;
                s_notifyConnectLoginStatusChangedCallbackHandle = null;
                s_notifyConnectAuthExpirationCallbackHandle = null;
                SetLocalProductUserId(null);
                SetLocalUserId(null);
                loggedInAccountIDs.Clear();
                // On Linux s_eosUnloadSDKOnShutdown is false: this releases the platform,
                // not EOS_Shutdown or the shared library (which cannot be reinitialized).
                OnApplicationShutdown();
                _projectPlatformReleased = false;
            }
        }
    }
}
#endif

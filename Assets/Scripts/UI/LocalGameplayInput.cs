using UnityEngine;

namespace DwarfSimulator.UI
{
    public static class LocalGameplayInput
    {
        private static bool _paused;

        public static bool Blocked => _paused || GameLoadingScreen.Current;
        public static void SetPaused(bool paused) => _paused = paused;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => _paused = false;
    }
}

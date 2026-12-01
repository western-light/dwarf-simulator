using UnityEngine;

namespace DwarfSimulator.UI
{
    public static class LocalGameplayInput
    {
        private static bool _paused;
        private static bool _cinematic;

        public static bool Blocked => _paused || _cinematic || GameLoadingScreen.Current;
        public static bool Cinematic => _cinematic;
        public static void SetPaused(bool paused) => _paused = paused;
        public static void SetCinematic(bool cinematic) => _cinematic = cinematic;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            _paused = false;
            _cinematic = false;
        }
    }
}

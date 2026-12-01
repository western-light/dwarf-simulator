using System;
using UnityEngine;

namespace DwarfSimulator.Audio
{
    public enum AudioBus { Music, Effects, Ambience }

    public static class AudioPreferences
    {
        private const string Prefix = "GnomeStory.Settings.";
        public static event Action Changed;
        public static float MusicVolume => PlayerPrefs.GetFloat(Prefix + "MusicVolume", 0.65f);
        public static float EffectsVolume => PlayerPrefs.GetFloat(Prefix + "EffectsVolume", 0.85f);
        public static float AmbienceVolume => PlayerPrefs.GetFloat(Prefix + "AmbienceVolume", 0.6f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Changed = null;

        public static float Volume(AudioBus bus) => bus switch
        {
            AudioBus.Music => MusicVolume,
            AudioBus.Ambience => AmbienceVolume,
            _ => EffectsVolume
        };

        public static void SetMusicVolume(float value) => Set("MusicVolume", value);
        public static void SetEffectsVolume(float value) => Set("EffectsVolume", value);
        public static void SetAmbienceVolume(float value) => Set("AmbienceVolume", value);

        private static void Set(string key, float value)
        {
            PlayerPrefs.SetFloat(Prefix + key, Mathf.Clamp01(value));
            Changed?.Invoke();
        }
    }
}

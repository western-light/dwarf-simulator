using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DwarfSimulator.UI
{
    public static class GamePreferences
    {
        private const string Prefix = "GnomeStory.Settings.";
        public static event Action VoiceChanged;

        public static float MasterVolume => PlayerPrefs.GetFloat(Prefix + "Master", 1f);
        public static float VoiceVolume => PlayerPrefs.GetFloat(Prefix + "VoiceVolume", 0.85f);
        public static bool MicrophoneEnabled => PlayerPrefs.GetInt(Prefix + "Microphone", 1) != 0;
        public static bool PushToTalk => PlayerPrefs.GetInt(Prefix + "PushToTalk", 0) != 0;
        public static bool AutomaticMicrophoneLevel => PlayerPrefs.GetInt(Prefix + "AutomaticMicrophoneLevel", 1) != 0;
        public static string Microphone => PlayerPrefs.GetString(Prefix + "Device", "");
        public static float VoiceDetectionThresholdDb => Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "VoiceDetectionThresholdDb", -46f), -80f, 0f);
        public static int Quality => PlayerPrefs.GetInt(Prefix + "Quality", QualitySettings.GetQualityLevel());
        public static bool VSync => PlayerPrefs.GetInt(Prefix + "VSync", QualitySettings.vSyncCount > 0 ? 1 : 0) != 0;
        public static int FrameLimit => PlayerPrefs.GetInt(Prefix + "FPS", 60);
        public static FullScreenMode DisplayMode => (FullScreenMode)PlayerPrefs.GetInt(Prefix + "DisplayMode", (int)Screen.fullScreenMode);
        public static int Width => PlayerPrefs.GetInt(Prefix + "Width", Screen.width);
        public static int Height => PlayerPrefs.GetInt(Prefix + "Height", Screen.height);
        public static InputActionMap Gameplay => InputSystem.actions?.FindActionMap("Player");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetEvents() => VoiceChanged = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Load()
        {
            AudioListener.volume = MasterVolume;
            ApplyGraphics();
            if (PlayerPrefs.HasKey(Prefix + "Bindings"))
            {
                try { Gameplay?.LoadBindingOverridesFromJson(PlayerPrefs.GetString(Prefix + "Bindings")); }
                catch (ArgumentException exception) { Debug.LogWarning(exception.Message); }
            }
        }

        public static void SetMasterVolume(float value)
        {
            AudioListener.volume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(Prefix + "Master", AudioListener.volume);
        }

        public static void SetVoiceVolume(float value)
        {
            PlayerPrefs.SetFloat(Prefix + "VoiceVolume", Mathf.Clamp01(value));
            VoiceChanged?.Invoke();
        }

        public static void SetVoiceDetectionThresholdDb(float value)
        {
            PlayerPrefs.SetFloat(Prefix + "VoiceDetectionThresholdDb", Mathf.Clamp(value, -80f, 0f));
            VoiceChanged?.Invoke();
        }

        public static void SetMicrophoneEnabled(bool value)
        {
            PlayerPrefs.SetInt(Prefix + "Microphone", value ? 1 : 0);
            PlayerPrefs.Save();
            VoiceChanged?.Invoke();
        }

        public static void SetPushToTalk(bool value)
        {
            PlayerPrefs.SetInt(Prefix + "PushToTalk", value ? 1 : 0);
            VoiceChanged?.Invoke();
        }

        public static void SetAutomaticMicrophoneLevel(bool value)
        {
            PlayerPrefs.SetInt(Prefix + "AutomaticMicrophoneLevel", value ? 1 : 0);
            VoiceChanged?.Invoke();
        }

        public static void SetMicrophone(string value)
        {
            PlayerPrefs.SetString(Prefix + "Device", value);
            VoiceChanged?.Invoke();
        }

        public static void SetGraphics(int quality, bool vsync, int fps, FullScreenMode mode, int width, int height)
        {
            PlayerPrefs.SetInt(Prefix + "Quality", quality);
            PlayerPrefs.SetInt(Prefix + "VSync", vsync ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "FPS", fps);
            PlayerPrefs.SetInt(Prefix + "DisplayMode", (int)mode);
            PlayerPrefs.SetInt(Prefix + "Width", width);
            PlayerPrefs.SetInt(Prefix + "Height", height);
            ApplyGraphics();
            PlayerPrefs.Save();
        }

        private static void ApplyGraphics()
        {
            int quality = Mathf.Clamp(Quality, 0, QualitySettings.names.Length - 1);
            if (QualitySettings.GetQualityLevel() != quality)
                QualitySettings.SetQualityLevel(quality, true);
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            Application.targetFrameRate = FrameLimit;
            if (PlayerPrefs.HasKey(Prefix + "Width") && (Width != Screen.width || Height != Screen.height ||
                DisplayMode != Screen.fullScreenMode))
                Screen.SetResolution(Width, Height, DisplayMode);
        }

        public static void SaveBindings()
        {
            if (Gameplay != null)
                PlayerPrefs.SetString(Prefix + "Bindings", Gameplay.SaveBindingOverridesAsJson());
            PlayerPrefs.Save();
        }
    }
}

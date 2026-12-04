using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DwarfSimulator.UI
{
    public static class GamePreferences
    {
        private const string Prefix = "GnomeStory.Settings.";
        public static event Action VoiceChanged;
        /// <summary>Raised when a setting that changes what the world draws (view distance, vegetation…) is applied.</summary>
        public static event Action GraphicsChanged;

        /// <summary>0 = short, 1 = medium, 2 = far, 3 = very far.</summary>
        public static int ViewDistance => PlayerPrefs.GetInt(Prefix + "ViewDistance", DefaultTier(2));
        /// <summary>0 = sparse, 1 = normal, 2 = lush.</summary>
        public static int Vegetation => PlayerPrefs.GetInt(Prefix + "Vegetation", DefaultTier(2));
        /// <summary>0 = off, 1 = low, 2 = medium, 3 = high.</summary>
        public static int Shadows => PlayerPrefs.GetInt(Prefix + "Shadows", DefaultTier(2));
        /// <summary>Internal resolution, 0.5 – 1.</summary>
        public static float RenderScale => Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "RenderScale", 1f), .5f, 1f);
        public static bool AmbientOcclusion => PlayerPrefs.GetInt(Prefix + "AmbientOcclusion", DefaultTier(1) > 0 ? 1 : 0) != 0;

        // Small configurations (integrated GPU, little memory) start on lighter settings.
        private static int DefaultTier(int normal)
        {
            bool weak = SystemInfo.graphicsMemorySize < 2500 || SystemInfo.systemMemorySize < 7000 ||
                SystemInfo.graphicsDeviceType == GraphicsDeviceType.OpenGLES3;
            return weak ? Mathf.Max(0, normal - 1) : normal;
        }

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
        private static void ResetEvents()
        {
            VoiceChanged = null;
            GraphicsChanged = null;
            _pipelines.Clear();
        }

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

        public static void SetWorldGraphics(int viewDistance, int vegetation, int shadows, float renderScale, bool ambientOcclusion)
        {
            PlayerPrefs.SetInt(Prefix + "ViewDistance", viewDistance);
            PlayerPrefs.SetInt(Prefix + "Vegetation", vegetation);
            PlayerPrefs.SetInt(Prefix + "Shadows", shadows);
            PlayerPrefs.SetFloat(Prefix + "RenderScale", Mathf.Clamp(renderScale, .5f, 1f));
            PlayerPrefs.SetInt(Prefix + "AmbientOcclusion", ambientOcclusion ? 1 : 0);
            ApplyGraphics();
            PlayerPrefs.Save();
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
            ApplyPipeline(quality);
            GraphicsChanged?.Invoke();
        }

        private static readonly System.Collections.Generic.Dictionary<RenderPipelineAsset, UniversalRenderPipelineAsset> _pipelines = new();
        private static readonly float[] ShadowDistances = { 0f, 45f, 80f, 130f };

        // The project's URP assets are never edited: each quality level gets a runtime copy tuned by the settings.
        private static void ApplyPipeline(int quality)
        {
            var source = QualitySettings.GetRenderPipelineAssetAt(quality) ?? GraphicsSettings.defaultRenderPipeline;
            if (source is not UniversalRenderPipelineAsset universal) return;
            if (!_pipelines.TryGetValue(source, out var copy) || !copy)
            {
                copy = UnityEngine.Object.Instantiate(universal);
                copy.name = universal.name + " (settings)";
                copy.hideFlags = HideFlags.DontSave;
                _pipelines[source] = copy;
            }
            int shadows = Mathf.Clamp(Shadows, 0, ShadowDistances.Length - 1);
            copy.renderScale = RenderScale;
            copy.shadowDistance = shadows == 0 ? 0f : Mathf.Min(universal.shadowDistance, ShadowDistances[shadows]);
            copy.shadowCascadeCount = shadows >= 3 ? Mathf.Max(1, universal.shadowCascadeCount) : 1;
            copy.upscalingFilter = RenderScale < .99f ? UpscalingFilterSelection.FSR : universal.upscalingFilter;
            QualitySettings.renderPipeline = copy;
#if !UNITY_EDITOR
            // Renderer features live on shared renderer data; only builds toggle them so editor assets stay untouched.
            foreach (var feature in Resources.FindObjectsOfTypeAll<ScriptableRendererFeature>())
                if (feature.name.Contains("AmbientOcclusion"))
                    feature.SetActive(AmbientOcclusion);
#endif
        }

        public static void SaveBindings()
        {
            if (Gameplay != null)
                PlayerPrefs.SetString(Prefix + "Bindings", Gameplay.SaveBindingOverridesAsJson());
            PlayerPrefs.Save();
        }
    }
}

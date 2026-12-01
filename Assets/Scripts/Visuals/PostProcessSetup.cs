using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DwarfSimulator.Visuals
{
    [DisallowMultipleComponent]
    public sealed class PostProcessSetup : MonoBehaviour
    {
        private const float CameraRefreshInterval = 0.5f;

        private static readonly Camera[] CameraBuffer = new Camera[16];

        private VolumeProfile _profile;
        private float _nextRefresh;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (FindAnyObjectByType<PostProcessSetup>() != null)
                return;
            var root = new GameObject("Post Process");
            DontDestroyOnLoad(root);
            root.AddComponent<PostProcessSetup>();
        }

        private void Awake()
        {
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "Runtime Post Process";

            var tonemapping = _profile.Add<Tonemapping>(true);
            tonemapping.mode.Override(TonemappingMode.Neutral);

#if !UNITY_WEBGL || UNITY_EDITOR
            var bloom = _profile.Add<Bloom>(true);
            bloom.threshold.Override(0.9f);
            bloom.intensity.Override(0.4f);
            bloom.scatter.Override(0.65f);
#endif

            var colors = _profile.Add<ColorAdjustments>(true);
            colors.postExposure.Override(0.1f);
            colors.contrast.Override(12f);
            colors.saturation.Override(30f);

            var shadows = _profile.Add<ShadowsMidtonesHighlights>(true);
            shadows.shadows.Override(new Vector4(0.9f, 0.92f, 1.08f, 0.12f));

            var vignette = _profile.Add<Vignette>(true);
            vignette.intensity.Override(0.18f);
            vignette.smoothness.Override(0.45f);

            var volume = gameObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10f;
            volume.weight = 1f;
            volume.sharedProfile = _profile;
        }

        private void OnDestroy()
        {
            if (_profile != null)
                Destroy(_profile);
        }

        private void Update()
        {
            if (Time.unscaledTime < _nextRefresh)
                return;
            _nextRefresh = Time.unscaledTime + CameraRefreshInterval;
            int count = Camera.GetAllCameras(CameraBuffer);
            for (int i = 0; i < count; i++)
            {
                Camera camera = CameraBuffer[i];
                if (camera == null || camera.cameraType != CameraType.Game || camera.targetTexture != null)
                    continue;
                var data = camera.GetUniversalAdditionalCameraData();
                if (!data.renderPostProcessing)
                    data.renderPostProcessing = true;
            }
        }
    }
}

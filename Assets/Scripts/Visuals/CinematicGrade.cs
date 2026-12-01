using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DwarfSimulator.Visuals
{
    public sealed class CinematicGrade : MonoBehaviour
    {
        private VolumeProfile _profile;
        private Volume _volume;
        private ChromaticAberration _aberration;
        private Bloom _bloom;
        private Vignette _vignette;
        private ColorAdjustments _colors;

        public static CinematicGrade Begin(float bloom = 1.3f, float vignette = 0.34f)
        {
            var grade = new GameObject("Cinematic Grade").AddComponent<CinematicGrade>();
            grade.Build(bloom, vignette);
            return grade;
        }

        private void Build(float bloomIntensity, float vignetteIntensity)
        {
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "Cinematic Grade";

            _bloom = _profile.Add<Bloom>(true);
            _bloom.threshold.Override(0.8f);
            _bloom.intensity.Override(bloomIntensity);
            _bloom.scatter.Override(0.72f);

            _colors = _profile.Add<ColorAdjustments>(true);
            _colors.postExposure.Override(0.25f);
            _colors.contrast.Override(10f);
            _colors.saturation.Override(16f);

            _vignette = _profile.Add<Vignette>(true);
            _vignette.intensity.Override(vignetteIntensity);
            _vignette.smoothness.Override(0.6f);

            _aberration = _profile.Add<ChromaticAberration>(true);
            _aberration.intensity.Override(0f);

            _volume = gameObject.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = 30f;
            _volume.weight = 0f;
            _volume.sharedProfile = _profile;
        }

        public void SetWeight(float weight)
        {
            if (_volume)
                _volume.weight = Mathf.Clamp01(weight);
        }

        public void SetAberration(float intensity)
        {
            if (_aberration != null)
                _aberration.intensity.value = Mathf.Clamp01(intensity);
        }

        public void SetExposure(float exposure)
        {
            if (_colors != null)
                _colors.postExposure.value = exposure;
        }

        public void SetBloom(float intensity)
        {
            if (_bloom != null)
                _bloom.intensity.value = Mathf.Max(0f, intensity);
        }

        private void OnDestroy()
        {
            if (_profile)
                Destroy(_profile);
        }
    }
}

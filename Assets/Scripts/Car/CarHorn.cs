using System.Collections.Generic;
using DwarfSimulator.Audio;
using UnityEngine;

namespace DwarfSimulator.Car
{
    [DisallowMultipleComponent]
    public sealed class CarHorn : MonoBehaviour
    {
        private const int SampleRate = 44100;
        private const float Gain = 0.45f;
        private const float FadeSeconds = 0.06f;

        private static readonly List<CarHorn> Registry = new List<CarHorn>();
        private static AudioClip _clip;

        private AudioSource _source;
        private bool _on;
        private float _level;

        public bool Sounding => _on;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Registry.Clear();
            _clip = null;
        }

        public static bool IsSoundingNear(Vector3 position, float radius)
        {
            float squared = radius * radius;
            foreach (CarHorn horn in Registry)
                if (horn != null && horn._on && (horn.transform.position - position).sqrMagnitude <= squared)
                    return true;
            return false;
        }

        private void OnEnable() => Registry.Add(this);

        private void OnDisable()
        {
            Registry.Remove(this);
            _on = false;
            _level = 0f;
            if (_source != null)
                _source.Stop();
        }

        public void SetActive(bool on)
        {
            _on = on;
        }

        private void Update()
        {
            float target = _on ? 1f : 0f;
            _level = Mathf.MoveTowards(_level, target, Time.unscaledDeltaTime / FadeSeconds);
            if (Application.isBatchMode)
                return;
            if (_level <= 0.001f)
            {
                if (_source != null && _source.isPlaying)
                    _source.Stop();
                return;
            }
            EnsureSource();
            _source.volume = _level * Gain * AudioPreferences.Volume(AudioBus.Effects);
            if (!_source.isPlaying)
                _source.Play();
        }

        private void EnsureSource()
        {
            if (_source != null)
                return;
            var child = new GameObject("Horn");
            child.transform.SetParent(transform, false);
            _source = child.AddComponent<AudioSource>();
            _source.clip = Clip();
            _source.loop = true;
            _source.playOnAwake = false;
            _source.spatialBlend = 1f;
            _source.rolloffMode = AudioRolloffMode.Linear;
            _source.minDistance = 4f;
            _source.maxDistance = 90f;
            _source.dopplerLevel = 0f;
            _source.priority = 60;
        }

        private static AudioClip Clip()
        {
            if (_clip != null)
                return _clip;
            var samples = new float[SampleRate];
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)SampleRate;
                float low = Mathf.Sin(2f * Mathf.PI * 400f * t) + 0.35f * Mathf.Sin(2f * Mathf.PI * 800f * t);
                float high = Mathf.Sin(2f * Mathf.PI * 500f * t) + 0.35f * Mathf.Sin(2f * Mathf.PI * 1000f * t);
                samples[i] = (float)System.Math.Tanh((low + high) * 0.9f) * 0.8f;
            }
            _clip = AudioClip.Create("Car horn", samples.Length, 1, SampleRate, false);
            _clip.SetData(samples, 0);
            return _clip;
        }
    }
}

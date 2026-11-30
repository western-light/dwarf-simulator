using UnityEngine;

namespace DwarfSimulator.Audio
{
    [RequireComponent(typeof(AudioSource))]
    public sealed class AudioCategoryVolume : MonoBehaviour
    {
        [SerializeField] private AudioBus bus = AudioBus.Effects;
        private AudioSource _source;
        private float _gain;

        private void Awake()
        {
            _source = GetComponent<AudioSource>();
            _gain = _source.volume;
        }

        private void OnEnable()
        {
            AudioPreferences.Changed += Refresh;
            Refresh();
        }

        private void OnDisable() => AudioPreferences.Changed -= Refresh;
        private void Refresh() => _source.volume = _gain * AudioPreferences.Volume(bus);
    }
}

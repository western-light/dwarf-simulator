using UnityEngine;

namespace DwarfSimulator.Lobby
{
    // Slow bobbing and turning for clouds and floating islands.
    internal sealed class JourneyDrift : MonoBehaviour
    {
        private Vector3 _home;
        private float _amplitude, _period, _yawSpeed, _phase, _sway;

        internal void Configure(float amplitude, float period, float yawSpeed, float phase, float sway = 0f)
        {
            _home = transform.localPosition;
            _amplitude = amplitude;
            _period = Mathf.Max(1f, period);
            _yawSpeed = yawSpeed;
            _phase = phase;
            _sway = sway;
        }

        private void Update()
        {
            float wave = Time.time * Mathf.PI * 2f / _period + _phase;
            transform.localPosition = _home + new Vector3(Mathf.Cos(wave * .5f) * _sway, Mathf.Sin(wave) * _amplitude,
                Mathf.Sin(wave * .5f) * _sway);
            if (_yawSpeed != 0f)
                transform.Rotate(0f, _yawSpeed * Time.deltaTime, 0f, Space.World);
        }
    }
}

using System.Collections.Generic;
using PurrNet.Voice;
using UnityEngine;

namespace DwarfSimulator.Player
{
    [DefaultExecutionOrder(1100)]
    public sealed class VoiceMouth : MonoBehaviour
    {
        [SerializeField] private PurrVoicePlayer _voice;
        private readonly List<(SkinnedMeshRenderer Renderer, int Shape, float RestWeight)> _shapes = new();
        private float _open;
        private float _nextSearch;

        public void SetSource(PurrVoicePlayer voice) => _voice = voice;

        private void LateUpdate()
        {
            if (_shapes.Count == 0 && Time.unscaledTime >= _nextSearch)
            {
                _nextSearch = Time.unscaledTime + 0.5f;
                foreach (var renderer in GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (!renderer.sharedMesh)
                        continue;
                    int shape = renderer.sharedMesh.GetBlendShapeIndex("Mouth_Open");
                    if (shape >= 0)
                        _shapes.Add((renderer, shape, renderer.GetBlendShapeWeight(shape)));
                }
            }

            float next = _voice && !_voice.muted && _voice.IsSpeaking(0.018f)
                ? Mathf.InverseLerp(0.018f, 0.24f, _voice.peak)
                : 0f;
            _open = Mathf.MoveTowards(_open, next, Time.unscaledDeltaTime * (next > _open ? 15f : 8f));
            foreach (var part in _shapes)
                if (part.Renderer)
                    part.Renderer.SetBlendShapeWeight(part.Shape, _open * 100f);
        }

        private void OnDisable()
        {
            foreach (var part in _shapes)
                if (part.Renderer)
                    part.Renderer.SetBlendShapeWeight(part.Shape, part.RestWeight);
            _open = 0f;
        }
    }
}

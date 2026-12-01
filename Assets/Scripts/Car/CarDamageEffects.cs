using DwarfSimulator.Car.Controller;
using UnityEngine;

namespace DwarfSimulator.Car
{
    [DisallowMultipleComponent]
    public sealed class CarDamageEffects : MonoBehaviour
    {
        private const int TextureSize = 64;
        private const float MaxRate = 60f;

        private static Texture2D _puff;

        private ParticleSystem _smoke;
        private ParticleSystemRenderer _renderer;
        private float _health = 1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _puff = null;

        public void Initialize(CarControllerBase car)
        {
            if (_smoke != null)
                return;
            var child = new GameObject("Damage Smoke");
            child.transform.SetParent(transform, false);
            Vector3 front = CarHeadlights.FrontLocal(car);
            child.transform.localPosition = new Vector3(0f, front.y + 0.15f, front.z - 0.35f);
            child.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

            _smoke = child.AddComponent<ParticleSystem>();
            _smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _smoke.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = -0.05f;
            main.maxParticles = 200;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;

            var emission = _smoke.emission;
            emission.rateOverTime = 0f;

            var shape = _smoke.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 18f;
            shape.radius = 0.2f;

            var size = _smoke.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2.6f));

            var fade = _smoke.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.95f, 0.15f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            _renderer = child.GetComponent<ParticleSystemRenderer>();
            _renderer.renderMode = ParticleSystemRenderMode.Billboard;
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.sharedMaterial = BuildMaterial();
            Apply();
        }

        public void SetHealth(float health)
        {
            _health = Mathf.Clamp01(health);
            Apply();
        }

        private void Apply()
        {
            if (_smoke == null)
                return;
            float smoke = CarDamage.Smoke(_health);
            var emission = _smoke.emission;
            emission.rateOverTime = smoke * MaxRate;
            var main = _smoke.main;
            float shade = Mathf.Lerp(0.7f, 0.18f, smoke);
            main.startColor = new Color(shade, shade, shade, 1f);
            if (smoke > 0f && !_smoke.isPlaying)
                _smoke.Play();
            else if (smoke <= 0f && _smoke.isPlaying)
                _smoke.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        private static Material BuildMaterial()
        {
            Shader shader = Shader.Find("Sprites/Default");
            return new Material(shader) { name = "Damage Smoke", mainTexture = Puff() };
        }

        private static Texture2D Puff()
        {
            if (_puff != null)
                return _puff;
            _puff = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false)
            {
                name = "Smoke puff",
                wrapMode = TextureWrapMode.Clamp
            };
            float half = (TextureSize - 1) * 0.5f;
            var pixels = new Color32[TextureSize * TextureSize];
            for (int y = 0; y < TextureSize; y++)
            {
                for (int x = 0; x < TextureSize; x++)
                {
                    float distance = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half)) / half;
                    float alpha = Mathf.Clamp01(1f - distance);
                    alpha = alpha * alpha * (3f - 2f * alpha);
                    pixels[y * TextureSize + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }
            _puff.SetPixels32(pixels);
            _puff.Apply();
            return _puff;
        }
    }
}

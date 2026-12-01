using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace DwarfSimulator.Player
{
    public sealed class CinematicFireworks : MonoBehaviour
    {
        public enum Style { Peony, Willow, Glitter, Ring, Heart, Double }

                private const int BurstLightCount = 3;

        public static readonly Color[] Palette =
        {
            new(1f, .78f, .35f), new(1f, .28f, .46f), new(.3f, .86f, 1f), new(.4f, 1f, .55f),
            new(.7f, .45f, 1f), new(1f, .52f, .2f), new(1f, .95f, .8f)
        };

        private struct Pending
        {
            public float Time;
            public Style Style;
            public Vector3 Position;
            public Color Color;
            public float Scale;
            public bool Shockwave;
            public bool Echo;
        }

        private static float Gravity => Mathf.Max(1f, Mathf.Abs(Physics.gravity.y));

        public event Action<Vector3, Color, float, Style> Burst;

        private readonly List<Pending> _pending = new();
        private readonly List<Texture2D> _textures = new();
        private readonly List<Material> _materials = new();
        private readonly List<Light> _burstLights = new();
        private readonly float[] _burstLevels = new float[BurstLightCount];
        private ParticleSystem _rocket, _peony, _willow, _glitter, _flare, _rings, _pillar, _dust, _confetti, _fountains, _beams;
        private Transform _viewer;
        private Light _fireLight;
        private Mesh _quad;
        private int _nextLight;
        private bool _retired;
        private Vector3 _origin;

        public Vector3 Origin => _origin;

        public static CinematicFireworks Create(Vector3 origin, Transform followCamera)
        {
            var fireworks = new GameObject("Cinematic Fireworks").AddComponent<CinematicFireworks>();
            fireworks.Build(origin, followCamera);
            return fireworks;
        }

        private void Build(Vector3 origin, Transform followCamera)
        {
            _origin = origin;
            _viewer = followCamera;
            Shader shader = Shader.Find("DwarfSimulator/CinematicSpark") ?? Shader.Find("Sprites/Default");
            Material glow = Additive(shader, GlowTexture(), 1.5f);
            Material spark = Additive(shader, SparkTexture(), 2.6f);
            Material ring = Additive(shader, RingTexture(), 2.4f);
            var confettiMaterial = new Material(Shader.Find("Sprites/Default")) { name = "Confetti" };
            _materials.Add(confettiMaterial);

            _rocket = MakeSystem("Rockets", spark, 96, 1f);
            Trail(_rocket, .55f, 1f, .5f, false);
            _peony = MakeSystem("Peony", spark, 9000, .1f);
            Drag(_peony, 1.55f);
            Fade(_peony, .55f, .35f);
            Trail(_peony, .3f, .45f, .22f, false);
            _willow = MakeSystem("Willow", spark, 6000, .42f);
            Drag(_willow, 1.9f);
            Fade(_willow, .7f, .25f);
            Trail(_willow, 1.1f, .55f, .28f, false);
            _glitter = MakeSystem("Glitter", spark, 7000, .22f);
            Drag(_glitter, 1.2f);
            Twinkle(_glitter);
            _flare = MakeSystem("Flares", glow, 64, 0f);
            Fade(_flare, .05f, .95f);
            Grow(_flare, 1f, 1.7f);
            _rings = MakeSystem("Rings", ring, 12, 0f);
            _rings.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            Fade(_rings, .2f, .8f);
            Grow(_rings, .02f, 1f, 150f);
            BuildPillar(glow);
            BuildFountains(spark);
            BuildBeams(glow);
            _dust = Ambient("Golden dust", spark, followCamera, 1800, new Vector3(80f, 12f, 80f), new Vector3(0f, 8f, 0f));
            BuildConfetti(confettiMaterial, followCamera);

            var fire = new GameObject("Fire flare");
            fire.transform.SetParent(transform, false);
            fire.transform.position = origin + Vector3.up * 1.6f;
            _fireLight = fire.AddComponent<Light>();
            _fireLight.type = LightType.Point;
            _fireLight.color = new Color(1f, .62f, .26f);
            _fireLight.range = 55f;
            _fireLight.intensity = 0f;
            _fireLight.shadows = LightShadows.None;

            for (int i = 0; i < BurstLightCount; i++)
            {
                var host = new GameObject("Burst light " + i);
                host.transform.SetParent(transform, false);
                var light = host.AddComponent<Light>();
                light.type = LightType.Point;
                light.range = 140f;
                light.intensity = 0f;
                light.shadows = LightShadows.None;
                _burstLights.Add(light);
            }
        }

        public float Launch(Style style, Vector3 target, Color color, float scale = 1f)
        {
            float height = Mathf.Max(8f, target.y - _origin.y);
            float apex = Mathf.Sqrt(2f * height / Gravity);
            Vector3 from = new Vector3(target.x * .35f + _origin.x * .65f, _origin.y + 1.2f, target.z * .35f + _origin.z * .65f);
            Vector3 lateral = new Vector3(target.x - from.x, 0f, target.z - from.z) / apex;
            _rocket.Emit(new ParticleSystem.EmitParams
            {
                position = from,
                velocity = new Vector3(lateral.x, Gravity * apex, lateral.z),
                startLifetime = apex,
                startSize = .9f,
                startColor = Color.Lerp(color, Color.white, .5f)
            }, 1);
            _pending.Add(new Pending
            {
                Time = Time.time + apex,
                Style = style,
                Position = new Vector3(target.x, from.y + height, target.z),
                Color = color,
                Scale = scale
            });
            return apex;
        }

        public void Shockwave(float delay = 0f)
        {
            _pending.Add(new Pending { Time = Time.time + delay, Position = _origin + Vector3.up * .5f, Scale = 1f, Shockwave = true });
        }

        public void SetFountains(float rate)
        {
            var emission = _fountains.emission;
            emission.rateOverTime = rate;
        }

        public void SetBurstSpeed(float speed)
        {
            foreach (var system in new[] { _peony, _willow, _glitter, _flare, _fountains })
            {
                var main = system.main;
                main.simulationSpeed = speed;
            }
        }

        public void Beam(Vector3 direction, float lifetime, Color color, float width)
        {
            _beams.Emit(new ParticleSystem.EmitParams
            {
                position = _origin + direction.normalized * 110f,
                velocity = direction.normalized,
                startLifetime = lifetime,
                startSize = width,
                startColor = color
            }, 1);
        }

        public void SetPillar(float rate)
        {
            var emission = _pillar.emission;
            emission.rateOverTime = rate;
        }

        public void SetDust(float rate)
        {
            var emission = _dust.emission;
            emission.rateOverTime = rate;
        }

        public void SetConfetti(float rate)
        {
            var emission = _confetti.emission;
            emission.rateOverTime = rate;
        }

        public void Retire()
        {
            if (_retired)
                return;
            _retired = true;
            SetPillar(0f);
            SetDust(0f);
            SetConfetti(0f);
            SetFountains(0f);
            SetBurstSpeed(1f);
            _fireLight.intensity = 0f;
            _dust.transform.SetParent(transform, true);
            _confetti.transform.SetParent(transform, true);
            Destroy(gameObject, 14f);
        }

        public void SetFireGlow(float intensity) => _fireLight.intensity = intensity;

        public void Flash(Vector3 position, Color color, float strength)
        {
            int index = _nextLight++ % BurstLightCount;
            var light = _burstLights[index];
            light.transform.position = position;
            light.color = Color.Lerp(color, Color.white, .3f);
            _burstLevels[index] = strength;
        }

        private void Update()
        {
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                if (_pending[i].Time > Time.time)
                    continue;
                var pending = _pending[i];
                _pending.RemoveAt(i);
                if (pending.Shockwave)
                    EmitRing(pending.Position);
                else
                    Detonate(pending);
            }
            for (int i = 0; i < BurstLightCount; i++)
            {
                _burstLevels[i] = Mathf.Max(0f, _burstLevels[i] - Time.deltaTime * 3.2f);
                _burstLights[i].intensity = _burstLevels[i] * _burstLevels[i] * 2200f;
            }
        }

        private void EmitRing(Vector3 position)
        {
            _rings.Emit(new ParticleSystem.EmitParams
            {
                position = position,
                velocity = Vector3.zero,
                startLifetime = 2.6f,
                startSize = 1f,
                startColor = new Color(1f, .82f, .45f, 1f)
            }, 1);
        }

        private void Detonate(Pending shell)
        {
            Vector3 position = shell.Position;
            _flare.Emit(new ParticleSystem.EmitParams
            {
                position = position,
                velocity = Vector3.zero,
                startLifetime = .55f,
                startSize = 60f * shell.Scale,
                startColor = Color.Lerp(shell.Color, Color.white, .55f)
            }, 1);
            _flare.Emit(new ParticleSystem.EmitParams
            {
                position = position,
                velocity = Vector3.zero,
                startLifetime = .3f,
                startSize = 70f * shell.Scale,
                startColor = Color.white
            }, 1);
            Flash(position, shell.Color, shell.Scale);
            Color second = Palette[Random.Range(0, Palette.Length)];
            Quaternion tilt = Random.rotation;
            float k = shell.Scale;
            switch (shell.Style)
            {
                case Style.Peony:
                    Sphere(_peony, position, shell.Color, second, 260, 34f * k, 46f * k, 2.5f, 3.3f, tilt);
                    Sphere(_glitter, position, Color.white, shell.Color, 70, 8f, 30f * k, 1.6f, 2.4f, tilt);
                    break;
                case Style.Willow:
                    Color gold = new Color(1f, .74f, .3f);
                    Sphere(_willow, position, gold, Color.Lerp(gold, Color.white, .4f), 200, 26f * k, 44f * k, 4.5f, 6f, tilt);
                    Sphere(_glitter, position, Color.white, gold, 60, 6f, 26f * k, 2f, 3f, tilt);
                    break;
                case Style.Glitter:
                    Sphere(_glitter, position, Color.white, shell.Color, 220, 10f, 46f * k, 1.8f, 2.9f, tilt);
                    Sphere(_peony, position, shell.Color, shell.Color, 90, 20f, 28f * k, 2.2f, 3f, tilt);
                    break;
                case Style.Heart:
                    Quaternion facing = _viewer ? Quaternion.LookRotation(_viewer.position - position, Vector3.up) : tilt;
                    Heart(_peony, position, shell.Color, 170, 40f * k, 3f, facing);
                    Sphere(_glitter, position, Color.white, shell.Color, 60, 3f, 14f, 1.6f, 2.4f, facing);
                    break;
                case Style.Double:
                    Sphere(_peony, position, shell.Color, shell.Color, 200, 34f * k, 42f * k, 2.6f, 3.3f, tilt);
                    _pending.Add(new Pending { Time = Time.time + .55f, Style = Style.Glitter, Position = position, Color = second, Scale = shell.Scale * .8f, Echo = true });
                    break;
                default:
                    Circle(_peony, position, shell.Color, second, 130, 44f * k, 2.8f, tilt);
                    Circle(_peony, position, second, shell.Color, 70, 24f * k, 2.4f, tilt);
                    Sphere(_glitter, position, Color.white, shell.Color, 70, 4f, 16f, 1.6f, 2.4f, tilt);
                    break;
            }
            if (!shell.Echo)
                Burst?.Invoke(position, shell.Color, shell.Scale, shell.Style);
        }

        private static void Sphere(ParticleSystem system, Vector3 position, Color first, Color second, int count,
            float minSpeed, float maxSpeed, float minLife, float maxLife, Quaternion tilt)
        {
            float golden = Mathf.PI * (3f - Mathf.Sqrt(5f));
            for (int i = 0; i < count; i++)
            {
                float y = 1f - 2f * (i + .5f) / count;
                float radius = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
                Vector3 direction = tilt * new Vector3(Mathf.Cos(golden * i) * radius, y, Mathf.Sin(golden * i) * radius);
                Color color = Color.Lerp(i % 2 == 0 ? first : second, Color.white, Random.value * .25f);
                system.Emit(new ParticleSystem.EmitParams
                {
                    position = position,
                    velocity = direction * Random.Range(minSpeed, maxSpeed),
                    startLifetime = Random.Range(minLife, maxLife),
                    startSize = Random.Range(.55f, 1.05f),
                    startColor = color
                }, 1);
            }
        }

        private static void Heart(ParticleSystem system, Vector3 position, Color color, int count, float speed,
            float life, Quaternion facing)
        {
            for (int i = 0; i < count; i++)
            {
                float t = i * Mathf.PI * 2f / count;
                float x = 16f * Mathf.Pow(Mathf.Sin(t), 3f);
                float y = 13f * Mathf.Cos(t) - 5f * Mathf.Cos(2f * t) - 2f * Mathf.Cos(3f * t) - Mathf.Cos(4f * t);
                float inner = i % 3 == 0 ? .55f : 1f;
                Vector3 direction = facing * new Vector3(x, y + 1f, 0f) / 17f * inner;
                system.Emit(new ParticleSystem.EmitParams
                {
                    position = position,
                    velocity = direction * speed,
                    startLifetime = life + Random.Range(-.1f, .1f),
                    startSize = 1.05f,
                    startColor = inner < 1f ? Color.Lerp(color, Color.white, .6f) : color
                }, 1);
            }
        }

        private static void Circle(ParticleSystem system, Vector3 position, Color first, Color second, int count,
            float speed, float life, Quaternion tilt)
        {
            for (int i = 0; i < count; i++)
            {
                float angle = i * Mathf.PI * 2f / count;
                Vector3 direction = tilt * new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                system.Emit(new ParticleSystem.EmitParams
                {
                    position = position,
                    velocity = direction * speed,
                    startLifetime = life + Random.Range(-.1f, .1f),
                    startSize = .9f,
                    startColor = i % 4 < 2 ? first : second
                }, 1);
            }
        }

        private ParticleSystem MakeSystem(string name, Material material, int max, float gravity)
        {
            var host = new GameObject(name);
            host.transform.SetParent(transform, false);
            var system = host.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = max;
            main.gravityModifier = gravity;
            main.startSpeed = 0f;
            main.startLifetime = 2f;
            main.startSize = 1f;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var emission = system.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            var shape = system.shape;
            shape.enabled = false;
            var renderer = host.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = material;
            renderer.trailMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.maxParticleSize = 6f;
            system.Play();
            return system;
        }

        private static void Drag(ParticleSystem system, float drag)
        {
            var limit = system.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.limit = new ParticleSystem.MinMaxCurve(10000f);
            limit.dampen = 0f;
            limit.drag = new ParticleSystem.MinMaxCurve(drag);
            limit.multiplyDragByParticleSize = false;
            limit.multiplyDragByParticleVelocity = false;
        }

        private static void Fade(ParticleSystem system, float holdUntil, float shrink)
        {
            var color = system.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .04f), new GradientAlphaKey(.9f, holdUntil), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;
            var size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 1f - shrink));
        }

        private static void Grow(ParticleSystem system, float from, float to, float multiplier = 1f)
        {
            var size = system.sizeOverLifetime;
            size.enabled = true;
            var curve = new AnimationCurve(new Keyframe(0f, from, 0f, 5f), new Keyframe(1f, to, .1f, 0f));
            size.size = new ParticleSystem.MinMaxCurve(multiplier, curve);
        }

        private static void Twinkle(ParticleSystem system)
        {
            var color = system.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .06f), new GradientAlphaKey(.12f, .2f),
                    new GradientAlphaKey(1f, .32f), new GradientAlphaKey(.1f, .5f), new GradientAlphaKey(1f, .65f),
                    new GradientAlphaKey(.3f, .82f), new GradientAlphaKey(0f, 1f)
                });
            color.color = gradient;
        }

        private static void Trail(ParticleSystem system, float lifetime, float width, float minDistance, bool dieWithParticles)
        {
            var trails = system.trails;
            trails.enabled = true;
            trails.mode = ParticleSystemTrailMode.PerParticle;
            trails.ratio = 1f;
            trails.lifetime = new ParticleSystem.MinMaxCurve(lifetime);
            trails.minVertexDistance = minDistance;
            trails.worldSpace = true;
            trails.dieWithParticles = dieWithParticles;
            trails.inheritParticleColor = true;
            trails.sizeAffectsWidth = true;
            trails.sizeAffectsLifetime = false;
            trails.widthOverTrail = new ParticleSystem.MinMaxCurve(width, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            trails.colorOverTrail = gradient;
        }

        private void BuildPillar(Material material)
        {
            _pillar = MakeSystem("Light pillar", material, 2400, 0f);
            var main = _pillar.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.4f, 3.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(16f, 30f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.1f, 2.4f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, .7f, .28f), new Color(1f, .9f, .6f));
            var shape = _pillar.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 1.8f;
            shape.radius = 1.1f;
            _pillar.transform.SetPositionAndRotation(_origin + Vector3.up * .3f, Quaternion.Euler(-90f, 0f, 0f));
            Fade(_pillar, .5f, .65f);
        }

        private void BuildFountains(Material material)
        {
            _fountains = MakeSystem("Fountains", material, 4000, 1f);
            var main = _fountains.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(20f, 36f);
            main.startSize = new ParticleSystem.MinMaxCurve(.5f, .9f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, .62f, .2f), new Color(1f, .92f, .6f));
            var shape = _fountains.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 11f;
            shape.radius = 11f;
            shape.radiusThickness = 0f;
            _fountains.transform.SetPositionAndRotation(_origin + Vector3.up * .3f, Quaternion.Euler(-90f, 0f, 0f));
            Fade(_fountains, .6f, .5f);
            Trail(_fountains, .45f, .5f, .3f, false);
        }

        private void BuildBeams(Material material)
        {
            _beams = MakeSystem("Beams", material, 64, 0f);
            var renderer = _beams.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = 1f;
            renderer.velocityScale = 110f;
            renderer.cameraVelocityScale = 0f;
            renderer.maxParticleSize = 40f;
            Fade(_beams, .5f, 0f);
        }

        private ParticleSystem Ambient(string name, Material material, Transform follow, int max, Vector3 box, Vector3 center)
        {
            var system = MakeSystem(name, material, max, .05f);
            var main = system.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 9f);
            main.startSize = new ParticleSystem.MinMaxCurve(.14f, .42f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, .78f, .38f), new Color(1f, .95f, .8f));
            var shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = box;
            var noise = system.noise;
            noise.enabled = true;
            noise.strength = .9f;
            noise.frequency = .25f;
            Twinkle(system);
            if (follow)
            {
                system.transform.SetParent(follow, false);
                system.transform.localPosition = center;
                system.transform.localRotation = Quaternion.identity;
            }
            else
                system.transform.position = _origin + center;
            return system;
        }

        private void BuildConfetti(Material material, Transform follow)
        {
            _quad = new Mesh { name = "Confetti quad" };
            _quad.vertices = new[] { new Vector3(-.5f, -.5f), new Vector3(.5f, -.5f), new Vector3(.5f, .5f), new Vector3(-.5f, .5f) };
            _quad.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            _quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            _quad.RecalculateBounds();

            _confetti = MakeSystem("Confetti", material, 1400, .07f);
            var renderer = _confetti.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = _quad;
            var main = _confetti.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(8f, 12f);
            main.startSize3D = true;
            main.startSizeX = new ParticleSystem.MinMaxCurve(.26f, .5f);
            main.startSizeY = new ParticleSystem.MinMaxCurve(.14f, .26f);
            main.startSizeZ = 1f;
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var colors = new Gradient();
            colors.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, .78f, .3f), 0f), new GradientColorKey(new Color(1f, .3f, .38f), .2f),
                    new GradientColorKey(new Color(.3f, .85f, 1f), .4f), new GradientColorKey(new Color(.45f, 1f, .55f), .55f),
                    new GradientColorKey(new Color(.75f, .5f, 1f), .7f), new GradientColorKey(new Color(1f, .55f, .2f), .85f),
                    new GradientColorKey(Color.white, 1f)
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            main.startColor = new ParticleSystem.MinMaxGradient(colors) { mode = ParticleSystemGradientMode.RandomColor };
            var rotation = _confetti.rotationOverLifetime;
            rotation.enabled = true;
            rotation.separateAxes = true;
            rotation.x = new ParticleSystem.MinMaxCurve(-5f, 5f);
            rotation.y = new ParticleSystem.MinMaxCurve(-5f, 5f);
            rotation.z = new ParticleSystem.MinMaxCurve(-3f, 3f);
            var shape = _confetti.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(60f, 1f, 60f);
            var noise = _confetti.noise;
            noise.enabled = true;
            noise.strength = 1.4f;
            noise.frequency = .3f;
            var color = _confetti.colorOverLifetime;
            color.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .08f), new GradientAlphaKey(1f, .85f), new GradientAlphaKey(0f, 1f) });
            color.color = fade;
            if (follow)
            {
                _confetti.transform.SetParent(follow, false);
                _confetti.transform.localPosition = new Vector3(0f, 16f, 0f);
                _confetti.transform.localRotation = Quaternion.identity;
            }
            else
                _confetti.transform.position = _origin + Vector3.up * 16f;
        }

        private Material Additive(Shader shader, Texture2D texture, float gain)
        {
            var material = new Material(shader) { name = "Cinematic " + texture.name, mainTexture = texture };
            if (material.HasProperty("_Gain"))
                material.SetFloat("_Gain", gain);
            _materials.Add(material);
            return material;
        }

        private Texture2D GlowTexture() => Bake("Glow", 64, (x, y) =>
        {
            float distance = Mathf.Sqrt(x * x + y * y);
            float value = Mathf.Clamp01(1f - distance);
            return value * value * value;
        });

        private Texture2D SparkTexture() => Bake("Spark", 64, (x, y) =>
        {
            float distance = x * x + y * y;
            return Mathf.Clamp01(Mathf.Exp(-distance * 9f) * 1.15f + Mathf.Exp(-distance * 70f));
        });

        private Texture2D RingTexture() => Bake("Ring", 256, (x, y) =>
        {
            float distance = Mathf.Sqrt(x * x + y * y);
            float edge = (distance - .9f) / .055f;
            float fade = Mathf.Clamp01((1f - distance) / .1f);
            return Mathf.Exp(-edge * edge) * fade;
        });

        private Texture2D Bake(string name, int size, Func<float, float, float> alpha)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[size * size];
            float half = (size - 1) * .5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    byte value = (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha((x - half) / half, (y - half) / half)) * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, value);
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            _textures.Add(texture);
            return texture;
        }

        private void OnDestroy()
        {
            foreach (var texture in _textures)
                if (texture)
                    Destroy(texture);
            foreach (var material in _materials)
                if (material)
                    Destroy(material);
            if (_quad)
                Destroy(_quad);
        }
    }
}

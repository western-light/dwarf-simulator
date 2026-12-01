using System;
using System.Collections.Generic;
using DwarfSimulator.Audio;
using DwarfSimulator.UI;
using DwarfSimulator.Visuals;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;
using Random = UnityEngine.Random;

namespace DwarfSimulator.Player
{
    public sealed class JourneyCinematic : MonoBehaviour
    {
        private enum Kind { Intro, Finale }

        private struct Cue
        {
            public float Time;
            public Action Action;
        }

        private const float IntroLength = 7.2f;
        private const float IntroBlend = 1.3f;
        private const float IntroSkipAfter = 1.2f;
        private const float FinaleBlend = 2.4f;
        private const float IgniteAt = 0.9f;
        private const float FireworksAt = 2.6f;
        private const float TitleAt = 6f;
        private const float BarrageAt = 15f;
        private const float ClimaxAt = 21f;
        private const float PromptAt = 29f;
        private const float FinaleLength = 43f;

        public static JourneyCinematic Active { get; private set; }
        public static float JourneyStartedAt { get; private set; } = -1f;

        private readonly List<Cue> _cues = new();
        private Kind _kind;
        private Player _player;
        private CameraSync _cameraSync;
        private CinemachineBrain _brain;
        private CinemachineCamera _camera;
        private CinemachineBlendDefinition _blendBefore;
        private CinematicOverlay _overlay;
        private CinematicGrade _grade;
        private CinematicFireworks _fireworks;
        private Vector3 _startPosition;
        private Quaternion _startRotation;
        private float _startFov;
        private float _orbitStart;
        private float _time;
        private float _endTime;
        private float _shake;
        private float _fovKick;
        private float _fireSurge;
        private float _aberration;
        private float _exposure;
        private float _slowUntil;
        private float _seed;
        private int _cursor;
        private bool _ending;
        private bool _closed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Active = null;
            JourneyStartedAt = -1f;
        }

        public static JourneyCinematic BeginIntro(Player player, CameraSync cameraSync)
        {
            if (Active || !player || !cameraSync)
                return null;
            var director = Create();
            if (!director)
                return null;
            director.StartIntro(player, cameraSync);
            return director;
        }

        public static bool BeginFinale(Player player, CampfireCheckpoint camp)
        {
            if (Active || !player || !camp || !player.TryGetComponent<CameraSync>(out var cameraSync))
                return false;
            var director = Create();
            if (!director)
                return false;
            director.StartFinale(player, cameraSync, camp);
            return true;
        }

        private static JourneyCinematic Create()
        {
            if (Application.isBatchMode || !Camera.main)
                return null;
            var brain = Camera.main.GetComponent<CinemachineBrain>();
            if (!brain)
                brain = FindAnyObjectByType<CinemachineBrain>();
            if (!brain)
                return null;
            var director = new GameObject("Journey Cinematic").AddComponent<JourneyCinematic>();
            director._brain = brain;
            return director;
        }

        private void Open(Kind kind, Player player, CameraSync cameraSync)
        {
            Active = this;
            _kind = kind;
            _player = player;
            _cameraSync = cameraSync;
            _seed = Random.value * 100f;
            var main = Camera.main;
            _startPosition = main.transform.position;
            _startRotation = main.transform.rotation;
            _startFov = main.fieldOfView;

            _blendBefore = _brain.DefaultBlend;
            _brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f);
            var rig = new GameObject("Cinematic Camera");
            rig.transform.SetParent(transform, false);
            rig.transform.SetPositionAndRotation(_startPosition, _startRotation);
            _camera = rig.AddComponent<CinemachineCamera>();
            var lens = _camera.Lens;
            lens.FieldOfView = _startFov;
            lens.NearClipPlane = main.nearClipPlane;
            lens.FarClipPlane = main.farClipPlane;
            _camera.Lens = lens;
            _camera.Priority.Value = 10000;

            _overlay = CinematicOverlay.Create(Resources.Load<MenuTheme>("DwarfMenuTheme"));
            _grade = CinematicGrade.Begin();
            LocalGameplayInput.SetCinematic(true);
            _player.GetComponent<PlayerInteract>()?.CloseForPause();
        }

        private void StartIntro(Player player, CameraSync cameraSync)
        {
            Open(Kind.Intro, player, cameraSync);
            string destination = "";
            foreach (var camp in CampfireCheckpoint.All)
                if (camp && camp.IsJourneyFinish)
                    destination = camp.DisplayName;
            _overlay.SetTexts("DWARF SIMULATOR", "REACH THE BEACH", destination.ToUpperInvariant(), "");

            Vector3 ear = _startPosition;
            At(0f, () => CinematicSynth.Play(CinematicSynth.IntroSwell(IntroLength), ear, .7f, AudioBus.Music));
            At(1.3f, () => CinematicSynth.Play(CinematicSynth.TitleBell(), ear, .5f, AudioBus.Music));
            StepIntro();
        }

        private void StartFinale(Player player, CameraSync cameraSync, CampfireCheckpoint camp)
        {
            Open(Kind.Finale, player, cameraSync);
            Vector3 origin = camp.transform.position;
            _fireworks = CinematicFireworks.Create(origin, _camera.transform);
            _fireworks.Burst += OnBurst;
            Vector3 flat = _startPosition - origin;
            _orbitStart = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;

            string detail = "CREW OF " + CountCrew();
            if (JourneyStartedAt >= 0f)
            {
                int seconds = Mathf.Max(0, Mathf.RoundToInt(Time.realtimeSinceStartup - JourneyStartedAt));
                detail += $"   ·   JOURNEY TIME {seconds / 60}:{seconds % 60:00}";
            }
            _overlay.SetTexts("JOURNEY COMPLETE", "Your crew reached " + camp.DisplayName, detail, "Press any key to continue");

            CinematicSynth.Play(CinematicSynth.Ignition(), _startPosition, .9f, AudioBus.Effects);
            CinematicSynth.Play(CinematicSynth.Anthem(BarrageAt, ClimaxAt, FinaleLength), _startPosition, .8f, AudioBus.Music);
            BuildFinaleCues();
            StepFinale();
        }

        private int CountCrew()
        {
            int count = 0;
            foreach (var other in FindObjectsByType<Player>())
                if (other.isSpawned && other.gameObject.scene == _player.gameObject.scene)
                    count++;
            return Mathf.Max(1, count);
        }

        private void At(float time, Action action)
        {
            int index = _cues.Count;
            while (index > 0 && _cues[index - 1].Time > time)
                index--;
            _cues.Insert(index, new Cue { Time = time, Action = action });
        }

        private void BuildFinaleCues()
        {
            At(0f, () => _overlay.Flash(.35f));
            At(IgniteAt, Ignite);
            At(IgniteAt + 7f, () => _fireworks.SetPillar(80f));
            At(4f, () => _fireworks.SetDust(60f));
            At(BarrageAt - 2f, () => _fireworks.SetFountains(60f));
            At(BarrageAt, () => _fireworks.SetPillar(150f));
            At(ClimaxAt, Climax);
            At(ClimaxAt + .3f, () => _slowUntil = Time.unscaledTime + 1.7f);
            At(ClimaxAt + 6f, () =>
            {
                _fireworks.SetPillar(100f);
                _fireworks.SetFountains(70f);
            });
            At(FinaleLength - 8f, () =>
            {
                _fireworks.SetPillar(0f);
                _fireworks.SetConfetti(0f);
                _fireworks.SetDust(0f);
                _fireworks.SetFountains(0f);
            });
            for (float time = ClimaxAt - 1.2f; time < ClimaxAt + 14f; time += .07f)
            {
                float sweep = time;
                At(sweep, () => SweepBeams(sweep));
            }

            var styles = new[] { CinematicFireworks.Style.Peony, CinematicFireworks.Style.Double, CinematicFireworks.Style.Ring,
                CinematicFireworks.Style.Glitter, CinematicFireworks.Style.Willow, CinematicFireworks.Style.Heart,
                CinematicFireworks.Style.Peony };
            for (float time = FireworksAt; time < BarrageAt; )
            {
                float progress = Mathf.InverseLerp(FireworksAt, BarrageAt, time);
                var style = styles[Random.Range(0, styles.Length)];
                float launchAt = time;
                At(launchAt, () => LaunchRandom(style, 1f, Mathf.Lerp(0f, 26f, progress)));
                if (progress > .5f && Random.value < .6f)
                    At(launchAt + .15f, () => LaunchRandom(CinematicFireworks.Style.Peony, 1f, 30f));
                time += Mathf.Lerp(1f, .35f, progress);
            }
            for (float time = BarrageAt; time < ClimaxAt - 4.6f; time += .16f)
            {
                var style = styles[Random.Range(0, styles.Length)];
                At(time, () => LaunchRandom(style, 1.1f, 34f));
                if (Random.value < .5f)
                    At(time + .06f, () => LaunchRandom(CinematicFireworks.Style.Glitter, 1.1f, 38f));
            }

            LaunchAt(ClimaxAt, CinematicFireworks.Style.Willow, 2.6f, 0f, 2f, 96f, new Color(1f, .8f, .4f));
            for (int i = 0; i < 15; i++)
            {
                float side = Mathf.Lerp(-1f, 1f, i / 14f);
                float distance = 30f + Mathf.Abs(side) * 8f;
                float height = 58f + (1f - Mathf.Abs(side)) * 20f;
                var style = i % 4 == 2 ? CinematicFireworks.Style.Ring : CinematicFireworks.Style.Willow;
                LaunchAt(ClimaxAt + .1f + i * .1f, style, 1.5f, side, distance, height, new Color(1f, .78f, .35f));
            }
            for (int i = 0; i < 18; i++)
            {
                float side = Mathf.Lerp(-1f, 1f, (i * 7 % 18) / 17f);
                var style = i % 6 == 3 ? CinematicFireworks.Style.Heart : i % 2 == 0 ? CinematicFireworks.Style.Double : CinematicFireworks.Style.Peony;
                Color color = CinematicFireworks.Palette[i % CinematicFireworks.Palette.Length];
                LaunchAt(ClimaxAt + 1.1f + i * .13f, style, 1.4f, side, 34f + (i % 3) * 8f, 68f + (i % 4) * 8f, color);
            }
            for (int i = 0; i < 3; i++)
                LaunchAt(ClimaxAt + 3.4f + i * .5f, CinematicFireworks.Style.Heart, 1.6f, (i - 1) * .55f, 36f, 74f,
                    i == 1 ? new Color(1f, .3f, .45f) : new Color(1f, .78f, .4f));
            for (float time = ClimaxAt + 4.4f; time < FinaleLength - 6f; time += .9f)
            {
                var style = styles[Random.Range(0, styles.Length)];
                At(time, () => LaunchRandom(style, 1.1f, 26f));
            }
        }

        private void Ignite()
        {
            _overlay.Flash(1f);
            _shake = 1.2f;
            _fovKick = 1f;
            _fireSurge = 1f;
            _aberration = 1f;
            _fireworks.Shockwave();
            _fireworks.Shockwave(.35f);
            _fireworks.SetPillar(170f);
        }

        private void Climax()
        {
            _overlay.Flash(1f);
            _overlay.Punch(1f);
            _shake = 2.6f;
            _fovKick = 2.2f;
            _fireSurge = 2f;
            _aberration = 1f;
            _exposure = 1f;
            _fireworks.Shockwave();
            _fireworks.Shockwave(.3f);
            _fireworks.Shockwave(.6f);
            _fireworks.Shockwave(1f);
            _fireworks.SetPillar(380f);
            _fireworks.SetConfetti(240f);
            _fireworks.SetDust(170f);
            _fireworks.SetFountains(260f);
            Vector3 at = _fireworks.Origin;
            for (int i = 0; i < 3; i++)
                CinematicSynth.Play(CinematicSynth.Boom(i), at + Vector3.up * 20f, 1f, AudioBus.Effects, .4f, .75f + i * .1f, 60f, 600f, i * .12f);
        }

        private void SweepBeams(float time)
        {
            if (_ending || !_fireworks)
                return;
            float phase = (time - ClimaxAt) * 38f;
            float strength = Smooth((time - ClimaxAt + 1.2f) / 1.5f) * (1f - Smooth((time - ClimaxAt - 11f) / 3f));
            if (strength <= .01f)
                return;
            for (int i = 0; i < 4; i++)
            {
                float angle = (phase * (i % 2 == 0 ? 1f : -1f) + i * 90f) * Mathf.Deg2Rad;
                float tilt = Mathf.Lerp(8f, 38f, .5f + .5f * Mathf.Sin(time * 1.3f + i)) * Mathf.Deg2Rad;
                Vector3 direction = new Vector3(Mathf.Sin(angle) * Mathf.Sin(tilt), Mathf.Cos(tilt), Mathf.Cos(angle) * Mathf.Sin(tilt));
                Color color = i % 2 == 0 ? new Color(1f, .8f, .45f, .42f * strength) : new Color(.6f, .85f, 1f, .32f * strength);
                _fireworks.Beam(direction, .12f, color, 5f);
            }
        }

        private void LaunchRandom(CinematicFireworks.Style style, float scale, float spread)
        {
            if (_ending || !_fireworks)
                return;
            Vector3 origin = _fireworks.Origin;
            Vector3 toward = origin - _camera.transform.position;
            toward.y = 0f;
            toward = toward.sqrMagnitude > .01f ? toward.normalized : Vector3.forward;
            Vector2 offset = Random.insideUnitCircle * (10f + spread * 1.3f);
            Vector3 target = origin + toward * Random.Range(4f, 24f + spread * .7f) + new Vector3(offset.x, 0f, offset.y);
            target.y = origin.y + Random.Range(46f, 86f);
            Color color = CinematicFireworks.Palette[Random.Range(0, CinematicFireworks.Palette.Length)];
            StartShell(style, target, color, scale);
        }

        private void LaunchAt(float burstAt, CinematicFireworks.Style style, float scale, float side, float distance,
            float height, Color color)
        {
            float apex = Mathf.Sqrt(2f * height / Mathf.Max(1f, Mathf.Abs(Physics.gravity.y)));
            At(Mathf.Max(0f, burstAt - apex), () =>
            {
                if (_ending || !_fireworks)
                    return;
                Vector3 origin = _fireworks.Origin;
                Vector3 toward = origin - _camera.transform.position;
                toward.y = 0f;
                toward = toward.sqrMagnitude > .01f ? toward.normalized : Vector3.forward;
                Vector3 across = Vector3.Cross(Vector3.up, toward);
                Vector3 target = origin + toward * distance + across * side * 48f;
                target.y = origin.y + height;
                StartShell(style, target, color, scale);
            });
        }

        private void StartShell(CinematicFireworks.Style style, Vector3 target, Color color, float scale)
        {
            _fireworks.Launch(style, target, color, scale);
            Vector3 from = _fireworks.Origin + Vector3.up;
            CinematicSynth.Play(CinematicSynth.Launch(Random.Range(0, 2)), from, .3f, AudioBus.Effects, .85f,
                Random.Range(.92f, 1.1f), 25f, 300f);
        }

        private void OnBurst(Vector3 position, Color color, float scale, CinematicFireworks.Style style)
        {
            float distance = Vector3.Distance(position, _camera.transform.position);
            float delay = Mathf.Clamp(distance / 340f, 0f, .35f);
            float volume = Mathf.Lerp(.8f, .35f, Mathf.Clamp01(distance / 200f)) * Mathf.Min(1.3f, scale);
            CinematicSynth.Play(CinematicSynth.Boom(Random.Range(0, 3)), position, volume, AudioBus.Effects, .7f,
                Random.Range(.88f, 1.12f), 45f, 500f, delay);
            CinematicSynth.Play(CinematicSynth.Crackle(Random.Range(0, 2)), position, volume * .6f, AudioBus.Effects, .8f,
                Random.Range(.95f, 1.1f), 45f, 500f, delay + .25f);
            _shake = Mathf.Max(_shake, .3f * scale * Mathf.Clamp01(1.2f - distance / 170f));
            if (_time > FireworksAt)
                _overlay.Flash(.08f * scale);
        }

        private void Update()
        {
            if (_closed)
                return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 1f / 15f);
            if (_ending)
            {
                UpdateEnding(dt);
                return;
            }
            if (!_player || !_cameraSync)
            {
                BeginEnding();
                return;
            }

            if (_kind == Kind.Intro && GameLoadingScreen.Current)
            {
                StepIntro();
                return;
            }

            _time += dt;
            while (_cursor < _cues.Count && _cues[_cursor].Time <= _time)
                _cues[_cursor++].Action?.Invoke();

            float skipAfter = _kind == Kind.Intro ? IntroSkipAfter : PromptAt;
            if (_time > skipAfter && SkipPressed())
                _time = _kind == Kind.Intro ? IntroLength : FinaleLength;

            _shake *= Mathf.Exp(-dt * 2.4f);
            _fovKick *= Mathf.Exp(-dt * 2.2f);
            _fireSurge *= Mathf.Exp(-dt * .9f);
            _aberration *= Mathf.Exp(-dt * 3f);
            _exposure *= Mathf.Exp(-dt * 1.6f);
            if (_fireworks)
                _fireworks.SetBurstSpeed(Time.unscaledTime < _slowUntil ? Mathf.Lerp(.3f, 1f, Smooth((Time.unscaledTime - (_slowUntil - 1.7f) - .9f) / .8f)) : 1f);

            if (_kind == Kind.Intro)
                StepIntro();
            else
                StepFinale();

            if (_time >= (_kind == Kind.Intro ? IntroLength : FinaleLength))
                BeginEnding();
        }

        private static bool SkipPressed()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.anyKey.wasPressedThisFrame && !keyboard.escapeKey.wasPressedThisFrame)
                return true;
            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
                return true;
            return Gamepad.current != null && Gamepad.current.buttonSouth.wasPressedThisFrame;
        }

        private static float Smooth(float value)
        {
            value = Mathf.Clamp01(value);
            return value * value * (3f - 2f * value);
        }

        private static float EaseInOut(float value)
        {
            value = Mathf.Clamp01(value);
            return value < .5f ? 4f * value * value * value : 1f - Mathf.Pow(-2f * value + 2f, 3f) / 2f;
        }

        private void StepIntro()
        {
            float t = Mathf.Clamp01(_time / IntroLength);
            float e = EaseInOut(t);
            Vector3 feet = _player.transform.position;
            Vector3 eye = _cameraSync.EyePosition;
            float yaw = _player.transform.eulerAngles.y;
            Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            float angle = (yaw + 180f + 160f * (1f - e)) * Mathf.Deg2Rad;
            Vector3 around = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
            float radius = Mathf.Lerp(72f, .3f, e);
            float height = Mathf.Lerp(54f, 0f, e);
            Vector3 position = new Vector3(feet.x, eye.y, feet.z) + around * radius + Vector3.up * height;
            position = KeepAboveGround(position, 2.5f * Smooth((radius - 3.5f) / 6f));
            Vector3 look = Vector3.Lerp(feet + Vector3.up * 1.3f, eye + forward * 30f, Smooth((t - .55f) / .45f));
            Quaternion rotation = Quaternion.LookRotation((look - position).normalized, Vector3.up);
            Apply(position, rotation, Mathf.Lerp(74f, _startFov, e));

            _overlay.SetBars(Smooth(_time / .9f) * (1f - Smooth((_time - (IntroLength - 1.2f)) / 1f)));
            _overlay.SetTitle((_time - 1f) / 1.9f);
            _overlay.SetSubtitle((_time - 2f) / 1.5f);
            _overlay.SetDetail((_time - 2.8f) / 1.2f);
            _overlay.SetTextAlpha(1f - Smooth((_time - 5.3f) / 1f));
            _grade.SetWeight(Smooth(_time / 1.4f) * .8f * (1f - Smooth((_time - 6f) / 1.2f)));
        }

        private void StepFinale()
        {
            float t = _time;
            Vector3 origin = _fireworks.Origin;
            float angle = (_orbitStart + t * 8.5f) * Mathf.Deg2Rad;
            float push = Smooth((t - ClimaxAt + 1.5f) / 2.2f) * (1f - Smooth((t - ClimaxAt - 4.5f) / 5f));
            float radius = Mathf.Lerp(14f, 46f, Smooth(t / 26f)) - 12f * push;
            float height = Mathf.Lerp(3f, 26f, Smooth((t - 1f) / 18f)) - 6f * push;
            Vector3 orbit = origin + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * radius + Vector3.up * height;
            orbit = KeepAboveGround(orbit, 2.4f);
            float blend = Smooth(t / 3f);
            Vector3 position = Vector3.Lerp(_startPosition, orbit, blend);
            float lift = push * 34f;
            Vector3 look = origin + Vector3.up * (Mathf.Lerp(2f, 30f, Smooth((t - .6f) / 9f)) + lift);
            Quaternion rotation = Quaternion.Slerp(_startRotation, Quaternion.LookRotation((look - position).normalized, Vector3.up), blend);
            Apply(position, rotation, Mathf.Lerp(_startFov, 70f, blend));

            float ignited = t >= IgniteAt ? 1f : 0f;
            float flicker = 1f + .12f * Mathf.Sin(t * 23f) + .08f * Mathf.Sin(t * 41f + 1.7f);
            _fireworks.SetFireGlow((26f + 100f * _fireSurge) * ignited * flicker);

            _overlay.SetBars(Smooth(t / .9f));
            _overlay.SetTitle((t - TitleAt) / 2.2f);
            _overlay.SetSubtitle((t - TitleAt - 1.2f) / 1.6f);
            _overlay.SetDetail((t - TitleAt - 2.4f) / 1.4f);
            _overlay.SetPrompt(t > PromptAt ? Smooth((t - PromptAt) / 1f) * (.65f + .35f * Mathf.Sin(t * 3.4f)) : 0f);
            _grade.SetWeight(Smooth(t / 2.5f));
            _grade.SetAberration(_aberration * .6f);
            _grade.SetBloom(1.3f + .8f * Mathf.Clamp01(_fireSurge) + .5f * Mathf.Clamp01(_exposure));
            _grade.SetExposure(.25f + 1.1f * Mathf.Clamp01(_exposure));
        }

        private void Apply(Vector3 position, Quaternion rotation, float fov)
        {
            float shake = _shake * _shake;
            if (shake > .0001f)
            {
                float time = Time.unscaledTime * 18f + _seed;
                position += new Vector3(Mathf.PerlinNoise(time, 0f) - .5f, Mathf.PerlinNoise(0f, time) - .5f,
                    Mathf.PerlinNoise(time, time) - .5f) * shake * .8f;
                rotation *= Quaternion.Euler(0f, 0f, (Mathf.PerlinNoise(time, 7f) - .5f) * 3f * shake);
            }
            _camera.transform.SetPositionAndRotation(position, rotation);
            var lens = _camera.Lens;
            lens.FieldOfView = fov + 13f * _fovKick;
            _camera.Lens = lens;
        }

        private static Vector3 KeepAboveGround(Vector3 position, float clearance)
        {
            if (clearance <= .01f)
                return position;
            var start = new Vector3(position.x, position.y + 150f, position.z);
            if (Physics.Raycast(start, Vector3.down, out var hit, 400f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                position.y = Mathf.Max(position.y, hit.point.y + clearance);
            return position;
        }

        private void BeginEnding()
        {
            if (_ending)
                return;
            _ending = true;
            _endTime = 0f;
            _brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut,
                _kind == Kind.Intro ? IntroBlend : FinaleBlend);
            _camera.gameObject.SetActive(false);
            if (_fireworks)
            {
                _fireworks.Burst -= OnBurst;
                _fireworks.Retire();
                _fireworks = null;
            }
        }

        private void UpdateEnding(float dt)
        {
            _endTime += dt;
            float blend = _kind == Kind.Intro ? IntroBlend : FinaleBlend;
            float fade = 1f - Smooth(_endTime / blend);
            _overlay.SetBars(fade);
            _overlay.SetTextAlpha(Mathf.Min(1f, fade * 2f));
            _overlay.SetPrompt(0f);
            _grade.SetWeight(fade * .8f);
            _grade.SetAberration(0f);
            if (_endTime > blend + 1.2f || (_endTime > .25f && !_brain.IsBlending))
                Close();
        }

        private void Close()
        {
            if (_closed)
                return;
            _closed = true;
            if (_kind == Kind.Intro)
                JourneyStartedAt = Time.realtimeSinceStartup;
            Release();
            if (_cameraSync)
                _cameraSync.TryCaptureCursor();
            Destroy(gameObject);
        }

        private void Release()
        {
            LocalGameplayInput.SetCinematic(false);
            if (_brain)
                _brain.DefaultBlend = _blendBefore;
            if (Active == this)
                Active = null;
        }

        private void OnDestroy()
        {
            if (!_closed)
                Release();
            if (_overlay)
                Destroy(_overlay.gameObject);
            if (_grade)
                Destroy(_grade.gameObject);
            if (_fireworks)
            {
                _fireworks.Burst -= OnBurst;
                _fireworks.Retire();
            }
        }
    }
}

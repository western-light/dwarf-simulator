using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DwarfSimulator.Audio
{
    public sealed class GameAudio : MonoBehaviour
    {
        private const int VoiceLimit = 32;
        private static GameAudio _instance;
        private AudioLibrary _library;
        private AudioSource _music;
        private AudioSource _wind;
        private float _musicBlend;
        private float _windBlend;
        private bool _menu;
        private readonly List<Voice> _voices = new();
        private readonly List<Loop> _loops = new();
        private AudioListener _listener;
        private float _nextListenerSearch;
        private float _nextOcclusionCheck;
        private float _windShelter = 1f;
        private readonly RaycastHit[] _occlusionHits = new RaycastHit[12];

        private sealed class Voice
        {
            public AudioSource source;
            public AudioLowPassFilter filter;
            public SoundDefinition definition;
            public float gain;
            public float occlusion = 1f;
            public float startedAt;
        }

        public sealed class Loop : System.IDisposable
        {
            internal AudioSource source;
            internal SoundDefinition definition;
            internal float level;
            internal float currentLevel;
            internal float pitch = 1f;
            public void Set(float volume, float playbackPitch = 1f)
            {
                level = Mathf.Clamp01(volume);
                pitch = Mathf.Clamp(playbackPitch, 0.25f, 3f);
            }
            public void Dispose()
            {
                if (source)
                {
                    source.Stop();
                    Destroy(source.gameObject);
                }
                source = null;
            }
        }

        private static bool CanPlay =>
#if UNITY_SERVER
            false;
#else
            !Application.isBatchMode;
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => _instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap() => Ensure();

        private static GameAudio Ensure()
        {
            if (!_instance && CanPlay)
                _instance = new GameObject("Game Audio").AddComponent<GameAudio>();
            return _instance;
        }

        private void Awake()
        {
            _instance = this;
            DontDestroyOnLoad(gameObject);
            _library = Resources.Load<AudioLibrary>("Audio/GameAudioLibrary");
            if (!_library)
            {
                Debug.LogError("Missing Resources/Audio/GameAudioLibrary. Game audio is unavailable.", this);
                enabled = false;
                return;
            }
            _music = NewSource("Lobby music", transform, false);
            _music.loop = true;
            _music.priority = 40;
            _music.clip = _library.lobbyMusic;
            _wind = NewSource("Outdoor ambience", transform, false);
            _wind.loop = true;
            _wind.priority = 220;
            _wind.clip = _library.Get(GameSound.WindLoop)?.Clip(0);
            SceneManager.sceneLoaded += OnSceneLoaded;
            SetScene(SceneManager.GetActiveScene());
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (_instance == this)
                _instance = null;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single)
                SetScene(scene);
        }

        private void SetScene(Scene scene)
        {
            _menu = scene.name == _library.menuScene;
            _listener = null;
            _nextListenerSearch = 0f;
            foreach (var voice in _voices)
                voice.source.Stop();
        }

        private static AudioSource NewSource(string name, Transform parent, bool spatial)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            var source = obj.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.volume = 0f;
            source.spatialBlend = spatial ? 1f : 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.dopplerLevel = 0f;
            return source;
        }

        public static void Play(GameSound sound, Vector3 position, ushort seed, float strength = 1f)
        {
            var audio = Ensure();
            if (!audio || !audio.enabled)
                return;
            audio.PlayAt(sound, position, seed, strength);
        }

        private void PlayAt(GameSound sound, Vector3 position, ushort seed, float strength)
        {
            var definition = _library.Get(sound);
            var clip = definition?.Clip(seed);
            if (!clip || strength <= 0f)
                return;
            if (_listener && Vector3.SqrMagnitude(_listener.transform.position - position) >
                definition.maxDistance * definition.maxDistance)
                return;

            Voice chosen = null;
            foreach (var voice in _voices)
                if (!voice.source.isPlaying)
                {
                    chosen = voice;
                    break;
                }
            if (chosen == null && _voices.Count < VoiceLimit)
            {
                var source = NewSource("World SFX", transform, true);
                chosen = new Voice { source = source, filter = source.gameObject.AddComponent<AudioLowPassFilter>() };
                _voices.Add(chosen);
            }
            if (chosen == null)
            {
                foreach (var voice in _voices)
                    if (voice.definition.priority >= definition.priority &&
                        (chosen == null || voice.startedAt < chosen.startedAt))
                        chosen = voice;
                if (chosen == null)
                    return;
            }
            chosen.source.Stop();
            chosen.definition = definition;
            chosen.gain = Mathf.Clamp01(strength) * definition.volume;
            chosen.occlusion = 1f;
            chosen.startedAt = Time.unscaledTime;
            chosen.source.transform.position = position;
            chosen.source.clip = clip;
            chosen.source.pitch = SoundDefinition.Pitch(seed);
            chosen.source.minDistance = definition.minDistance;
            chosen.source.maxDistance = definition.maxDistance;
            chosen.source.priority = definition.priority;
            chosen.source.volume = chosen.gain * AudioPreferences.Volume(definition.bus);
            chosen.filter.cutoffFrequency = 22000f;
            chosen.source.Play();
        }

        public static Loop CreateLoop(GameSound sound, Transform parent)
        {
            var audio = Ensure();
            if (!audio || !audio.enabled)
                return null;
            var definition = audio._library.Get(sound);
            var clip = definition?.Clip(0);
            if (!clip)
                return null;
            var source = NewSource(sound.ToString(), parent, true);
            source.clip = clip;
            source.loop = true;
            source.minDistance = definition.minDistance;
            source.maxDistance = definition.maxDistance;
            source.priority = definition.priority;
            var loop = new Loop { source = source, definition = definition };
            audio._loops.Add(loop);
            return loop;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _musicBlend = Mathf.MoveTowards(_musicBlend, _menu ? 1f : 0f, dt / 1.5f);
            _windBlend = Mathf.MoveTowards(_windBlend, _menu ? 0f : 1f, dt / 2f);
            UpdateBed(_music, _musicBlend * _library.musicGain * AudioPreferences.MusicVolume, _musicBlend > 0f);
            UpdateBed(_wind, _windBlend * _windShelter * (_library.Get(GameSound.WindLoop)?.volume ?? 0f) *
                AudioPreferences.AmbienceVolume, _windBlend > 0f);

            if ((!_listener || !_listener.isActiveAndEnabled) && Time.unscaledTime >= _nextListenerSearch)
            {
                _nextListenerSearch = Time.unscaledTime + 0.5f;
                foreach (var listener in FindObjectsByType<AudioListener>())
                    if (listener.isActiveAndEnabled)
                    {
                        _listener = listener;
                        break;
                    }
            }
            bool checkOcclusion = Time.unscaledTime >= _nextOcclusionCheck;
            if (checkOcclusion)
            {
                _nextOcclusionCheck = Time.unscaledTime + 0.15f;
                _windShelter = _listener && Physics.Raycast(_listener.transform.position, Vector3.up,
                    8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? 0.25f : 1f;
            }
            foreach (var voice in _voices)
            {
                if (!voice.source.isPlaying)
                    continue;
                if (checkOcclusion)
                    voice.occlusion = IsOccluded(voice.source.transform.position) ? 0.6f : 1f;
                voice.source.volume = voice.gain * AudioPreferences.Volume(voice.definition.bus) * voice.occlusion;
                voice.filter.cutoffFrequency = Mathf.Lerp(voice.filter.cutoffFrequency,
                    voice.occlusion < 1f ? 2400f : 22000f, 1f - Mathf.Exp(-dt * 15f));
            }
            for (int i = _loops.Count - 1; i >= 0; i--)
            {
                var loop = _loops[i];
                if (!loop.source)
                {
                    _loops.RemoveAt(i);
                    continue;
                }
                loop.currentLevel = Mathf.MoveTowards(loop.currentLevel, loop.level, dt * 3f);
                loop.source.pitch = Mathf.Lerp(loop.source.pitch, loop.pitch, 1f - Mathf.Exp(-dt * 8f));
                UpdateBed(loop.source, loop.currentLevel * loop.definition.volume * AudioPreferences.Volume(loop.definition.bus),
                    loop.currentLevel > 0.001f);
            }
        }

        private bool IsOccluded(Vector3 position)
        {
            if (!_listener)
                return false;
            Vector3 direction = position - _listener.transform.position;
            float distance = direction.magnitude;
            if (distance < 1.5f)
                return false;
            int count = Physics.RaycastNonAlloc(_listener.transform.position, direction / distance,
                _occlusionHits, distance - 0.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (_occlusionHits[i].distance > 0.5f)
                    return true;
            return false;
        }

        private static void UpdateBed(AudioSource source, float volume, bool active)
        {
            source.volume = volume;
            if (active && source.clip && !source.isPlaying)
                source.Play();
            else if (!active && source.isPlaying)
                source.Stop();
        }
    }
}

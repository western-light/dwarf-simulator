using System;
using System.Collections.Generic;
using UnityEngine;

namespace DwarfSimulator.Audio
{
    public static class CinematicSynth
    {
        private const int TableSize = 4096;
        private const int TableMask = TableSize - 1;
        private const int HighRate = 32000;
        private const int PadRate = 22050;

        private static readonly float[] Table = BuildTable();
        private static readonly Dictionary<string, AudioClip> Cache = new();

        private static readonly float[] D2 = { 73.42f };
        private static readonly float[] DMajor = { 146.83f, 220f, 293.66f, 369.99f, 440f };
        private static readonly float[] GMajor = { 98f, 196f, 246.94f, 293.66f, 392f };
        private static readonly float[] AMajor = { 110f, 220f, 277.18f, 329.63f, 440f };
        private static readonly float[] DGrand = { 73.42f, 146.83f, 220f, 293.66f, 369.99f, 440f, 587.33f, 739.99f };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Cache.Clear();

        public static AudioClip IntroSwell(float seconds) =>
            Get("IntroSwell", PadRate, () => BuildIntroSwell(seconds));

        public static AudioClip TitleBell() => Get("TitleBell", HighRate, BuildTitleBell);

        public static AudioClip Ignition() => Get("Ignition", HighRate, BuildIgnition);

        public static AudioClip Anthem(float barrageStart, float climax, float duration) =>
            Get("Anthem", PadRate, () => BuildAnthem(barrageStart, climax, duration));

        public static AudioClip Launch(int seed) => Get("Launch" + (seed & 1), HighRate, () => BuildLaunch(seed & 1));

        public static AudioClip Boom(int seed) => Get("Boom" + Mathf.Abs(seed) % 3, HighRate, () => BuildBoom(Mathf.Abs(seed) % 3));

        public static AudioClip Crackle(int seed) => Get("Crackle" + (seed & 1), HighRate, () => BuildCrackle(seed & 1));

        public static AudioSource Play(AudioClip clip, Vector3 position, float volume, AudioBus bus,
            float spatial = 0f, float pitch = 1f, float minDistance = 40f, float maxDistance = 500f, float delay = 0f)
        {
            if (!clip)
                return null;
            var host = new GameObject("Cinematic Sound " + clip.name);
            host.transform.position = position;
            var source = host.AddComponent<AudioSource>();
            source.clip = clip;
            source.volume = Mathf.Clamp01(volume) * AudioPreferences.Volume(bus);
            source.spatialBlend = spatial;
            source.pitch = pitch;
            source.minDistance = minDistance;
            source.maxDistance = maxDistance;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.dopplerLevel = 0f;
            source.priority = 60;
            source.PlayDelayed(Mathf.Max(0f, delay));
            UnityEngine.Object.Destroy(host, clip.length / Mathf.Max(0.1f, pitch) + delay + 0.25f);
            return source;
        }

        private static AudioClip Get(string key, int rate, Func<float[]> build)
        {
            if (Cache.TryGetValue(key, out var cached) && cached)
                return cached;
            float[] data = build();
            Normalize(data, 0.9f);
            var clip = AudioClip.Create(key, data.Length, 1, rate, false);
            clip.SetData(data, 0);
            Cache[key] = clip;
            return clip;
        }

        private static float[] BuildTable()
        {
            var table = new float[TableSize];
            for (int i = 0; i < TableSize; i++)
                table[i] = Mathf.Sin(i * Mathf.PI * 2f / TableSize);
            return table;
        }

        private static float Osc(ref float phase, float frequency, int rate)
        {
            phase += frequency / rate;
            if (phase >= 1f)
                phase -= 1f;
            return Table[(int)(phase * TableSize) & TableMask];
        }

        private static float Smooth(float value)
        {
            value = Mathf.Clamp01(value);
            return value * value * (3f - 2f * value);
        }

        private static void Normalize(float[] data, float peak)
        {
            float max = 0.0001f;
            for (int i = 0; i < data.Length; i++)
                max = Mathf.Max(max, Mathf.Abs(data[i]));
            float gain = peak / max;
            for (int i = 0; i < data.Length; i++)
                data[i] *= gain;
        }

        private static float Noise(System.Random random) => (float)(random.NextDouble() * 2.0 - 1.0);

        private static void AddChord(float[] buffer, int rate, float start, float length, float[] notes, float gain,
            int harmonics, float attack, float release, float detune)
        {
            int first = Mathf.Max(0, Mathf.RoundToInt(start * rate));
            int last = Mathf.Min(buffer.Length, Mathf.RoundToInt((start + length) * rate));
            if (last <= first)
                return;
            for (int n = 0; n < notes.Length; n++)
            {
                for (int h = 1; h <= harmonics; h++)
                {
                    float weight = gain / (h * h * 0.5f + h * 0.5f) / Mathf.Sqrt(notes.Length);
                    float frequency = notes[n] * h;
                    if (frequency > rate * 0.45f)
                        break;
                    float phaseA = (n * 0.37f + h * 0.11f) % 1f;
                    float phaseB = (n * 0.61f + h * 0.29f) % 1f;
                    for (int i = first; i < last; i++)
                    {
                        float local = (i - first) / (float)rate;
                        float envelope = Smooth(local / attack) * Smooth((length - local) / release);
                        float wave = Osc(ref phaseA, frequency * (1f - detune), rate) +
                            Osc(ref phaseB, frequency * (1f + detune), rate);
                        buffer[i] += wave * 0.5f * weight * envelope;
                    }
                }
            }
        }

        private static void AddHit(float[] buffer, int rate, float time, float gain, float start, float end, float decay)
        {
            int first = Mathf.RoundToInt(time * rate);
            float phase = 0f;
            for (int i = first; i < buffer.Length; i++)
            {
                float local = (i - first) / (float)rate;
                if (local > decay * 5f)
                    break;
                float frequency = Mathf.Lerp(end, start, Mathf.Exp(-local * 18f));
                buffer[i] += Osc(ref phase, frequency, rate) * gain * Mathf.Exp(-local / decay);
            }
        }

        private static float[] BuildIntroSwell(float seconds)
        {
            int rate = PadRate;
            var buffer = new float[Mathf.RoundToInt(seconds * rate)];
            AddChord(buffer, rate, 0f, seconds, D2, 0.55f, 3, seconds * 0.55f, seconds * 0.3f, 0.002f);
            AddChord(buffer, rate, 0.4f, seconds - 0.4f, DMajor, 0.8f, 4, seconds * 0.5f, seconds * 0.3f, 0.003f);
            var random = new System.Random(11);
            float low = 0f;
            for (int i = 0; i < buffer.Length; i++)
            {
                float time = i / (float)rate;
                float rise = Smooth(time / 1.4f) * Smooth((3.2f - time) / 1.8f);
                low += (Noise(random) - low) * Mathf.Lerp(0.015f, 0.12f, Smooth(time / 2.2f));
                buffer[i] += low * 0.9f * rise;
            }
            return buffer;
        }

        private static float[] BuildTitleBell()
        {
            int rate = HighRate;
            var buffer = new float[Mathf.RoundToInt(4.2f * rate)];
            float[] ratios = { 1f, 2f, 2.76f, 4.07f, 5.4f, 8.93f };
            float[] weights = { 1f, 0.55f, 0.4f, 0.22f, 0.14f, 0.07f };
            float[] decays = { 2.2f, 1.7f, 1.2f, 0.9f, 0.6f, 0.35f };
            float[] bases = { 587.33f, 293.66f };
            for (int b = 0; b < bases.Length; b++)
            {
                float offset = b * 0.14f;
                for (int p = 0; p < ratios.Length; p++)
                {
                    float phase = 0f;
                    int first = Mathf.RoundToInt(offset * rate);
                    for (int i = first; i < buffer.Length; i++)
                    {
                        float local = (i - first) / (float)rate;
                        float envelope = Mathf.Min(1f, local * 400f) * Mathf.Exp(-local / decays[p]);
                        buffer[i] += Osc(ref phase, bases[b] * ratios[p], rate) * weights[p] * envelope * (b == 0 ? 1f : 0.7f);
                    }
                }
            }
            return buffer;
        }

        private static float[] BuildIgnition()
        {
            int rate = HighRate;
            var buffer = new float[Mathf.RoundToInt(6f * rate)];
            var random = new System.Random(5);
            float noiseLow = 0f;
            for (int i = 0; i < buffer.Length; i++)
            {
                float time = i / (float)rate;
                float rise = Smooth(time / 0.85f) * (time < 0.9f ? 1f : 0f);
                noiseLow += (Noise(random) - noiseLow) * Mathf.Lerp(0.03f, 0.5f, Smooth(time / 0.85f));
                buffer[i] += noiseLow * rise * 0.9f;
            }
            AddHit(buffer, rate, 0.9f, 1.5f, 130f, 34f, 0.9f);
            AddHit(buffer, rate, 0.9f, 0.7f, 260f, 70f, 0.25f);
            noiseLow = 0f;
            for (int i = Mathf.RoundToInt(0.9f * rate); i < buffer.Length; i++)
            {
                float time = i / (float)rate - 0.9f;
                noiseLow += (Noise(random) - noiseLow) * 0.06f;
                buffer[i] += noiseLow * 1.4f * Mathf.Exp(-time * 1.7f);
            }
            float[] arpeggio = { 293.66f, 369.99f, 440f, 587.33f, 739.99f, 880f, 1174.66f };
            for (int n = 0; n < arpeggio.Length; n++)
            {
                float phase = 0f;
                int first = Mathf.RoundToInt((0.9f + n * 0.09f) * rate);
                for (int i = first; i < buffer.Length; i++)
                {
                    float local = (i - first) / (float)rate;
                    if (local > 2.2f)
                        break;
                    float envelope = Mathf.Min(1f, local * 500f) * Mathf.Exp(-local * 2.2f);
                    buffer[i] += (Osc(ref phase, arpeggio[n], rate) + 0.35f * Osc(ref phase, arpeggio[n] * 2f, rate)) * 0.22f * envelope;
                }
            }
            return buffer;
        }

        private static float[] BuildAnthem(float barrageStart, float climax, float duration)
        {
            int rate = PadRate;
            var buffer = new float[Mathf.RoundToInt(duration * rate)];
            float second = barrageStart * 0.5f;
            AddChord(buffer, rate, 0.5f, second - 0.5f + 1.2f, DMajor, 0.9f, 5, 2.4f, 1.4f, 0.0025f);
            AddChord(buffer, rate, second - 0.3f, barrageStart - second + 1.5f, GMajor, 1f, 5, 1.6f, 1.4f, 0.0025f);
            AddChord(buffer, rate, barrageStart - 0.3f, climax - barrageStart + 0.9f, AMajor, 1.15f, 5, 1.8f, 0.7f, 0.003f);
            AddChord(buffer, rate, climax - 0.05f, duration - climax + 0.05f, DGrand, 1.45f, 6, 0.35f, 4.5f, 0.0035f);
            float interval = 0.5f;
            for (float time = barrageStart; time < climax - 0.2f; time += interval)
            {
                float progress = Mathf.InverseLerp(barrageStart, climax, time);
                AddHit(buffer, rate, time, Mathf.Lerp(0.25f, 0.85f, progress), 110f, 62f, 0.22f);
                interval = Mathf.Lerp(0.5f, 0.16f, progress);
            }
            AddHit(buffer, rate, climax, 1.8f, 120f, 40f, 1.1f);
            AddHit(buffer, rate, climax, 1f, 220f, 80f, 0.4f);
            float[] bells = { 587.33f, 739.99f, 880f, 1174.66f, 1479.98f };
            for (int n = 0; n < bells.Length; n++)
            {
                float phase = 0f;
                int first = Mathf.RoundToInt((climax + 0.25f + n * 0.16f) * rate);
                for (int i = first; i < buffer.Length; i++)
                {
                    float local = (i - first) / (float)rate;
                    if (local > 3f)
                        break;
                    float envelope = Mathf.Min(1f, local * 300f) * Mathf.Exp(-local * 1.5f);
                    buffer[i] += Osc(ref phase, bells[n], rate) * 0.3f * envelope;
                }
            }
            return buffer;
        }

        private static float[] BuildLaunch(int variant)
        {
            int rate = HighRate;
            float length = 1.5f;
            var buffer = new float[Mathf.RoundToInt(length * rate)];
            var random = new System.Random(31 + variant);
            float low = 0f;
            float phase = 0f;
            for (int i = 0; i < buffer.Length; i++)
            {
                float time = i / (float)rate;
                float envelope = Mathf.Min(1f, time * 18f) * Mathf.Exp(-time * 1.8f);
                low += (Noise(random) - low) * Mathf.Lerp(0.05f, 0.5f, time / length);
                float whistle = Osc(ref phase, Mathf.Lerp(420f, 1900f, time / length * (0.8f + variant * 0.25f)), rate);
                buffer[i] = (low * 1.1f + whistle * 0.12f) * envelope;
            }
            return buffer;
        }

        private static float[] BuildBoom(int variant)
        {
            int rate = HighRate;
            var buffer = new float[Mathf.RoundToInt(2.4f * rate)];
            var random = new System.Random(77 + variant);
            AddHit(buffer, rate, 0f, 1.4f, 120f - variant * 12f, 38f + variant * 4f, 0.5f + variant * 0.1f);
            float low = 0f;
            float crack = 0f;
            for (int i = 0; i < buffer.Length; i++)
            {
                float time = i / (float)rate;
                low += (Noise(random) - low) * 0.045f;
                crack += (Noise(random) - crack) * 0.55f;
                buffer[i] += low * 1.6f * Mathf.Exp(-time * 2.3f);
                buffer[i] += crack * 0.9f * Mathf.Exp(-time * 38f);
            }
            return buffer;
        }

        private static float[] BuildCrackle(int variant)
        {
            int rate = HighRate;
            var buffer = new float[Mathf.RoundToInt(1.8f * rate)];
            var random = new System.Random(101 + variant);
            int clicks = 70;
            for (int c = 0; c < clicks; c++)
            {
                float time = Mathf.Pow((float)random.NextDouble(), 1.7f) * 1.5f;
                int first = Mathf.RoundToInt(time * rate);
                float amplitude = (0.35f + (float)random.NextDouble() * 0.65f) * Mathf.Exp(-time * 1.2f);
                float tone = Mathf.Lerp(0.2f, 0.9f, (float)random.NextDouble());
                float state = 0f;
                for (int i = 0; i < 260 && first + i < buffer.Length; i++)
                {
                    state += (Noise(random) - state) * tone;
                    buffer[first + i] += state * amplitude * Mathf.Exp(-i / 55f);
                }
            }
            return buffer;
        }
    }
}

using System;
using UnityEngine;

namespace DwarfSimulator.Audio
{
    public enum GameSound : byte
    {
        StepDirt, StepStone, StepWood, StepMetal, StepWater,
        Jump, Land, BodyImpact, LootPickup, LootDrop, UpgradeInstall, UpgradeRemove,
        SeatEnter, SeatExit, CarImpact, EngineStart, EngineLoop, RollingLoop, SkidLoop, WindLoop
    }

    [Serializable]
    public sealed class SoundDefinition
    {
        public GameSound sound;
        public AudioClip[] clips;
        [Range(0f, 1f)] public float volume = 0.5f;
        public AudioBus bus = AudioBus.Effects;
        [Min(0.1f)] public float minDistance = 2f;
        [Min(1f)] public float maxDistance = 25f;
        [Range(0, 256)] public int priority = 128;

        public AudioClip Clip(ushort seed) => clips != null && clips.Length > 0 ? clips[seed % clips.Length] : null;

        // A network event carries the seed: every observer uses exactly the same variation.
        public static float Pitch(ushort seed) => 0.94f + ((seed * 40503u + 17u) & 255u) / 255f * 0.12f;
    }

    [CreateAssetMenu(menuName = "DwarfSimulator/Audio Library")]
    public sealed class AudioLibrary : ScriptableObject
    {
        public AudioClip lobbyMusic;
        [Range(0f, 1f)] public float musicGain = 0.35f;
        public string menuScene = "MenuScene";
        public SoundDefinition[] sounds;

        public SoundDefinition Get(GameSound sound)
        {
            if (sounds != null)
                foreach (var entry in sounds)
                    if (entry != null && entry.sound == sound)
                        return entry;
            return null;
        }
    }
}

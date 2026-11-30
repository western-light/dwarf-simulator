using UnityEngine;

namespace DwarfSimulator.Audio
{
    public enum FootstepSurface : byte { Dirt, Stone, Wood, Metal, Water }

    public sealed class SurfaceAudio : MonoBehaviour
    {
        public FootstepSurface surface;

        public static FootstepSurface Resolve(Collider collider)
        {
            if (!collider)
                return FootstepSurface.Dirt;
            if (collider.TryGetComponent<SurfaceAudio>(out var audio))
                return audio.surface;
            audio = collider.GetComponentInParent<SurfaceAudio>();
            if (audio)
                return audio.surface;
            if (collider is TerrainCollider)
                return FootstepSurface.Dirt;
            string name = (collider.name + " " + (collider.sharedMaterial ? collider.sharedMaterial.name : "")).ToLowerInvariant();
            if (name.Contains("wood") || name.Contains("plank") || name.Contains("timber"))
                return FootstepSurface.Wood;
            if (name.Contains("metal") || name.Contains("steel") || name.Contains("iron"))
                return FootstepSurface.Metal;
            if (name.Contains("stone") || name.Contains("brick") || name.Contains("road") || name.Contains("bridge") || name.Contains("concrete"))
                return FootstepSurface.Stone;
            if (name.Contains("water") || name.Contains("puddle"))
                return FootstepSurface.Water;
            return FootstepSurface.Dirt;
        }

        public static GameSound Step(FootstepSurface surface) => (GameSound)(byte)surface;
    }
}

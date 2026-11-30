using DwarfSimulator.Audio;
using PurrNet;
using UnityEngine;

namespace DwarfSimulator.Player
{
    public partial class Player
    {
        private readonly float[] _nextMovementSound = new float[8];

        internal void PlayMovementSound(GameSound sound, Vector3 position, float strength = 1f)
        {
            if (!isSpawned || !isOwner || IsSeated)
                return;
            ushort seed = (ushort)Random.Range(0, 65536);
            GameAudio.Play(sound, position, seed, strength);
            MovementSoundServerRpc(sound, position, seed, strength);
        }

        [ServerRpc]
        private void MovementSoundServerRpc(GameSound sound, Vector3 position, ushort seed, float strength)
        {
            int index = (int)sound;
            if (index < 0 || index >= _nextMovementSound.Length || IsSeated ||
                !float.IsFinite(strength) || !float.IsFinite(position.x) || !float.IsFinite(position.y) || !float.IsFinite(position.z) ||
                (position - transform.position).sqrMagnitude > 16f)
                return;
            // All surface variants share one budget, preventing a burst by alternating surfaces.
            int budget = index <= (int)GameSound.StepWater ? 0 : index;
            if (Time.unscaledTime < _nextMovementSound[budget])
                return;
            _nextMovementSound[budget] = Time.unscaledTime + (budget == 0 ? 0.14f : 0.2f);
            MovementSoundObserversRpc(sound, position, seed, Mathf.Clamp01(strength));
        }

        [ObserversRpc(excludeOwner: true)]
        private void MovementSoundObserversRpc(GameSound sound, Vector3 position, ushort seed, float strength)
        {
            GameAudio.Play(sound, position, seed, strength);
        }
    }
}

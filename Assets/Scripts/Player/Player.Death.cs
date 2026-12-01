using System.Collections;
using DwarfSimulator.Audio;
using PurrNet;
using UnityEngine;

namespace DwarfSimulator.Player
{
    public partial class Player
    {
        private bool _dead;
        private float _fallPeakSpeed;

        public bool IsDead => _dead;

        private void FixedUpdate()
        {
            if (!isSpawned || !isOwner || _dead || IsSeated)
            {
                _fallPeakSpeed = 0f;
                return;
            }
            float downward = -_rigidbody.linearVelocity.y;
            _fallPeakSpeed = downward > 0.5f ? Mathf.Max(_fallPeakSpeed, downward) : 0f;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!isSpawned || !isOwner || _dead || IsSeated)
                return;
            bool landed = false;
            for (int i = 0; i < collision.contactCount && !landed; i++)
                landed = collision.GetContact(i).normal.y >= PlayerDeathRules.MinLandingNormalY;
            if (!landed)
                return;
            float peak = _fallPeakSpeed;
            _fallPeakSpeed = 0f;
            if (PlayerDeathRules.IsLethalFall(peak))
                Shatter(Vector3.zero);
        }

        public void Shatter(Vector3 impactVelocity)
        {
            if (!isSpawned || _dead)
                return;
            if (isServer) ShatterServer(impactVelocity);
            else if (isOwner) RequestShatterRpc(impactVelocity);
        }

        [ServerRpc]
        private void RequestShatterRpc(Vector3 impactVelocity) => ShatterServer(impactVelocity);

        private void ShatterServer(Vector3 impactVelocity)
        {
            if (_dead || _journeyTransition || IsSeated || Time.unscaledTime < _spawnProtection)
                return;
            if (!float.IsFinite(impactVelocity.x) || !float.IsFinite(impactVelocity.y) ||
                !float.IsFinite(impactVelocity.z))
                impactVelocity = Vector3.zero;
            impactVelocity = Vector3.ClampMagnitude(impactVelocity, PlayerDeathRules.MaxShatterVelocity);
            ShatterObserversRpc(impactVelocity, (ushort)Random.Range(0, 65536));
            StartCoroutine(DeathRoutine());
        }

        [ObserversRpc(runLocally: true)]
        private void ShatterObserversRpc(Vector3 impactVelocity, ushort seed)
        {
            if (_dead || _avatar.IsBroken)
                return;
            _dead = true;
            _fallPeakSpeed = 0f;
            _rigidbody.linearVelocity = Vector3.zero;
            _rigidbody.angularVelocity = Vector3.zero;
            _rigidbody.isKinematic = true;
            _collider.enabled = false;
            Vector3 origin = transform.position + Vector3.up * 0.4f;
            _avatar.Shatter(impactVelocity, origin, PlayerDeathRules.ShatterBurst);
            GameAudio.Play(GameSound.BodyImpact, transform.position, seed, 1f);
            if (isOwner)
                GetComponent<PlayerInteract>()?.CloseForPause();
        }

        private IEnumerator DeathRoutine()
        {
            yield return new WaitForSecondsRealtime(PlayerDeathRules.ShatterDuration);
            if (!isSpawned)
                yield break;
            PrepareJourneyTransition();
            yield return RespawnRoutine();
        }

        private void Revive()
        {
            if (!_dead)
                return;
            _dead = false;
            _fallPeakSpeed = 0f;
            _avatar.Restore();
            _collider.enabled = true;
            _rigidbody.isKinematic = false;
        }
    }
}

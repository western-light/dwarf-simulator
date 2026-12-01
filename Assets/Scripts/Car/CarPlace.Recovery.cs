using System.Collections;
using System.Collections.Generic;
using DwarfSimulator.Player;
using PurrNet;
using UnityEngine;

namespace DwarfSimulator.Car
{
    public partial class CarPlace : IJourneyVehicle
    {
        private bool _recovering, _awaitingRecovery;
        private Vector3 _journeyStart;
        private Quaternion _journeyRotation;
        private bool _journeyStartSaved;

        public void RecoverJourney()
        {
            if (!isSpawned || !isServer || _recovering) return;
            ReconcileSeats();
            _recovering = true;
            _awaitingRecovery = true;
            StartCoroutine(RecoverVehicle());
        }
        private IEnumerator RecoverVehicle()
        {
            _car.Rigidbody.isKinematic = true;
            _car.enabled = false;
            var crew = new List<Player.Player>();
            foreach (var occupant in _occupants)
                if (occupant && occupant.isSpawned)
                { crew.Add(occupant); occupant.PrepareJourneyTransition(); }
            _driver.SetRemoteSteer(0); _driver.SetRemotePedals(0, 0);
            float deadline = Time.unscaledTime + 10;
            bool covered;
            do
            {
                covered = true;
                foreach (var player in crew) if (player && player.isSpawned && !player.JourneyCovered) covered = false;
                if (!covered) yield return null;
            } while (!covered && Time.unscaledTime < deadline && isSpawned);
            if (!isSpawned) yield break;
            Vector3 position = _journeyStart;
            Quaternion rotation = _journeyRotation;
            // Empty cars use the team's checkpoint too.
            foreach (var player in FindObjectsByType<Player.Player>())
                if (player.isSpawned && player.gameObject.scene == gameObject.scene && player.LastCheckpoint != 0)
                { position = player.JourneyReturnPosition(true); rotation = player.JourneyReturnRotation(true, _journeyRotation); break; }
            RecoverVehicleRpc(position, rotation);
            _car.Rigidbody.isKinematic = false;
            _car.enabled = true;
            _awaitingRecovery = false;
            _car.Rigidbody.linearVelocity = Vector3.zero;
            _car.Rigidbody.angularVelocity = Vector3.zero;
            foreach (var player in crew) if (player && player.isSpawned) player.FinishJourneyTransition();
            yield return new WaitForSecondsRealtime(3);
            _recovering = false;
        }
        [ObserversRpc(runLocally: true)]
        private void RecoverVehicleRpc(Vector3 position, Quaternion rotation)
        {
            transform.SetPositionAndRotation(position, rotation);
            _car.Rigidbody.position = position;
            _car.Rigidbody.rotation = rotation;
            if (TryGetComponent<NetworkTransform>(out var sync)) sync.ClearInterpolation(position, rotation, null);
        }
    }
}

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
        private Player.Player _lastJourneyDriver;
        private CampfireCheckpoint _recoveryCheckpoint;

        public void RecoverJourney()
        {
            if (!isSpawned || !isServer || _recovering) return;
            ReconcileSeats();
            var driver = _occupants[SeatAssignments.TopSeat];
            foreach (var occupant in _occupants)
                if (!driver && occupant && occupant.isSpawned)
                    driver = occupant;
            if (!driver) driver = _lastJourneyDriver;

            var checkpoint = driver ? CampfireCheckpoint.Find(driver.LastCheckpoint) : null;
            if (checkpoint && checkpoint.gameObject.scene != gameObject.scene)
                checkpoint = null;
            Pose destination = new Pose(_journeyStartSaved ? _journeyStart : transform.position,
                _journeyStartSaved ? _journeyRotation : transform.rotation);
            if (checkpoint && checkpoint.TryGetVehicleSpawn(transform, destination.rotation, out var spawn))
                destination = spawn;
            else checkpoint = null;
            BeginVehicleRecovery(checkpoint, destination);
        }

        public bool IsAvailableAtCheckpoint(CampfireCheckpoint checkpoint)
        {
            if (!isSpawned || !isServer || !checkpoint || checkpoint.gameObject.scene != gameObject.scene)
                return false;
            ReconcileSeats();
            if (_awaitingRecovery)
                return _recoveryCheckpoint == checkpoint;
            return !HasLivingCrew() && checkpoint.IsInVehicleParking(transform.position);
        }

        public bool TryRecoverToCheckpoint(CampfireCheckpoint checkpoint)
        {
            if (IsAvailableAtCheckpoint(checkpoint)) return true;
            if (!isSpawned || !isServer || _recovering || !checkpoint || checkpoint.gameObject.scene != gameObject.scene ||
                HasLivingCrew() || !checkpoint.TryGetVehicleSpawn(transform, transform.rotation, out var destination))
                return false;
            BeginVehicleRecovery(checkpoint, destination);
            return true;
        }

        private bool HasLivingCrew()
        {
            foreach (var occupant in _occupants)
                if (occupant && occupant.isSpawned && !occupant.IsDead)
                    return true;
            return false;
        }

        private void BeginVehicleRecovery(CampfireCheckpoint checkpoint, Pose destination)
        {
            _recovering = true;
            _awaitingRecovery = true;
            _recoveryCheckpoint = checkpoint;
            StartCoroutine(RecoverVehicle(destination));
        }

        private IEnumerator RecoverVehicle(Pose destination)
        {
            _car.Rigidbody.isKinematic = true;
            _car.enabled = false;
            var crew = new List<Player.Player>();
            foreach (var occupant in _occupants)
                if (occupant && occupant.isSpawned && !occupant.IsDead)
                {
                    crew.Add(occupant);
                    occupant.PrepareJourneyTransition();
                }
            _driver.SetRemoteSteer(0);
            _driver.SetRemotePedals(0, 0);
            float deadline = Time.unscaledTime + 10;
            bool covered;
            do
            {
                covered = true;
                foreach (var player in crew)
                    if (player && player.isSpawned && !player.JourneyCovered) covered = false;
                if (!covered) yield return null;
            } while (!covered && Time.unscaledTime < deadline && isSpawned);
            if (!isSpawned) yield break;

            // Another vehicle or player can enter the bay while the loading screen is up.
            if (_recoveryCheckpoint)
            {
                if (_recoveryCheckpoint.TryGetVehicleSpawn(transform, destination.rotation, out var rechecked))
                    destination = rechecked;
                else if (crew.Count > 0 && _journeyStartSaved)
                    destination = new Pose(_journeyStart, _journeyRotation);
                else
                    destination = new Pose(transform.position, transform.rotation);
            }

            RecoverVehicleRpc(destination.position, destination.rotation);
            _car.Rigidbody.isKinematic = false;
            _car.enabled = true;
            _awaitingRecovery = false;
            _car.Rigidbody.linearVelocity = Vector3.zero;
            _car.Rigidbody.angularVelocity = Vector3.zero;
            foreach (var player in crew)
                if (player && player.isSpawned) player.FinishJourneyTransition();
            yield return new WaitForSecondsRealtime(3);
            _recovering = false;
            _recoveryCheckpoint = null;
        }

        [ObserversRpc(runLocally: true)]
        private void RecoverVehicleRpc(Vector3 position, Quaternion rotation)
        {
            transform.SetPositionAndRotation(position, rotation);
            _car.Rigidbody.position = position;
            _car.Rigidbody.rotation = rotation;
            Physics.SyncTransforms();
            if (TryGetComponent<NetworkTransform>(out var sync)) sync.ClearInterpolation(position, rotation, null);
        }
    }
}

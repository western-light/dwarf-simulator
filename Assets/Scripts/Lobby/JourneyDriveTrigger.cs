using DwarfSimulator.Car;
using UnityEngine;

namespace DwarfSimulator.Lobby
{
    internal sealed class JourneyDriveTrigger : MonoBehaviour
    {
        private JourneyChallengeBoard _board;
        private int _stage, _part;
        private bool _jump;

        internal void Configure(JourneyChallengeBoard board, int stage, int part, bool jump)
        {
            _board = board;
            _stage = stage;
            _part = part;
            _jump = jump;
        }

        private void OnTriggerStay(Collider other)
        {
            if (!_board || !other.attachedRigidbody || !other.attachedRigidbody.TryGetComponent(out CarPlace car))
                return;

            // Wait for the center of the car so its nose does not activate the ramp early.
            float longitudinal = Vector3.Dot(car.Body.position - transform.position, transform.forward);
            if (Mathf.Abs(longitudinal) <= (_jump && _part == 0 ? 1.15f : 2.7f))
                _board.DriveThrough(car, _stage, _part, _jump, transform.forward);
        }
    }
}

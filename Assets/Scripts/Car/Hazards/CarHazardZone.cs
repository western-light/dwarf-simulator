using System.Collections.Generic;
using UnityEngine;

namespace DwarfSimulator.Car
{
    [RequireComponent(typeof(Collider))]
    public sealed class CarHazardZone : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float dragPerSecond = 1.2f;
        [SerializeField, Min(0f)] private float damagePerSecond = 0.02f;
        [SerializeField, Min(0f)] private float maxSpeed = 0f;

        private readonly Dictionary<CarPlace, int> _lastStep = new Dictionary<CarPlace, int>();

        public void Configure(float drag, float damage, float speedLimit)
        {
            dragPerSecond = drag;
            damagePerSecond = damage;
            maxSpeed = speedLimit;
        }

        private void Reset()
        {
            Collider zone = GetComponent<Collider>();
            if (zone != null)
                zone.isTrigger = true;
        }

        private void OnTriggerStay(Collider other)
        {
            if (!CarHazard.TryGetServerCar(other, out CarPlace car))
                return;
            int step = Mathf.RoundToInt(Time.fixedTime / Time.fixedDeltaTime);
            if (_lastStep.TryGetValue(car, out int last) && last == step)
                return;
            _lastStep[car] = step;

            Rigidbody body = car.Body;
            float dt = Time.fixedDeltaTime;
            if (dragPerSecond > 0f)
                body.AddForce(-body.linearVelocity * dragPerSecond, ForceMode.Acceleration);
            if (maxSpeed > 0f && body.linearVelocity.sqrMagnitude > maxSpeed * maxSpeed)
                body.linearVelocity = Vector3.ClampMagnitude(body.linearVelocity, maxSpeed);
            if (damagePerSecond > 0f)
                car.ServerDamage(damagePerSecond * dt);
        }

        private void OnTriggerExit(Collider other)
        {
            if (other.attachedRigidbody != null && other.attachedRigidbody.TryGetComponent(out CarPlace car))
                _lastStep.Remove(car);
        }
    }
}

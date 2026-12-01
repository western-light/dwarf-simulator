using System.Collections.Generic;
using UnityEngine;

namespace DwarfSimulator.Car
{
    [RequireComponent(typeof(Collider))]
    public sealed class CarLaunchPad : MonoBehaviour
    {
        [SerializeField] private Vector3 launchVelocity = new Vector3(0f, 6f, 10f);
        [SerializeField, Min(0f)] private float cooldown = 1.5f;

        private readonly Dictionary<CarPlace, float> _lastLaunch = new Dictionary<CarPlace, float>();

        private void Reset()
        {
            Collider pad = GetComponent<Collider>();
            if (pad != null)
                pad.isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!CarHazard.TryGetServerCar(other, out CarPlace car))
                return;
            if (_lastLaunch.TryGetValue(car, out float last) && Time.time - last < cooldown)
                return;
            _lastLaunch[car] = Time.time;
            car.Body.linearVelocity += transform.TransformDirection(launchVelocity);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Vector3 world = transform.TransformDirection(launchVelocity);
            Gizmos.DrawRay(transform.position, world);
        }
    }
}

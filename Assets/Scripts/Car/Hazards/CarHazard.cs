using UnityEngine;

namespace DwarfSimulator.Car
{
    internal static class CarHazard
    {
        public static bool TryGetServerCar(Collider other, out CarPlace car)
        {
            car = null;
            Rigidbody body = other.attachedRigidbody;
            if (body == null || !body.TryGetComponent(out car))
                return false;
            if (car.IsServerSimulated)
                return true;
            car = null;
            return false;
        }
    }
}

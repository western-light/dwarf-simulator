using DwarfSimulator.Car.Controller;
using UnityEngine;

namespace DwarfSimulator.Car
{
    [DisallowMultipleComponent]
    public sealed class CarHeadlights : MonoBehaviour
    {
        [SerializeField, Min(1f)] private float range = 35f;
        [SerializeField, Range(20f, 120f)] private float spotAngle = 65f;
        [SerializeField, Min(0f)] private float intensity = 8f;
        [SerializeField] private Color color = new Color(1f, 0.95f, 0.8f);

        private Light[] _lights;

        public static Vector3 FrontLocal(CarControllerBase car)
        {
            Wheel[] wheels = car.Wheels;
            if (wheels == null || wheels.Length == 0)
                return new Vector3(0f, 0.6f, 1.5f);

            Transform root = car.transform;
            float front = float.MinValue;
            float height = 0f;
            float halfWidth = 0f;
            foreach (Wheel wheel in wheels)
            {
                Vector3 local = root.InverseTransformPoint(wheel.transform.position);
                front = Mathf.Max(front, local.z);
                height += local.y;
                halfWidth = Mathf.Max(halfWidth, Mathf.Abs(local.x));
            }
            float scale = Mathf.Max(0.5f, wheels[0].WorldRadius / 0.3f);
            return new Vector3(halfWidth, height / wheels.Length + 0.45f * scale, front + 0.7f * scale);
        }

        public void Build(CarControllerBase car)
        {
            if (_lights != null)
                return;
            Vector3 front = FrontLocal(car);
            _lights = new Light[2];
            for (int i = 0; i < 2; i++)
            {
                var child = new GameObject(i == 0 ? "Headlight Left" : "Headlight Right");
                child.transform.SetParent(transform, false);
                child.transform.localPosition = new Vector3((i == 0 ? -1f : 1f) * front.x * 0.55f, front.y, front.z);
                child.transform.localRotation = Quaternion.Euler(4f, 0f, 0f);
                Light light = child.AddComponent<Light>();
                light.type = LightType.Spot;
                light.range = range;
                light.spotAngle = spotAngle;
                light.innerSpotAngle = spotAngle * 0.5f;
                light.intensity = intensity;
                light.color = color;
                light.shadows = LightShadows.None;
                light.enabled = false;
                _lights[i] = light;
            }
        }

        public void SetOn(bool on)
        {
            if (_lights == null)
                return;
            foreach (Light light in _lights)
                if (light != null)
                    light.enabled = on;
        }
    }
}

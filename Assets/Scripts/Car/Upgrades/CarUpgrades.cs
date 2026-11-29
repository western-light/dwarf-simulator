using System.Collections.Generic;
using DwarfSimulator.Car.Controller;
using UnityEngine;

namespace DwarfSimulator.Car
{
    public class CarUpgrades : MonoBehaviour
    {
        private sealed class SlotVisual
        {
            public readonly List<GameObject> Instances = new List<GameObject>();
            public readonly List<Renderer> Hidden = new List<Renderer>();
        }

        private readonly SlotVisual[] _visuals = new SlotVisual[CarUpgradeSlots.Count];
        private readonly int[] _applied = new int[CarUpgradeSlots.Count];
        private CarControllerBase _car;
        private CarCockpit _cockpit;

        public CarUpgradeStats Stats { get; private set; }

        public void Initialize(CarControllerBase car, CarCockpit cockpit)
        {
            _car = car;
            _cockpit = cockpit;
            for (int i = 0; i < _visuals.Length; i++)
            {
                _visuals[i] = new SlotVisual();
                _applied[i] = -1;
            }
        }

        public void Apply(CarLoadout loadout)
        {
            Stats = loadout.Stats();
            _car.ApplyUpgrades(Stats);

            for (int i = 0; i < CarUpgradeSlots.Count; i++)
            {
                int id = loadout.Get((CarUpgradeSlot)i);
                if (_applied[i] == id)
                    continue;
                _applied[i] = id;
                RebuildVisual((CarUpgradeSlot)i, CarUpgradeCatalog.Get(id));
            }
        }

        private void RebuildVisual(CarUpgradeSlot slot, CarUpgradeDefinition definition)
        {
            SlotVisual visual = _visuals[(int)slot];
            foreach (GameObject instance in visual.Instances)
                if (instance != null)
                    Destroy(instance);
            visual.Instances.Clear();
            foreach (Renderer renderer in visual.Hidden)
                if (renderer != null)
                    renderer.enabled = true;
            visual.Hidden.Clear();

            if (definition == null || definition.VisualPrefab == null)
                return;

            switch (slot)
            {
                case CarUpgradeSlot.Wheels:
                    foreach (Wheel wheel in _car.Wheels)
                    {
                        if (wheel.Model == null)
                            continue;
                        bool mirror = definition.MirrorOnLeftSide &&
                                      transform.InverseTransformPoint(wheel.transform.position).x < 0f;
                        Replace(visual, definition, wheel.Model, mirror);
                    }
                    break;
                case CarUpgradeSlot.SteeringWheel:
                    if (_cockpit != null && _cockpit.SteeringWheel != null)
                        Replace(visual, definition, _cockpit.SteeringWheel, false);
                    break;
                default:
                    Spawn(visual, definition, transform, false);
                    break;
            }
        }

        private void Replace(SlotVisual visual, CarUpgradeDefinition definition, Transform target, bool mirror)
        {
            foreach (Renderer renderer in target.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled)
                    continue;
                renderer.enabled = false;
                visual.Hidden.Add(renderer);
            }
            Spawn(visual, definition, target, mirror);
        }

        private static void Spawn(SlotVisual visual, CarUpgradeDefinition definition, Transform parent, bool mirror)
        {
            GameObject instance = Instantiate(definition.VisualPrefab, parent);
            foreach (Collider collider in instance.GetComponentsInChildren<Collider>())
                Destroy(collider);
            foreach (Rigidbody body in instance.GetComponentsInChildren<Rigidbody>())
                Destroy(body);

            Transform t = instance.transform;
            t.localPosition = definition.VisualPosition;
            t.localRotation = Quaternion.Euler(definition.VisualEuler) * (mirror ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity);
            t.localScale = definition.VisualScale;
            visual.Instances.Add(instance);
        }
    }
}

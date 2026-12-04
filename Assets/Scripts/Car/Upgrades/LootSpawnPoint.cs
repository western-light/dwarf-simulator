using System;
using UnityEngine;

namespace DwarfSimulator.Car
{
    public class LootSpawnPoint : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float radius;
        [SerializeField, Range(0f, 1f)] private float spawnChance = 1f;
        [SerializeField] private CarUpgradeSlot[] onlySlots = Array.Empty<CarUpgradeSlot>();

        [SerializeField] private CarUpgradeDefinition guaranteedUpgrade;

        public CarUpgradeDefinition GuaranteedUpgrade => guaranteedUpgrade;
        public float Radius => radius;
        public float SpawnChance => spawnChance;
        public bool Rolled { get; set; }

        public void Configure(Vector3 position, int upgradeId)
        {
            transform.position = position;
            guaranteedUpgrade = CarUpgradeCatalog.Get(upgradeId);
        }

        public bool Accepts(CarUpgradeDefinition definition)
        {
            if (definition == null)
                return false;
            if (onlySlots == null || onlySlots.Length == 0)
                return true;
            return Array.IndexOf(onlySlots, definition.Slot) >= 0;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.82f, 0.35f, 0.9f);
            Gizmos.DrawWireSphere(transform.position, 0.35f);
            Gizmos.DrawLine(transform.position, transform.position + Vector3.up * 1.5f);
            if (radius <= 0f)
                return;
            const int segments = 32;
            Vector3 previous = transform.position + Vector3.forward * radius;
            for (int i = 1; i <= segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                Vector3 next = transform.position + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * radius;
                Gizmos.DrawLine(previous, next);
                previous = next;
            }
        }
    }
}

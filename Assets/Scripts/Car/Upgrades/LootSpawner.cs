using System.Collections.Generic;
using PurrNet;
using UnityEngine;

namespace DwarfSimulator.Car
{
    public static class LootSpawner
    {
        private const string PrefabPath = "Upgrades/Loot";
        private const float CastHeight = 3f;
        private const float CastDistance = 12f;
        private const float RestHeight = 0.35f;
        private const float MinGroundNormal = 0.75f;
        private const float MaxAboveTerrain = 0.5f;
        private const float OccupiedDistance = 1f;
        private const int Attempts = 12;

        public static int SpawnOnPoints()
        {
            LootSpawnPoint[] points = Object.FindObjectsByType<LootSpawnPoint>();
            if (points.Length == 0)
            {
                Debug.LogWarning("No LootSpawnPoint in the scene, no loot spawned.");
                return 0;
            }
            if (CarUpgradeCatalog.Count == 0)
            {
                Debug.LogWarning("No car upgrade definition found in Resources/Upgrades, no loot spawned.");
                return 0;
            }
            LootItem prefab = Resources.Load<LootItem>(PrefabPath);
            if (prefab == null)
            {
                Debug.LogError($"Loot prefab 'Resources/{PrefabPath}' is missing.");
                return 0;
            }

            var deck = new List<int>();
            int spawned = 0;
            foreach (LootSpawnPoint point in points)
            {
                if (point.Rolled)
                    continue;
                point.Rolled = true;
                if (IsOccupied(point) || Random.value > point.SpawnChance)
                    continue;
                int id = point.GuaranteedUpgrade != null
                    ? CarUpgradeCatalog.IdOf(point.GuaranteedUpgrade) : Draw(deck, point);
                if (id == 0 || !TryFindPosition(point, out Vector3 position))
                    continue;

                float yaw = Random.Range(0f, 360f);
                LootItem loot = UnityProxy.Instantiate(prefab, position, Quaternion.Euler(0f, yaw, 0f));
                loot.ServerSwap(id);
                loot.ServerPlace(position, yaw);
                spawned++;
            }
            return spawned;
        }

        private static bool IsOccupied(LootSpawnPoint point)
        {
            float reach = point.Radius + OccupiedDistance;
            Vector3 center = point.transform.position;
            foreach (LootItem item in LootItem.All)
            {
                if (item == null || item.IsStored)
                    continue;
                Vector3 offset = item.transform.position - center;
                offset.y = 0f;
                if (offset.sqrMagnitude <= reach * reach)
                    return true;
            }
            return false;
        }

        private static int Draw(List<int> deck, LootSpawnPoint point)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                if (deck.Count == 0 || pass == 1)
                    Refill(deck);
                for (int i = deck.Count - 1; i >= 0; i--)
                {
                    if (!point.Accepts(CarUpgradeCatalog.Get(deck[i])))
                        continue;
                    int id = deck[i];
                    deck.RemoveAt(i);
                    return id;
                }
            }
            return 0;
        }

        private static void Refill(List<int> deck)
        {
            deck.Clear();
            for (int id = 1; id <= CarUpgradeCatalog.Count; id++)
                deck.Add(id);
            for (int i = deck.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (deck[i], deck[j]) = (deck[j], deck[i]);
            }
        }

        private static bool TryFindPosition(LootSpawnPoint point, out Vector3 position)
        {
            int attempts = point.Radius > 0f ? Attempts : 1;
            for (int attempt = 0; attempt < attempts; attempt++)
            {
                Vector3 origin = point.transform.position;
                if (point.Radius > 0f)
                {
                    Vector2 offset = Random.insideUnitCircle * point.Radius;
                    origin += new Vector3(offset.x, 0f, offset.y);
                }

                if (!Physics.Raycast(origin + Vector3.up * CastHeight, Vector3.down, out RaycastHit hit, CastDistance,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    if (point.Radius > 0f)
                        continue;
                    position = origin;
                    return true;
                }

                if (hit.collider.GetComponentInParent<LootItem>() != null ||
                    (point.Radius > 0f && !IsValidGround(hit)))
                    continue;

                position = hit.point + Vector3.up * RestHeight;
                return true;
            }
            position = default;
            return false;
        }

        private static bool IsValidGround(RaycastHit hit)
        {
            if (hit.normal.y < MinGroundNormal || hit.collider.attachedRigidbody != null ||
                hit.collider.GetComponentInParent<NetworkIdentity>() != null)
                return false;
            return !(hit.collider is TerrainCollider && hit.collider.TryGetComponent(out Terrain terrain) &&
                     hit.point.y - (terrain.SampleHeight(hit.point) + terrain.transform.position.y) > MaxAboveTerrain);
        }
    }
}

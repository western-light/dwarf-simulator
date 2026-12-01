using UnityEngine;

namespace DwarfSimulator.Player
{
    /// <summary>A water surface or an explicit lethal trigger. Decisions are made on the server.</summary>
    public sealed class JourneyHazard : MonoBehaviour
    {
        [SerializeField] private bool waterSurface = true;
        [SerializeField, Min(.1f)] private float depth = 15f;
        private void Awake()
        {
            if (!waterSurface) return;
            var renderer = GetComponentInChildren<Renderer>();
            if (!renderer) return;
            // Keep the tile's orientation and footprint, including non-uniform scale.
            var bounds = renderer.localBounds;
            float verticalScale = Mathf.Max(.001f, Mathf.Abs(renderer.transform.lossyScale.y));
            var volume = new GameObject("Water recovery volume");
            volume.transform.SetParent(renderer.transform, false);
            volume.transform.localPosition = new Vector3(bounds.center.x,
                bounds.max.y - (depth / 2 + .25f) / verticalScale, bounds.center.z);
            var box = volume.AddComponent<BoxCollider>();
            box.size = new Vector3(bounds.size.x, depth / verticalScale, bounds.size.z);
            box.isTrigger = true;
            var hazard = volume.AddComponent<JourneyHazard>();
            // AddComponent invokes Awake immediately; this child has no Renderer so it cannot recurse.
            hazard.waterSurface = false;
        }
        private void OnTriggerStay(Collider other)
        {
            var player = other.GetComponentInParent<Player>();
            if (player && player.isServer) { player.Kill(); return; }
            var behaviours = other.GetComponentsInParent<MonoBehaviour>();
            foreach (var behaviour in behaviours)
                if (behaviour is IJourneyVehicle vehicle) { vehicle.RecoverJourney(); return; }
        }
    }
}

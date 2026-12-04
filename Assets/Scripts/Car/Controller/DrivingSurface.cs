using UnityEngine;

namespace DwarfSimulator.Car
{
    public enum DrivingSurfaceKind : byte
    {
        Asphalt,
        Dirt,
        Snow,
        /// <summary>Meadow, scrub and slopes away from any track: slow and loose.</summary>
        Rough
    }

    [DisallowMultipleComponent]
    public sealed class DrivingSurface : MonoBehaviour
    {
        [SerializeField] private DrivingSurfaceKind surface;
        [SerializeField] private DrivingSurface snowMap;
        [SerializeField] private Vector2 origin;
        [SerializeField] private Vector2 extent;
        [SerializeField] private int resolution;
        [SerializeField] private byte[] snow = System.Array.Empty<byte>();

        public System.Predicate<Vector3> SnowAt { private get; set; }
        /// <summary>Optional: true where the ground is off any road or trail.</summary>
        public System.Predicate<Vector3> RoughAt { private get; set; }

        public void SetSurface(DrivingSurfaceKind kind, DrivingSurface terrainSnow = null)
        {
            surface = kind;
            snowMap = terrainSnow;
        }

        public void SetSnowMap(Vector2 mapOrigin, Vector2 mapExtent, int mapResolution, byte[] cells)
        {
            origin = mapOrigin;
            extent = mapExtent;
            resolution = mapResolution;
            snow = cells;
        }

        public DrivingSurfaceKind At(Vector3 point)
        {
            if (surface == DrivingSurfaceKind.Snow || SnowAt?.Invoke(point) == true || IsSnow(point) || (snowMap && snowMap.IsSnow(point)))
                return DrivingSurfaceKind.Snow;
            if (RoughAt?.Invoke(point) == true)
                return DrivingSurfaceKind.Rough;
            return surface;
        }

        private bool IsSnow(Vector3 point)
        {
            if (resolution <= 0 || snow.Length != resolution * resolution || extent.x <= 0f || extent.y <= 0f)
                return false;
            float u = (point.x - origin.x) / extent.x;
            float v = (point.z - origin.y) / extent.y;
            if (u < 0f || v < 0f || u > 1f || v > 1f)
                return false;
            int x = Mathf.Min(resolution - 1, (int)(u * resolution));
            int z = Mathf.Min(resolution - 1, (int)(v * resolution));
            return snow[z * resolution + x] != 0;
        }

        public static float GripMultiplier(DrivingSurfaceKind kind, TireTread tread)
        {
            return kind switch
            {
                DrivingSurfaceKind.Snow => tread == TireTread.Snow ? 0.96f : tread == TireTread.OffRoad ? 0.53f : 0.35f,
                DrivingSurfaceKind.Dirt => tread == TireTread.OffRoad ? 0.98f : tread == TireTread.Snow ? 0.76f : 0.64f,
                DrivingSurfaceKind.Rough => tread == TireTread.OffRoad ? 0.86f : tread == TireTread.Snow ? 0.62f : 0.5f,
                _ => 1f
            };
        }

        /// <summary>Speed lost per second on this surface (fraction of the ground speed): tall grass, bumps, stones.</summary>
        public static float Drag(DrivingSurfaceKind kind, TireTread tread) => kind switch
        {
            DrivingSurfaceKind.Rough => tread == TireTread.OffRoad ? .2f : .42f,
            _ => 0f
        };
    }
}

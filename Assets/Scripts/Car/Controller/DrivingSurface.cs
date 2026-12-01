using UnityEngine;

namespace DwarfSimulator.Car
{
    public enum DrivingSurfaceKind : byte
    {
        Asphalt,
        Dirt,
        Snow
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
            if (surface == DrivingSurfaceKind.Snow || IsSnow(point) || (snowMap && snowMap.IsSnow(point)))
                return DrivingSurfaceKind.Snow;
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
                _ => 1f
            };
        }
    }
}

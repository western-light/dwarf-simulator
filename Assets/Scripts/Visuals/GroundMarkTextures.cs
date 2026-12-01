using UnityEngine;

namespace DwarfSimulator.Visuals
{
    public static class GroundMarkTextures
    {
        private static Texture2D _tread;
        private static Texture2D _footprint;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _tread = null;
            _footprint = null;
        }

        public static Texture2D Tread()
        {
            if (_tread != null)
                return _tread;
            const int width = 32;
            const int height = 64;
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                float v = y / (float)height;
                for (int x = 0; x < width; x++)
                {
                    float u = (x + 0.5f) / width;
                    float edge = Mathf.SmoothStep(0f, 0.1f, Mathf.Min(u, 1f - u));
                    float phase = Mathf.Repeat(v * 4f + Mathf.Abs(u - 0.5f) * 1.6f, 1f);
                    float block = phase < 0.6f ? 1f : 0.8f;
                    pixels[y * width + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(edge * block * 255f));
                }
            }
            _tread = Build("Tire tread", width, height, pixels, TextureWrapMode.Repeat);
            return _tread;
        }

        public static Texture2D Footprint()
        {
            if (_footprint != null)
                return _footprint;
            const int size = 64;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    float sole = Ellipse(u, v, 0.48f, 0.66f, 0.3f, 0.3f);
                    float heel = Ellipse(u, v, 0.5f, 0.17f, 0.2f, 0.15f);
                    float coverage = Mathf.Max(sole, heel);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(coverage * 255f));
                }
            }
            _footprint = Build("Footprint", size, size, pixels, TextureWrapMode.Clamp);
            return _footprint;
        }

        private static float Ellipse(float u, float v, float cu, float cv, float ru, float rv)
        {
            float du = (u - cu) / ru;
            float dv = (v - cv) / rv;
            float distance = Mathf.Sqrt(du * du + dv * dv);
            return 1f - Mathf.SmoothStep(0.7f, 1f, distance);
        }

        private static Texture2D Build(string name, int width, int height, Color32[] pixels, TextureWrapMode wrap)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true)
            {
                name = name,
                wrapMode = wrap,
                filterMode = FilterMode.Bilinear
            };
            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }
    }
}

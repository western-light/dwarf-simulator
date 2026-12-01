using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DwarfSimulator.LowPolyWorld.Editor
{
    // Keep the vertex-color art direction: each layer contributes its average diffuse
    // color, weighted by the actual painted splatmaps at the center of each facet.
    internal sealed class LowPolyTerrainPaint
    {
        private struct TextureTint
        {
            internal Hash128 hash;
            internal Color color;
        }

        private static readonly Dictionary<Texture2D, TextureTint> Tints = new Dictionary<Texture2D, TextureTint>();
        private readonly float[,,] weights;
        private readonly Color[] colors;
        private readonly bool[] valid;
        private readonly Vector3 size;

        internal LowPolyTerrainPaint(TerrainData data)
        {
            TerrainLayer[] layers = data.terrainLayers;
            if (layers.Length == 0 || data.alphamapLayers == 0)
                return;

            size = data.size;
            weights = data.GetAlphamaps(0, 0, data.alphamapWidth, data.alphamapHeight);
            int count = Mathf.Min(layers.Length, weights.GetLength(2));
            colors = new Color[count];
            valid = new bool[count];
            for (int i = 0; i < count; i++)
            {
                TerrainLayer layer = layers[i];
                if (layer == null || layer.diffuseTexture == null)
                    continue;
                Color tint = AverageColor(layer.diffuseTexture);
                Vector4 min = layer.diffuseRemapMin;
                Vector4 max = layer.diffuseRemapMax;
                colors[i] = new Color(Mathf.Lerp(min.x, max.x, tint.r),
                    Mathf.Lerp(min.y, max.y, tint.g), Mathf.Lerp(min.z, max.z, tint.b), 1f);
                valid[i] = true;
            }
        }

        internal bool TrySample(Vector3 point, out Color color)
        {
            color = Color.black;
            if (weights == null)
                return false;

            float x = Mathf.Clamp01(point.x / Mathf.Max(size.x, 0.001f)) * (weights.GetLength(1) - 1);
            float z = Mathf.Clamp01(point.z / Mathf.Max(size.z, 0.001f)) * (weights.GetLength(0) - 1);
            int x0 = Mathf.FloorToInt(x);
            int z0 = Mathf.FloorToInt(z);
            int x1 = Mathf.Min(x0 + 1, weights.GetLength(1) - 1);
            int z1 = Mathf.Min(z0 + 1, weights.GetLength(0) - 1);
            float total = 0f;
            for (int i = 0; i < colors.Length; i++)
            {
                if (!valid[i])
                    continue;
                float weight = Mathf.Lerp(
                    Mathf.Lerp(weights[z0, x0, i], weights[z0, x1, i], x - x0),
                    Mathf.Lerp(weights[z1, x0, i], weights[z1, x1, i], x - x0), z - z0);
                color += colors[i] * weight;
                total += weight;
            }
            if (total <= 0.00001f)
                return false;
            color /= total;
            color.a = 1f;
            return true;
        }

        internal bool RequiresDetail(float u0, float v0, float u1, float v1)
        {
            if (weights == null)
                return false;
            int x0 = Mathf.Clamp(Mathf.FloorToInt(u0 * (weights.GetLength(1) - 1)), 0, weights.GetLength(1) - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt(u1 * (weights.GetLength(1) - 1)), 0, weights.GetLength(1) - 1);
            int z0 = Mathf.Clamp(Mathf.FloorToInt(v0 * (weights.GetLength(0) - 1)), 0, weights.GetLength(0) - 1);
            int z1 = Mathf.Clamp(Mathf.CeilToInt(v1 * (weights.GetLength(0) - 1)), 0, weights.GetLength(0) - 1);
            for (int layer = 0; layer < colors.Length; layer++)
            {
                if (!valid[layer])
                    continue;
                float reference = weights[z0, x0, layer];
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                        if (Mathf.Abs(weights[z, x, layer] - reference) > 0.1f)
                            return true;
            }
            return false;
        }

        private static Color AverageColor(Texture2D texture)
        {
            Hash128 hash = texture.imageContentsHash;
            if (Tints.TryGetValue(texture, out TextureTint cached) && cached.hash == hash)
                return cached.color;

            Color sum = Color.black;
            if (texture.isReadable)
            {
                // Sample a small, evenly distributed grid instead of allocating the full texture.
                const int samples = 16;
                for (int y = 0; y < samples; y++)
                    for (int x = 0; x < samples; x++)
                        sum += texture.GetPixelBilinear((x + 0.5f) / samples, (y + 0.5f) / samples);
                sum /= samples * samples;
            }
            else if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
            {
                // Imported Terrain textures usually have Read/Write disabled. Read back only
                // a thumbnail; never change texture import settings just to convert a Terrain.
                RenderTexture previous = RenderTexture.active;
                RenderTexture small = RenderTexture.GetTemporary(16, 16, 0,
                    RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Texture2D copy = null;
                try
                {
                    Graphics.Blit(texture, small);
                    RenderTexture.active = small;
                    copy = new Texture2D(16, 16, TextureFormat.RGBA32, false);
                    copy.ReadPixels(new Rect(0, 0, 16, 16), 0, 0);
                    foreach (Color pixel in copy.GetPixels())
                        sum += pixel;
                    sum /= 256f;
                }
                finally
                {
                    RenderTexture.active = previous;
                    RenderTexture.ReleaseTemporary(small);
                    if (copy != null)
                        Object.DestroyImmediate(copy);
                }
            }
            else
            {
                // No GPU is available in a headless editor. Do not cache this fallback.
                return Color.white;
            }
            sum.a = 1f;
            Tints[texture] = new TextureTint { hash = hash, color = sum };
            return sum;
        }
    }
}

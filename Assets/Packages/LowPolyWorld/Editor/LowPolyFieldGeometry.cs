using System.Collections.Generic;
using UnityEngine;

namespace DwarfSimulator.LowPolyWorld.Editor
{
    internal static class LowPolyFieldGeometry
    {
        internal static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
        internal static Vector2 XZ(Vector3 point) => new Vector2(point.x, point.z);

        internal static bool TryTriangulate(List<Vector2> polygon, out List<int> triangles, out string message)
        {
            triangles = new List<int>();
            message = null;
            if (polygon.Count < 3 || polygon.Count > 128)
            {
                message = "Le contour doit contenir entre 3 et 128 points.";
                return false;
            }
            float area = 0f;
            for (int i = 0; i < polygon.Count; i++)
            {
                Vector2 a = polygon[i];
                Vector2 b = polygon[(i + 1) % polygon.Count];
                if (!Finite(a.x) || !Finite(a.y) || (b - a).sqrMagnitude < 0.0001f)
                {
                    message = "Deux points du contour sont superposes, ou un point est invalide.";
                    return false;
                }
                area += Cross(a, b);
                for (int j = i + 1; j < polygon.Count; j++)
                {
                    if (j == i + 1 || (i == 0 && j == polygon.Count - 1))
                        continue;
                    if (SegmentsIntersect(a, b, polygon[j], polygon[(j + 1) % polygon.Count]))
                    {
                        message = "Le contour se croise. Deplace ou supprime un point pour former une seule parcelle.";
                        return false;
                    }
                }
            }
            if (Mathf.Abs(area) < 0.01f)
            {
                message = "Le contour est trop petit ou ses points sont alignes.";
                return false;
            }

            var remaining = new List<int>(polygon.Count);
            for (int i = 0; i < polygon.Count; i++)
                remaining.Add(area > 0 ? i : polygon.Count - 1 - i);
            while (remaining.Count > 3)
            {
                bool found = false;
                for (int i = 0; i < remaining.Count; i++)
                {
                    int a = remaining[(i + remaining.Count - 1) % remaining.Count];
                    int b = remaining[i];
                    int c = remaining[(i + 1) % remaining.Count];
                    float turn = Cross(polygon[b] - polygon[a], polygon[c] - polygon[b]);
                    if (Mathf.Abs(turn) < 0.00001f)
                    {
                        remaining.RemoveAt(i);
                        found = true;
                        break;
                    }
                    if (turn < 0)
                        continue;
                    bool contains = false;
                    foreach (int point in remaining)
                        if (point != a && point != b && point != c &&
                            InTriangle(polygon[point], polygon[a], polygon[b], polygon[c]))
                        {
                            contains = true;
                            break;
                        }
                    if (contains)
                        continue;
                    triangles.Add(a);
                    triangles.Add(b);
                    triangles.Add(c);
                    remaining.RemoveAt(i);
                    found = true;
                    break;
                }
                if (!found)
                {
                    message = "Impossible de fermer ce contour. Ecarte les points trop proches.";
                    return false;
                }
            }
            triangles.AddRange(remaining);
            return true;
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        private static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c) =>
            Cross(b - a, p - a) >= -0.00001f && Cross(c - b, p - b) >= -0.00001f &&
            Cross(a - c, p - c) >= -0.00001f;

        private static bool SegmentsIntersect(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            float abC = Cross(b - a, c - a);
            float abD = Cross(b - a, d - a);
            float cdA = Cross(d - c, a - c);
            float cdB = Cross(d - c, b - c);
            if (abC * abD < 0f && cdA * cdB < 0f)
                return true;
            return (Mathf.Abs(abC) < 0.00001f && OnSegment(c, a, b)) ||
                (Mathf.Abs(abD) < 0.00001f && OnSegment(d, a, b)) ||
                (Mathf.Abs(cdA) < 0.00001f && OnSegment(a, c, d)) ||
                (Mathf.Abs(cdB) < 0.00001f && OnSegment(b, c, d));
        }

        private static bool OnSegment(Vector2 p, Vector2 a, Vector2 b) =>
            p.x >= Mathf.Min(a.x, b.x) - 0.00001f && p.x <= Mathf.Max(a.x, b.x) + 0.00001f &&
            p.y >= Mathf.Min(a.y, b.y) - 0.00001f && p.y <= Mathf.Max(a.y, b.y) + 0.00001f;

        internal static bool Contains(List<Vector2> polygon, Vector2 point)
        {
            bool inside = false;
            for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
            {
                Vector2 a = polygon[i];
                Vector2 b = polygon[j];
                if ((a.y > point.y) != (b.y > point.y) &&
                    point.x < (b.x - a.x) * (point.y - a.y) / (b.y - a.y) + a.x)
                    inside = !inside;
            }
            return inside;
        }

        internal static float DistanceToBoundary(List<Vector2> polygon, Vector2 point)
        {
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < polygon.Count; i++)
                nearest = Mathf.Min(nearest, DistanceToSegment(point, polygon[i], polygon[(i + 1) % polygon.Count]));
            return nearest;
        }

        internal static float DistanceToSegment(Vector2 point, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(point - a, ab) / Mathf.Max(ab.sqrMagnitude, 0.000001f));
            return Vector2.Distance(point, a + ab * t);
        }

        // Clip in the horizontal plane while interpolating the original ground height.
        internal static int Clip(Vector3[] input, int count, Vector3[] output, Vector2 normal, float offset)
        {
            if (count == 0)
                return 0;
            int written = 0;
            Vector3 previous = input[count - 1];
            float last = Vector2.Dot(XZ(previous), normal) - offset;
            for (int i = 0; i < count; i++)
            {
                Vector3 point = input[i];
                float current = Vector2.Dot(XZ(point), normal) - offset;
                if ((last < 0f && current > 0f) || (last > 0f && current < 0f))
                    output[written++] = Vector3.Lerp(previous, point, last / (last - current));
                if (current >= 0f)
                    output[written++] = point;
                previous = point;
                last = current;
            }
            return written;
        }
    }
}

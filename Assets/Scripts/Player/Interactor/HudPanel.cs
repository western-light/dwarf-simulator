using UnityEngine;
using UnityEngine.UI;

namespace DwarfSimulator.Player.Interactor
{
    /// <summary>Small, consistent rounded corners without stretching a menu sprite.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class HudPanel : MaskableGraphic
    {
        public float Radius = 7, Stroke = 1;
        public Color StrokeColor = new(.8f, .85f, .83f, .16f);
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect bounds = rectTransform.rect;
            const int cornerSteps = 6;
            const int count = 4 * (cornerSteps + 1);
            float r = Mathf.Min(Radius, Mathf.Min(bounds.width, bounds.height) * .5f);
            vh.AddVert(bounds.center, color, Vector2.zero);
            for (int i = 0; i < count; i++)
            {
                int corner = i / (cornerSteps + 1);
                float angle = (corner * 90f + (i % (cornerSteps + 1)) * 90f / cornerSteps) * Mathf.Deg2Rad;
                Vector2 direction = new(Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 origin = new(corner is 0 or 3 ? bounds.xMax - r : bounds.xMin + r,
                    corner < 2 ? bounds.yMax - r : bounds.yMin + r);
                vh.AddVert(origin + direction * r, Stroke > 0 ? StrokeColor : color, Vector2.zero);
                vh.AddVert(origin + direction * Mathf.Max(0, r - Stroke), color, Vector2.zero);
            }
            for (int i = 0; i < count; i++)
            {
                int a = 1 + 2 * i, b = 1 + 2 * ((i + 1) % count);
                vh.AddTriangle(0, a + 1, b + 1);
                vh.AddTriangle(a, b, b + 1);
                vh.AddTriangle(a, b + 1, a + 1);
            }
        }
        public void Style(Color fill, Color border)
        { color = fill; StrokeColor = border; SetVerticesDirty(); }
    }
}

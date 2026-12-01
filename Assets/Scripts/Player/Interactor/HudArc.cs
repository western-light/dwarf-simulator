using UnityEngine;
using UnityEngine.UI;

namespace DwarfSimulator.Player.Interactor
{
    /// <summary>Resolution independent annular sector, with no imported texture.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class HudArc : MaskableGraphic
    {
        public float StartAngle, Sweep = 360f, Inner = .68f;
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            float radius = Mathf.Min(rectTransform.rect.width, rectTransform.rect.height) * .5f;
            Vector2 center = rectTransform.rect.center;
            int steps = Mathf.Max(2, Mathf.CeilToInt(Mathf.Abs(Sweep) / 4f));
            for (int i = 0; i <= steps; i++)
            {
                float a = (StartAngle + Sweep * i / steps) * Mathf.Deg2Rad;
                var direction = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
                vh.AddVert(center + direction * radius * Inner, color, Vector2.zero);
                vh.AddVert(center + direction * radius, color, Vector2.zero);
                if (i == 0) continue;
                int n = i * 2;
                vh.AddTriangle(n - 2, n - 1, n + 1);
                vh.AddTriangle(n - 2, n + 1, n);
            }
        }
    }
}

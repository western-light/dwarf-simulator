using UnityEngine;
using UnityEngine.UI;

namespace DwarfSimulator.Player.Interactor
{
    public enum HudGlyph { Interact, Steering, Pedals, Seat, Exit, Upgrade }
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class HudSymbol : MaskableGraphic
    {
        public HudGlyph Glyph;
        private VertexHelper _mesh;
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            _mesh = mesh; mesh.Clear();
            switch (Glyph)
            {
                case HudGlyph.Steering:
                    Circle(Vector2.zero, 12); Circle(Vector2.zero, 2);
                    Line(Vector2.zero, new Vector2(-10, 5)); Line(Vector2.zero, new Vector2(10, 5)); Line(Vector2.zero, new Vector2(0, -11)); break;
                case HudGlyph.Pedals:
                    Line(new Vector2(-8, -8), new Vector2(-6, 9), 6); Line(new Vector2(5, -8), new Vector2(7, 9), 6);
                    Line(new Vector2(-11, -12), new Vector2(11, -12)); break;
                case HudGlyph.Seat:
                    Line(new Vector2(-8, 10), new Vector2(-8, -4), 5); Line(new Vector2(-8, -4), new Vector2(10, -4), 5);
                    Line(new Vector2(-7, -6), new Vector2(-7, -12)); Line(new Vector2(8, -6), new Vector2(8, -12)); break;
                case HudGlyph.Exit:
                    Line(new Vector2(0, 12), new Vector2(-11, 12)); Line(new Vector2(-11, 12), new Vector2(-11, -12));
                    Line(new Vector2(-11, -12), new Vector2(0, -12)); Line(new Vector2(-3, 0), new Vector2(13, 0));
                    Line(new Vector2(7, 6), new Vector2(13, 0)); Line(new Vector2(7, -6), new Vector2(13, 0)); break;
                case HudGlyph.Upgrade:
                    Line(new Vector2(-10, -10), new Vector2(6, 6), 5);
                    Line(new Vector2(1, 10), new Vector2(1, 4)); Line(new Vector2(1, 4), new Vector2(8, 2));
                    Line(new Vector2(8, 2), new Vector2(12, 8)); Circle(new Vector2(-10, -10), 3); break;
                default:
                    Line(new Vector2(-10, 8), new Vector2(10, 8)); Line(new Vector2(10, 8), new Vector2(10, -10));
                    Line(new Vector2(10, -10), new Vector2(-10, -10)); Line(new Vector2(-10, -10), new Vector2(-10, 8));
                    Line(new Vector2(0, 8), new Vector2(0, 1)); break;
            }
        }
        private void Circle(Vector2 center, float radius)
        {
            Vector2 previous = center + Vector2.right * radius;
            for (int i = 1; i <= 32; i++)
            {
                float angle = i * Mathf.PI * 2 / 32;
                Vector2 next = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                Line(previous, next); previous = next;
            }
        }
        private void Line(Vector2 a, Vector2 b, float width = 2)
        {
            float scale = Mathf.Min(rectTransform.rect.width, rectTransform.rect.height) / 32;
            a = a * scale + rectTransform.rect.center; b = b * scale + rectTransform.rect.center;
            Vector2 normal = new Vector2(-(b - a).y, (b - a).x).normalized * width * scale / 2;
            int n = _mesh.currentVertCount;
            _mesh.AddVert(a - normal, color, Vector2.zero); _mesh.AddVert(a + normal, color, Vector2.zero);
            _mesh.AddVert(b + normal, color, Vector2.zero); _mesh.AddVert(b - normal, color, Vector2.zero);
            _mesh.AddTriangle(n, n + 1, n + 2); _mesh.AddTriangle(n, n + 2, n + 3);
        }
    }
}

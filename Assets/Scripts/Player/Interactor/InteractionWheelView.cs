using DwarfSimulator.UI;
using TMPro;
using UnityEngine;

namespace DwarfSimulator.Player.Interactor
{
    /// <summary>A single ring: every visible action occupies one clockwise sector.</summary>
    public sealed class InteractionWheelView : MonoBehaviour
    {
        public const float Diameter = 520;
        private JourneyHud _hud;
        private RectTransform _segments, _pointer;
        private HudArc[] _fills = System.Array.Empty<HudArc>();
        private HudArc[] _rims = System.Array.Empty<HudArc>();
        private HudSymbol[] _icons = System.Array.Empty<HudSymbol>();
        private TextMeshProUGUI[] _labels = System.Array.Empty<TextMeshProUGUI>();
        private TextMeshProUGUI _title, _detail, _confirm, _choose;
        private JourneyHud.Keycap _confirmKey, _cancelKey;

        public void Build(JourneyHud hud)
        {
            _hud = hud;
            MenuTheme.Draw((RectTransform)transform, null, new Color(.035f, .025f, .015f, .64f));
            _segments = Center("Wheel sectors", transform, Vector2.zero, Vector2.one * Diameter);
            Arc("Outer circle", transform, Diameter + 8, .992f, new Color(.84f, .73f, .54f, .7f));
            Arc("Hub", transform, 248, 0, new Color(.10f, .075f, .05f, .98f));
            Arc("Inner circle", transform, 250, .988f, new Color(.84f, .73f, .54f, .45f));
            _pointer = Center("Selected direction", transform, Vector2.zero, Vector2.one * 10);
            var dot = _pointer.gameObject.AddComponent<HudArc>();
            dot.Inner = 0; dot.color = JourneyHud.Gold; dot.raycastTarget = false;

            _title = CenterText("Action", transform, new Vector2(0, 64), new Vector2(196, 50), 22, JourneyHud.Cream);
            _title.fontStyle = FontStyles.Bold;
            _detail = CenterText("Short detail", transform, new Vector2(0, -1), new Vector2(188, 62), 15, JourneyHud.Muted);
            var confirm = Center("Confirm", transform, new Vector2(0, -71), new Vector2(145, 36));
            _confirmKey = _hud.Key(confirm, "Interact", Vector2.zero, 38, 36);
            _confirm = _hud.Text(confirm, "Release", "Release", 15, new Vector2(49, -4), new Vector2(98, 30), JourneyHud.Gold);
            _confirm.alignment = TextAlignmentOptions.MidlineLeft;

            _choose = CenterText("Choose hint", transform, new Vector2(0, -289), new Vector2(230, 25), 15, JourneyHud.Cream);
            var cancel = Center("Cancel", transform, new Vector2(0, -325), new Vector2(116, 28));
            _cancelKey = _hud.KeyLabel(cancel, "RMB", Vector2.zero, 43, 28);
            var cancelText = _hud.Text(cancel, "Cancel hint", "Cancel", 15, new Vector2(54, -3), new Vector2(70, 24), JourneyHud.Cream);
            cancelText.alignment = TextAlignmentOptions.MidlineLeft;
        }

        public void Present(InteractionPresentation[] actions, string[] reasons, int selected)
        {
            if (_fills.Length != actions.Length) Rebuild(actions.Length);
            for (int i = 0; i < actions.Length; i++)
            {
                bool active = i == selected;
                bool available = reasons[i] == null;
                _fills[i].color = active ? available ? new Color(.38f, .25f, .105f, .98f) : new Color(.24f, .15f, .11f, .98f)
                    : new Color(.12f, .095f, .065f, .97f);
                _rims[i].color = active ? available ? JourneyHud.Gold : JourneyHud.Danger : new Color(.5f, .41f, .28f, .35f);
                _icons[i].Glyph = actions[i].Glyph;
                _icons[i].color = active ? JourneyHud.Gold : available ? JourneyHud.Cream : new Color(.51f, .48f, .42f);
                _icons[i].SetVerticesDirty();
                _labels[i].text = actions[i].ShortTitle ?? actions[i].Title;
                _labels[i].color = active ? JourneyHud.Gold : available ? JourneyHud.Cream : new Color(.61f, .57f, .5f);
                _labels[i].fontStyle = active ? FontStyles.Bold : FontStyles.Normal;
            }
            if (selected < 0 || selected >= actions.Length) return;
            _title.text = actions[selected].Title;
            _detail.text = reasons[selected] ?? actions[selected].Detail;
            _detail.color = reasons[selected] == null ? JourneyHud.Muted : JourneyHud.Danger;
            _confirm.text = reasons[selected] == null ? "Release" : "Unavailable";
            _confirm.color = reasons[selected] == null ? JourneyHud.Gold : JourneyHud.Muted;
            _confirmKey.SetAction("Interact");
            _cancelKey.Text.text = HudInput.Gamepad ? UnityEngine.InputSystem.Gamepad.current?.buttonEast.displayName ?? "B" : "RMB";
            _choose.text = HudInput.Gamepad ? "Move stick to choose" : "Move mouse to choose";
            float angle = selected * 360f / actions.Length * Mathf.Deg2Rad;
            _pointer.anchoredPosition = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * 126;
        }

        private void Rebuild(int count)
        {
            foreach (Transform child in _segments) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
            _fills = new HudArc[count]; _rims = new HudArc[count];
            _icons = new HudSymbol[count]; _labels = new TextMeshProUGUI[count];
            if (count == 0) return;
            float sweep = 360f / count;
            for (int i = 0; i < count; i++)
            {
                float angle = i * sweep;
                _fills[i] = Arc("Sector " + i, _segments, Diameter, .495f, Color.white);
                _fills[i].StartAngle = angle - sweep / 2 + 1.2f;
                _fills[i].Sweep = sweep - 2.4f;
                _rims[i] = Arc("Sector rim " + i, _segments, Diameter, .982f, Color.white);
                _rims[i].StartAngle = _fills[i].StartAngle;
                _rims[i].Sweep = _fills[i].Sweep;
                Vector2 position = new Vector2(Mathf.Sin(angle * Mathf.Deg2Rad), Mathf.Cos(angle * Mathf.Deg2Rad)) * 196;
                var icon = Center("Action icon " + i, _segments, position + Vector2.up * 18, new Vector2(28, 28));
                _icons[i] = icon.gameObject.AddComponent<HudSymbol>();
                _icons[i].raycastTarget = false;
                _labels[i] = CenterText("Action label " + i, _segments, position - Vector2.up * 19,
                    new Vector2(count >= 8 ? 100 : 112, 42), count >= 8 ? 15 : 17, JourneyHud.Cream);
            }
        }

        private static RectTransform Center(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var rect = MenuTheme.Rect(name, parent);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.sizeDelta = size; rect.anchoredPosition = position;
            return rect;
        }
        private static HudArc Arc(string name, Transform parent, float diameter, float inner, Color color)
        {
            var arc = Center(name, parent, Vector2.zero, Vector2.one * diameter).gameObject.AddComponent<HudArc>();
            arc.Inner = inner; arc.color = color; arc.raycastTarget = false;
            return arc;
        }
        private TextMeshProUGUI CenterText(string name, Transform parent, Vector2 position, Vector2 size, float fontSize, Color color)
        {
            var text = _hud.Text(parent, name, "", fontSize, Vector2.zero, size, color);
            text.rectTransform.anchorMin = text.rectTransform.anchorMax = text.rectTransform.pivot = new Vector2(.5f, .5f);
            text.rectTransform.anchoredPosition = position;
            text.alignment = TextAlignmentOptions.Center;
            return text;
        }
    }
}

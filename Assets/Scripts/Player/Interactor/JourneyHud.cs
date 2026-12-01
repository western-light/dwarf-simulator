using System.Collections.Generic;
using DwarfSimulator.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DwarfSimulator.Player.Interactor
{
    public sealed class JourneyHud : MonoBehaviour
    {
        public static readonly Color Ink = new(.10f, .075f, .05f, .92f);
        public static readonly Color Gold = new(1f, .76f, .4f);
        public static readonly Color Cream = new(.97f, .93f, .84f);
        public static readonly Color Muted = new(.74f, .70f, .62f);
        public static readonly Color Danger = new(1f, .4f, .32f);
        private MenuTheme _theme;
        private CanvasScaler _scaler;
        private CanvasGroup _visibility;
        private RectTransform _safe, _context, _role, _carry, _crewRoot, _toast, _wheel;
        private TextMeshProUGUI _objective, _crew, _target, _action, _help, _roleTitle, _speed, _visionLabel, _warning, _carryTitle, _carryDetail, _toastText;
        private Image _vision, _hold;
        private HudArc _reticle;
        private Keycap _interactKey, _control1, _control2, _exitKey, _dropKey;
        private TextMeshProUGUI _controlLabel1, _controlLabel2, _exitLabel, _dropLabel;
        private readonly List<Keycap> _keys = new();
        private float _toastUntil;
        private Rect _lastSafe;
        public RectTransform WheelRoot => _wheel;
        public MenuTheme Theme => _theme;

        public sealed class Keycap
        {
            public RectTransform Root;
            public TextMeshProUGUI Text;
            public string Action;
            public void SetAction(string action) { Action = action; Text.text = HudInput.Key(action); }
        }

        public void Build()
        {
            _theme = Resources.Load<MenuTheme>("DwarfMenuTheme");
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 20;
            _scaler = gameObject.AddComponent<CanvasScaler>();
            _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            _scaler.referenceResolution = new Vector2(1280, 720);
            FitScale();
            _visibility = gameObject.AddComponent<CanvasGroup>();
            _visibility.blocksRaycasts = false;
            _visibility.interactable = false;
            _safe = MenuTheme.Rect("Safe area", transform);
            MenuTheme.Stretch(_safe, 0, 0, 0, 0);

            var objective = Card("Journey", _safe, new Vector2(0, 1), new Vector2(28, -28), new Vector2(324, 76));
            Panel(objective).Stroke = 0;
            var rule = At("Objective accent", objective, new Vector2(0, -8), new Vector2(3, 60));
            MenuTheme.Draw(rule, null, Gold);
            var title = Text(objective, "Destination", "REACH THE BEACH", 20, new Vector2(18, -12), new Vector2(290, 26), Cream);
            title.fontStyle = FontStyles.Bold;
            _objective = Text(objective, "Checkpoint", "Find a campfire", 14,
                new Vector2(18, -42), new Vector2(290, 30), Muted);
            _crewRoot = Card("Crew", _safe, Vector2.one, new Vector2(-28, -28), new Vector2(220, 76));
            _crew = Text(_crewRoot, "Crew roles", "", 15, new Vector2(14, -13), new Vector2(192, 52), Cream);

            // The key is a real UI object, separate from the action's text.
            _context = MenuTheme.Rect("Interaction prompt", _safe);
            _context.anchorMin = _context.anchorMax = new Vector2(.5f, .39f);
            _context.sizeDelta = new Vector2(360, 84);
            _interactKey = Key(_context, "Interact", new Vector2(0, -19), 44, 44);
            _target = Text(_context, "Target", "", 13, new Vector2(60, -3), new Vector2(298, 20), Muted);
            _action = Text(_context, "Action", "", 22, new Vector2(60, -22), new Vector2(298, 29), Cream);
            _action.fontStyle = FontStyles.Bold;
            _help = Text(_context, "Hold help", "", 15, new Vector2(60, -54), new Vector2(298, 26), Cream);
            _hold = Bar(_context, "Hold progress", new Vector2(0, -70), new Vector2(44, 3), Gold);

            _role = Card("Driving", _safe, Vector2.right, new Vector2(-28, 28), new Vector2(280, 190));
            _roleTitle = Text(_role, "Role", "", 14, new Vector2(16, -14), new Vector2(150, 22), Gold);
            _speed = Text(_role, "Speed", "", 32, new Vector2(172, -10), new Vector2(94, 40), Cream);
            _speed.alignment = TextAlignmentOptions.Right;
            _visionLabel = Text(_role, "Vision", "", 15, new Vector2(16, -48), new Vector2(248, 23), Cream);
            var track = At("Vision track", _role, new Vector2(16, -76), new Vector2(248, 5));
            MenuTheme.Draw(track, null, new Color(.22f, .27f, .28f));
            _vision = Bar(track, "Clarity", Vector2.zero, new Vector2(248, 5), Gold);
            _control1 = Key(_role, "SteerLeft", new Vector2(16, -95), 31, 29);
            _control2 = Key(_role, "SteerRight", new Vector2(140, -95), 31, 29);
            _controlLabel1 = Text(_role, "Control one", "", 14, new Vector2(54, -102), new Vector2(80, 24), Cream);
            _controlLabel2 = Text(_role, "Control two", "", 14, new Vector2(178, -102), new Vector2(86, 24), Cream);
            _exitKey = Key(_role, "Jump", new Vector2(16, -139), 54, 27);
            _exitLabel = Text(_role, "Exit label", "Exit", 14, new Vector2(80, -145), new Vector2(170, 24), Muted);
            _warning = Text(_safe, "Crew warning", "", 16, Vector2.zero, new Vector2(480, 50), Gold);
            _warning.rectTransform.anchorMin = _warning.rectTransform.anchorMax = new Vector2(.5f, 0);
            _warning.rectTransform.pivot = new Vector2(.5f, 0);
            _warning.rectTransform.anchoredPosition = new Vector2(0, 28);
            _warning.alignment = TextAlignmentOptions.Center;

            _carry = Card("Carried upgrade", _safe, Vector2.zero, new Vector2(28, 28), new Vector2(290, 126));
            _carryTitle = Text(_carry, "Item name", "", 19, new Vector2(16, -12), new Vector2(258, 27), Cream);
            _carryTitle.fontStyle = FontStyles.Bold;
            _carryDetail = Text(_carry, "Item detail", "", 14, new Vector2(16, -44), new Vector2(258, 38), Muted);
            _dropKey = Key(_carry, "Crouch", new Vector2(16, -90), 32, 25);
            _dropLabel = Text(_carry, "Drop label", "Drop item", 14, new Vector2(58, -95), new Vector2(210, 24), Cream);
            _toast = Card("Notification", _safe, new Vector2(.5f, 1), new Vector2(0, -112), new Vector2(500, 70));
            _toastText = Text(_toast, "Message", "", 18, new Vector2(18, -12), new Vector2(464, 46), Cream);
            _toastText.alignment = TextAlignmentOptions.Center;
            _toast.gameObject.SetActive(false);
            var dot = MenuTheme.Rect("Aim", _safe);
            dot.sizeDelta = new Vector2(4, 4);
            _reticle = dot.gameObject.AddComponent<HudArc>();
            _reticle.Inner = 0; _reticle.color = Cream; _reticle.raycastTarget = false;
            _wheel = MenuTheme.Rect("Interaction wheel", _safe);
            MenuTheme.Stretch(_wheel, 0, 0, 0, 0);
            _wheel.gameObject.SetActive(false);
            _context.gameObject.SetActive(false);
            _role.gameObject.SetActive(false);
            _carry.gameObject.SetActive(false);
        }

        private void FitScale() => _scaler.matchWidthOrHeight = Screen.width >= Screen.height * (1280f / 720f) ? 1f : 0f;
        public static HudPanel Panel(RectTransform rect) => rect.GetComponent<HudPanel>();
        public RectTransform Card(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var rect = MenuTheme.Rect(name, parent);
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = position; rect.sizeDelta = size;
            var panel = rect.gameObject.AddComponent<HudPanel>();
            panel.color = Ink; panel.raycastTarget = false;
            return rect;
        }
        public static RectTransform At(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var rect = MenuTheme.Rect(name, parent);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = position; rect.sizeDelta = size;
            return rect;
        }
        public TextMeshProUGUI Text(Transform parent, string name, string value, float size, Vector2 position, Vector2 dimensions, Color color)
        {
            var text = At(name, parent, position, dimensions).gameObject.AddComponent<TextMeshProUGUI>();
            text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = size; text.color = color; text.text = value;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.raycastTarget = false;
            text.outlineColor = new Color(0, 0, 0, .6f); text.outlineWidth = .12f;
            return text;
        }
        public Keycap Key(Transform parent, string action, Vector2 position, float width = 40, float height = 36)
        {
            var key = KeyLabel(parent, HudInput.Key(action), position, width, height);
            key.Action = action;
            return key;
        }
        public Keycap KeyLabel(Transform parent, string label, Vector2 position, float width = 40, float height = 36)
        {
            var shadow = At("Key " + label, parent, position, new Vector2(width, height));
            var basePanel = shadow.gameObject.AddComponent<HudPanel>();
            basePanel.Radius = 4; basePanel.Stroke = 1; basePanel.color = new Color(.37f, .31f, .22f);
            basePanel.StrokeColor = new Color(.04f, .025f, .01f, 1); basePanel.raycastTarget = false;
            var face = At("Face", shadow, Vector2.zero, new Vector2(width, height - 4));
            var front = face.gameObject.AddComponent<HudPanel>();
            front.Radius = 4; front.Stroke = 1; front.color = Cream;
            front.StrokeColor = Color.white; front.raycastTarget = false;
            var text = Text(face, "Binding", label, height > 35 ? 21 : 13, new Vector2(2, 0), new Vector2(width - 4, height - 4), new Color(.12f, .08f, .04f, 1));
            text.alignment = TextAlignmentOptions.Center; text.fontStyle = FontStyles.Bold; text.outlineWidth = 0;
            text.enableAutoSizing = true; text.fontSizeMin = 9; text.fontSizeMax = text.fontSize;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            var cap = new Keycap { Root = shadow, Text = text };
            _keys.Add(cap);
            return cap;
        }
        private static Image Bar(Transform parent, string name, Vector2 position, Vector2 size, Color color) =>
            MenuTheme.Draw(At(name, parent, position, size), null, color);

        public void Present(Player actor, Interactable target, float hold, bool wheel, JourneyHudData data)
        {
            _visibility.alpha = LocalGameplayInput.Blocked || GameLoadingScreen.Current ? 0f : 1f;
            if (Screen.width > 0 && Screen.height > 0 && _lastSafe != Screen.safeArea)
            {
                _lastSafe = Screen.safeArea; FitScale();
                _safe.anchorMin = new Vector2(_lastSafe.xMin / Screen.width, _lastSafe.yMin / Screen.height);
                _safe.anchorMax = new Vector2(_lastSafe.xMax / Screen.width, _lastSafe.yMax / Screen.height);
            }
            foreach (var key in _keys) if (key.Action != null && key.Root.gameObject.activeInHierarchy) key.Text.text = HudInput.Key(key.Action);
            _reticle.gameObject.SetActive(!wheel && !actor.IsSeated);
            _reticle.color = target ? Gold : Cream;
            _context.gameObject.SetActive(target && !wheel);
            if (target && !wheel)
            {
                int index = target.DefaultChoice(actor);
                var presenter = target.GetComponent<IInteractionPresentation>();
                string action = index >= 0 ? presenter != null ? presenter.DescribeChoice(index, actor).Title.Replace("\n", " ") : target.ChoiceName(index, actor) : "Open wheel";
                _target.text = actor.IsSeated ? "VEHICLE" : target.DisplayName.ToUpperInvariant();
                _action.text = action;
                _help.text = actor.IsSeated || target.GetComponent<IJourneyHudSource>() != null ? "Hold for wheel" : "Hold for details";
                _hold.rectTransform.sizeDelta = new Vector2(44 * Mathf.Clamp01(hold), 3);
            }
            _crewRoot.gameObject.SetActive(data.VehicleKnown && !wheel);
            _crew.text = $"<color=#AEBABA>STEERING</color>   {(data.DriverPresent ? data.Steering ? "YOU" : "TAKEN" : "OPEN")}\n<color=#AEBABA>PEDALS</color>       {(data.PedalsPresent ? data.Pedals ? "YOU" : "TAKEN" : "OPEN")}";
            _objective.text = string.IsNullOrEmpty(data.Checkpoint) ? "Find a campfire" : data.Checkpoint;
            _role.gameObject.SetActive(!wheel && (data.Seated || data.OwnFatigue > .01f));
            _warning.gameObject.SetActive(!wheel && data.Seated);
            if (_role.gameObject.activeSelf)
            {
                _roleTitle.text = data.Seated ? data.Role.ToUpperInvariant() : "RECOVERING";
                _speed.text = data.Seated ? $"{Mathf.RoundToInt(data.Speed)}<size=12> km/h</size>" : "";
                float fatigue = data.DriverPresent && data.Seated ? data.DriverFatigue : data.OwnFatigue;
                _visionLabel.text = $"{(data.Seated ? "Driver vision" : "Vision")}    {Mathf.RoundToInt((1 - fatigue) * 100)}%";
                _vision.rectTransform.sizeDelta = new Vector2(248 * (1 - fatigue), 5);
                _vision.color = fatigue >= .7f ? Danger : Gold;
                _control1.Root.gameObject.SetActive(data.Steering || data.Pedals);
                _control2.Root.gameObject.SetActive(data.Steering || data.Pedals);
                _controlLabel1.gameObject.SetActive(data.Steering || data.Pedals);
                _controlLabel2.gameObject.SetActive(data.Steering || data.Pedals);
                _control1.SetAction(data.Steering ? "SteerLeft" : "Throttle");
                _control2.SetAction(data.Steering ? "SteerRight" : "Brake");
                _controlLabel1.text = data.Steering ? "Left" : "Accelerate";
                _controlLabel2.text = data.Steering ? "Right" : "Brake";
                _exitKey.Root.gameObject.SetActive(data.Seated);
                _exitLabel.gameObject.SetActive(data.Seated);
                _warning.text = data.SwapPending ? "Swap requested" : fatigue >= .7f && data.DriverPresent ?
                    "Low vision · swap seats" : !data.DriverPresent || !data.PedalsPresent ? "Need steering + pedals" : "";
                _warning.color = fatigue >= .7f ? Danger : Gold;
            }
            var item = actor.CarriedItem;
            _carry.gameObject.SetActive(item.Source && !wheel);
            if (item.Source && !wheel)
            {
                _carryTitle.text = item.Name;
                _carryDetail.text = $"{item.Category} · {item.Detail}";
                _dropKey.Root.gameObject.SetActive(!actor.IsSeated);
                _dropLabel.text = actor.IsSeated ? "Fit from wheel" : "Drop item";
                _dropLabel.rectTransform.anchoredPosition = new Vector2(actor.IsSeated ? 16 : 58, -95);
            }
        }
        public void ShowMessage(string text)
        { _toastText.text = text; _toastUntil = Time.unscaledTime + 4f; _toast.gameObject.SetActive(true); }
        public void Hide() => _visibility.alpha = 0;
        private void Update()
        {
            if (_toast && Time.unscaledTime >= _toastUntil) _toast.gameObject.SetActive(false);
            if (_visibility && (LocalGameplayInput.Blocked || GameLoadingScreen.Current)) _visibility.alpha = 0;
        }
    }
}

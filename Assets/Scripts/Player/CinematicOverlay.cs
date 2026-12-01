using DwarfSimulator.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DwarfSimulator.Player
{
    public sealed class CinematicOverlay : MonoBehaviour
    {
        private const float BarHeight = 84f;
        private static readonly Color Gold = new(1f, .76f, .4f);
        private static readonly Color Cream = new(.97f, .93f, .84f);

        private RectTransform _top, _bottom, _rule;
        private Image _flash;
        private CanvasGroup _block, _title, _subtitle, _detail, _prompt;
        private TextMeshProUGUI _titleText, _titleShadow, _subtitleText, _detailText, _promptText;
        private TMP_FontAsset _font;
        private float _flashLevel;
        private float _punch;

        public static CinematicOverlay Create(MenuTheme theme)
        {
            var root = MenuTheme.Rect("Cinematic Overlay", null);
            var overlay = root.gameObject.AddComponent<CinematicOverlay>();
            overlay.Build(root, theme);
            return overlay;
        }

        private void Build(RectTransform root, MenuTheme theme)
        {
            _font = theme ? theme.font : null;
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 60;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = Screen.width >= Screen.height * (1280f / 720f) ? 1f : 0f;

            _top = Bar("Top bar", root, 1f);
            _bottom = Bar("Bottom bar", root, 0f);

            var block = MenuTheme.Rect("Title block", root);
            block.anchorMin = block.anchorMax = new Vector2(.5f, .5f);
            block.sizeDelta = new Vector2(1000f, 300f);
            block.anchoredPosition = new Vector2(0f, 24f);
            _block = block.gameObject.AddComponent<CanvasGroup>();

            _titleShadow = Label(block, "Title shadow", 78f, new Color(0f, 0f, 0f, .55f), FontStyles.Bold);
            _titleShadow.rectTransform.anchoredPosition = new Vector2(4f, 78f - 4f);
            _titleText = Label(block, "Title", 78f, Color.white, FontStyles.Bold);
            _titleText.rectTransform.anchoredPosition = new Vector2(0f, 78f);
            _titleText.enableVertexGradient = true;
            _titleText.colorGradient = new VertexGradient(Cream, Cream, Gold, Gold);
            _title = _titleText.gameObject.AddComponent<CanvasGroup>();
            _titleShadow.gameObject.AddComponent<CanvasGroup>();

            _rule = MenuTheme.Rect("Rule", block);
            _rule.anchorMin = _rule.anchorMax = new Vector2(.5f, .5f);
            _rule.anchoredPosition = new Vector2(0f, -8f);
            _rule.sizeDelta = new Vector2(520f, 3f);
            MenuTheme.Draw(_rule, null, Gold);
            _rule.localScale = new Vector3(0f, 1f, 1f);

            _subtitleText = Label(block, "Subtitle", 30f, Cream, FontStyles.Normal);
            _subtitleText.rectTransform.anchoredPosition = new Vector2(0f, -52f);
            _subtitle = _subtitleText.gameObject.AddComponent<CanvasGroup>();

            _detailText = Label(block, "Detail", 20f, Gold, FontStyles.Normal);
            _detailText.rectTransform.anchoredPosition = new Vector2(0f, -100f);
            _detail = _detailText.gameObject.AddComponent<CanvasGroup>();

            _promptText = Label(root, "Prompt", 20f, Cream, FontStyles.Normal);
            _promptText.rectTransform.anchorMin = _promptText.rectTransform.anchorMax = new Vector2(.5f, 0f);
            _promptText.rectTransform.anchoredPosition = new Vector2(0f, BarHeight + 34f);
            _prompt = _promptText.gameObject.AddComponent<CanvasGroup>();

            var flash = MenuTheme.Rect("Flash", root);
            MenuTheme.Stretch(flash, 0, 0, 0, 0);
            _flash = MenuTheme.Draw(flash, null, new Color(1f, .93f, .75f, 0f));
            flash.SetAsLastSibling();

            SetTitle(0f);
            SetSubtitle(0f);
            SetDetail(0f);
            SetPrompt(0f);
        }

        private RectTransform Bar(string name, Transform parent, float anchorY)
        {
            var bar = MenuTheme.Rect(name, parent);
            bar.anchorMin = new Vector2(0f, anchorY);
            bar.anchorMax = new Vector2(1f, anchorY);
            bar.pivot = new Vector2(.5f, anchorY);
            bar.sizeDelta = new Vector2(0f, 0f);
            MenuTheme.Draw(bar, null, Color.black);
            return bar;
        }

        private TextMeshProUGUI Label(Transform parent, string name, float size, Color color, FontStyles style)
        {
            var label = MenuTheme.Rect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
            if (_font)
                label.font = _font;
            label.fontSize = size;
            label.fontStyle = style;
            label.color = color;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Overflow;
            label.raycastTarget = false;
            label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(.5f, .5f);
            label.rectTransform.sizeDelta = new Vector2(1000f, size * 1.5f);
            return label;
        }

        public void SetTexts(string title, string subtitle, string detail, string prompt)
        {
            _titleText.text = title;
            _titleShadow.text = title;
            _subtitleText.text = subtitle;
            _detailText.text = detail;
            _promptText.text = prompt;
        }

        public void SetBars(float amount)
        {
            float height = BarHeight * Mathf.Clamp01(amount);
            _top.sizeDelta = new Vector2(0f, height);
            _bottom.sizeDelta = new Vector2(0f, height);
        }

        public void SetTitle(float reveal)
        {
            reveal = Mathf.Clamp01(reveal);
            float eased = 1f - (1f - reveal) * (1f - reveal) * (1f - reveal);
            _title.alpha = Mathf.Clamp01(reveal * 2.2f);
            _titleShadow.GetComponent<CanvasGroup>().alpha = _title.alpha;
            float spacing = Mathf.Lerp(48f, 6f, eased);
            _titleText.characterSpacing = spacing;
            _titleShadow.characterSpacing = spacing;
            float scale = Mathf.Lerp(1.12f, 1f, eased);
            _titleText.rectTransform.localScale = _titleShadow.rectTransform.localScale = new Vector3(scale, scale, 1f);
            _rule.localScale = new Vector3(eased, 1f, 1f);
            _rule.GetComponent<Image>().color = new Color(Gold.r, Gold.g, Gold.b, Mathf.Clamp01(reveal * 3f));
        }

        public void SetSubtitle(float reveal)
        {
            reveal = Mathf.Clamp01(reveal);
            _subtitle.alpha = reveal;
            _subtitleText.characterSpacing = Mathf.Lerp(18f, 4f, 1f - (1f - reveal) * (1f - reveal));
        }

        public void SetDetail(float reveal)
        {
            _detail.alpha = Mathf.Clamp01(reveal);
            _detailText.characterSpacing = Mathf.Lerp(10f, 3f, Mathf.Clamp01(reveal));
        }

        public void SetPrompt(float alpha) => _prompt.alpha = Mathf.Clamp01(alpha);

        public void SetTextAlpha(float alpha) => _block.alpha = Mathf.Clamp01(alpha);

        public void Punch(float strength) => _punch = Mathf.Max(_punch, strength);

        public void Flash(float strength) => _flashLevel = Mathf.Max(_flashLevel, Mathf.Clamp01(strength));

        private void Update()
        {
            _punch = Mathf.MoveTowards(_punch, 0f, Time.unscaledDeltaTime * 1.8f);
            float pulse = 1f + .09f * _punch * _punch;
            _block.transform.localScale = new Vector3(pulse, pulse, 1f);
            _flashLevel = Mathf.MoveTowards(_flashLevel, 0f, Time.unscaledDeltaTime * 1.6f);
            var color = _flash.color;
            color.a = _flashLevel * _flashLevel;
            _flash.color = color;
        }
    }
}

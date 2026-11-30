using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using DwarfSimulator.Audio;

namespace DwarfSimulator.UI
{
    public sealed class MenuTheme : ScriptableObject
    {
        public TMP_FontAsset font;
        public Sprite panel;
        public Sprite button;
        public AudioClip click;
        public TMP_Dropdown dropdown;
        public Texture2D loadingDwarfHead;

        public static readonly Color Text = new(1f, 0.94f, 0.82f);
        private static readonly Color Frame = new(0.31f, 0.19f, 0.13f);
        private static readonly Color Normal = new(0.52f, 0.32f, 0.19f);
        private static readonly Color Accent = new(0.78f, 0.51f, 0.26f);

        public RectTransform CreateOverlay(Transform owner, string name, out RectTransform panelRoot)
        {
            var root = Rect(name, null);
            SceneManager.MoveGameObjectToScene(root.gameObject, owner.gameObject.scene);
            var canvas = root.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 80;
            var scaler = root.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = Screen.width >= Screen.height * 1.4f ? 1f : 0f;
            root.gameObject.AddComponent<GraphicRaycaster>();
            Draw(root, null, new Color(0.065f, 0.04f, 0.03f, 0.68f), true);
            panelRoot = Rect("Panel", root);
            panelRoot.sizeDelta = new Vector2(820f, 620f);
            Draw(panelRoot, panel, Frame, true);
            var audio = root.gameObject.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.volume = 0.45f;
            root.gameObject.AddComponent<AudioCategoryVolume>();
            return root;
        }

        public TextMeshProUGUI Label(Transform parent, string name, string value, float size, TextAlignmentOptions alignment)
        {
            var label = Rect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = font;
            label.text = value;
            label.fontSize = size;
            label.color = Text;
            label.alignment = alignment;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.raycastTarget = false;
            return label;
        }

        public Button Button(Transform parent, string name, string label, Action onClick, bool accent = false,
            AudioSource audio = null)
        {
            var rect = Rect(name, parent);
            var image = Draw(rect, button, Color.white, true);
            var control = rect.gameObject.AddComponent<Button>();
            control.targetGraphic = image;
            var colors = control.colors;
            colors.normalColor = accent ? Accent : Normal;
            colors.highlightedColor = Color.Lerp(colors.normalColor, Color.white, 0.25f);
            colors.selectedColor = colors.highlightedColor;
            colors.pressedColor = Color.Lerp(colors.normalColor, Color.black, 0.2f);
            colors.disabledColor = new Color(0.34f, 0.27f, 0.23f);
            control.colors = colors;
            var text = Label(rect, "Label", label, 22f, TextAlignmentOptions.Center);
            Stretch(text.rectTransform, 8, 3, 8, 3);
            audio = audio ? audio : rect.GetComponentInParent<AudioSource>();
            control.onClick.AddListener(() =>
            {
                if (audio && click)
                    audio.PlayOneShot(click);
                onClick();
            });
            return control;
        }

        public static RectTransform Rect(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            if (parent)
                rect.gameObject.layer = parent.gameObject.layer;
            return rect;
        }

        public static Image Draw(RectTransform rect, Sprite sprite, Color color, bool raycast = false)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            if (sprite && sprite.border != Vector4.zero)
            {
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = 3f;
            }
            image.color = color;
            image.raycastTarget = raycast;
            return image;
        }

        public static void Stretch(RectTransform rect, float left, float bottom, float right, float top)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        public static void Position(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1);
            rect.pivot = new Vector2(0.5f, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }
    }
}

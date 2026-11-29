using System;
using System.Collections.Generic;
using TMPro;
using PurrNet.Voice;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DwarfSimulator.UI
{
    public sealed class GameSettingsPanel : MonoBehaviour
    {
        private enum Tab { Audio, Controls, Graphics }

        private static readonly (string Title, string[] Actions)[] ControlGroups =
        {
            ("On foot", new[] { "Move", "Look", "Sprint", "Jump", "Crouch", "Interact", "Attack", "ToggleView", "Previous", "Next" }),
            ("Vehicle", new[] { "SteerLeft", "SteerRight", "Throttle", "Brake" }),
            ("Voice chat", new[] { "PushToTalk" })
        };

        private MenuTheme _theme;
        private RectTransform _panel;
        private RectTransform _viewport;
        private RectTransform _rows;
        private ScrollRect _scroll;
        private AudioSource _audio;
        private Action _onClose;
        private Action _onRebindCancel;
        private CanvasGroup _boardInput;
        private Tab _currentTab;
        private Button[] _tabs;
        private RectTransform _devicePicker;
        private Button _keyboardButton;
        private Button _gamepadButton;
        private bool _gamepad;
        private float _tabsY;
        private float _rowWidth;
        private float _valueWidth;
        private float ValueX => (_rowWidth - _valueWidth) * 0.5f;
        private InputActionRebindingExtensions.RebindingOperation _rebind;
        private InputAction _disabledAction;

        public static GameSettingsPanel Show(Transform parent, MenuTheme theme, Action onClose, Action onRebindCancel)
        {
            var overlay = theme.CreateOverlay(parent, "Settings", out var panel);
            return Create(overlay, panel, theme, overlay.GetComponent<AudioSource>(), false, onClose, onRebindCancel);
        }

        public static GameSettingsPanel ShowOnBoard(RectTransform board, MenuTheme theme, AudioSource audio,
            Action onClose, Action onRebindCancel)
        {
            var panel = MenuTheme.Rect("Settings", board);
            panel.sizeDelta = new Vector2(1040f, 500f);
            float scale = Mathf.Min((board.rect.width - 2f) / panel.sizeDelta.x, (board.rect.height - 1.2f) / panel.sizeDelta.y);
            panel.localScale = Vector3.one * scale;
            return Create(panel, panel, theme, audio, true, onClose, onRebindCancel);
        }

        private static GameSettingsPanel Create(RectTransform root, RectTransform panel, MenuTheme theme, AudioSource audio,
            bool compact, Action onClose, Action onRebindCancel)
        {
            var instance = root.gameObject.AddComponent<GameSettingsPanel>();
            instance._theme = theme;
            instance._panel = panel;
            instance._audio = audio;
            instance._onClose = onClose;
            instance._onRebindCancel = onRebindCancel;
            if (compact)
            {
                instance._boardInput = root.gameObject.AddComponent<CanvasGroup>();
                instance._boardInput.interactable = false;
                instance._boardInput.blocksRaycasts = false;
            }
            instance.Build(compact);
            return instance;
        }

        public void FocusBoard()
        {
            _boardInput.interactable = true;
            _boardInput.blocksRaycasts = true;
            ShowTab(_currentTab);
        }

        public void Back()
        {
            if (_rebind != null)
            {
                _rebind.Cancel();
                return;
            }

            foreach (var dropdown in _rows.GetComponentsInChildren<TMP_Dropdown>())
            {
                if (!dropdown.IsExpanded)
                    continue;
                dropdown.Hide();
                return;
            }

            Close();
        }

        public void Close()
        {
            if (_boardInput)
            {
                if (!_boardInput.interactable)
                    return;

                _rebind?.Cancel();
                foreach (var dropdown in _rows.GetComponentsInChildren<TMP_Dropdown>())
                    if (dropdown.IsExpanded)
                        dropdown.Hide();

                _boardInput.interactable = false;
                _boardInput.blocksRaycasts = false;
                var eventSystem = EventSystem.current;
                var selected = eventSystem ? eventSystem.currentSelectedGameObject : null;
                if (selected && selected.transform.IsChildOf(transform))
                    eventSystem.SetSelectedGameObject(null);
                PlayerPrefs.Save();
            }
            else
            {
                gameObject.SetActive(false);
                Destroy(gameObject);
            }

            _onClose?.Invoke();
        }

        private void OnDisable() => _rebind?.Cancel();

        private void OnDestroy() => PlayerPrefs.Save();

        private void Build(bool compact)
        {
            float width = _panel.rect.width;
            float height = _panel.rect.height;
            _rowWidth = width - 108f;
            _valueWidth = _rowWidth * 0.56f;
            _tabsY = compact ? 65 : 87;
            var title = _theme.Label(_panel, "Title", "Settings", 40, TextAlignmentOptions.Center);
            MenuTheme.Position(title.rectTransform, 0, compact ? 7 : 18, width - 72, 54);
            _tabs = new Button[3];
            float tabWidth = (width - 96f) / _tabs.Length;
            for (int i = 0; i < _tabs.Length; i++)
            {
                Tab tab = (Tab)i;
                _tabs[i] = Button(_panel, tab + " Tab", tab.ToString(), () => ShowTab(tab), true);
                MenuTheme.Position((RectTransform)_tabs[i].transform, (i - 1) * (tabWidth + 12f), _tabsY, tabWidth, 47);
            }

            _devicePicker = MenuTheme.Rect("Input device tabs", _panel);
            MenuTheme.Position(_devicePicker, 0, _tabsY + 54, width - 72, 38);
            _keyboardButton = Button(_devicePicker, "Keyboard Tab", "Keyboard", () => ShowControlsFor(false));
            _gamepadButton = Button(_devicePicker, "Gamepad Tab", "Gamepad", () => ShowControlsFor(true));
            MenuTheme.Position((RectTransform)_keyboardButton.transform, -92, 0, 176, 38);
            MenuTheme.Position((RectTransform)_gamepadButton.transform, 92, 0, 176, 38);

            _viewport = MenuTheme.Rect("Viewport", _panel);
            MenuTheme.Draw(_viewport, null, new Color(0.10f, 0.07f, 0.055f, 0.38f), true);
            _viewport.gameObject.AddComponent<RectMask2D>();
            _scroll = _viewport.gameObject.AddComponent<ScrollRect>();
            _scroll.viewport = _viewport;
            _scroll.horizontal = false;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 36f;
            _scroll.verticalScrollbar = BuildScrollbar();
            _scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

            _rows = MenuTheme.Rect("Rows", _viewport);
            _rows.anchorMin = new Vector2(0, 1);
            _rows.anchorMax = new Vector2(1, 1);
            _rows.pivot = new Vector2(0.5f, 1);
            _rows.anchoredPosition = Vector2.zero;
            var rows = _rows.gameObject.AddComponent<VerticalLayoutGroup>();
            rows.padding = new RectOffset(16, 16, 8, 8);
            rows.spacing = 5f;
            rows.childControlHeight = true;
            rows.childControlWidth = true;
            rows.childForceExpandHeight = false;
            _rows.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _scroll.content = _rows;
            var back = Button(_panel, "Return", "Return", Close);
            MenuTheme.Position((RectTransform)back.transform, 0, height - 59, 225, 44);
            ShowTab(Tab.Audio);
        }

        private Scrollbar BuildScrollbar()
        {
            var track = MenuTheme.Rect("Scroll track", _viewport);
            track.anchorMin = new Vector2(1, 0);
            track.anchorMax = Vector2.one;
            track.offsetMin = new Vector2(-12, 6);
            track.offsetMax = new Vector2(-4, -6);
            MenuTheme.Draw(track, null, new Color(0.12f, 0.07f, 0.04f, 0.7f), true);
            var slide = MenuTheme.Rect("Sliding area", track);
            MenuTheme.Stretch(slide, 0, 3, 0, 3);
            var handle = MenuTheme.Rect("Handle", slide);
            MenuTheme.Stretch(handle, 0, 0, 0, 0);
            var image = MenuTheme.Draw(handle, null, new Color(0.72f, 0.46f, 0.25f), true);
            var bar = track.gameObject.AddComponent<Scrollbar>();
            bar.handleRect = handle;
            bar.targetGraphic = image;
            bar.direction = Scrollbar.Direction.BottomToTop;
            bar.navigation = new Navigation { mode = Navigation.Mode.None };
            return bar;
        }

        private Button Button(Transform parent, string name, string text, Action onClick, bool accent = false) =>
            _theme.Button(parent, name, text, onClick, accent, _audio);

        private void ShowControlsFor(bool gamepad)
        {
            _gamepad = gamepad;
            ShowTab(Tab.Controls);
        }

        private void ShowTab(Tab tab)
        {
            _rebind?.Cancel();
            _currentTab = tab;
            for (int i = 0; i < _tabs.Length; i++)
                _tabs[i].interactable = i != (int)tab;
            bool controls = tab == Tab.Controls;
            _devicePicker.gameObject.SetActive(controls);
            _keyboardButton.interactable = _gamepad;
            _gamepadButton.interactable = !_gamepad;
            MenuTheme.Stretch(_viewport, 36, 70, 36, _tabsY + (controls ? 100 : 59));

            for (int i = _rows.childCount - 1; i >= 0; i--)
            {
                var child = _rows.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }

            switch (tab)
            {
                case Tab.Audio: BuildAudio(); break;
                case Tab.Controls: BuildControls(); break;
                case Tab.Graphics: BuildGraphics(); break;
            }

            Canvas.ForceUpdateCanvases();
            _scroll.verticalNormalizedPosition = 1;
            var first = _rows.GetComponentInChildren<Button>();
            if (first && (!_boardInput || _boardInput.interactable))
                EventSystem.current?.SetSelectedGameObject(first.gameObject);
        }

        private RectTransform Row(string label, float height = 48)
        {
            var row = MenuTheme.Rect(label, _rows);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            var text = _theme.Label(row, "Name", label, 20, TextAlignmentOptions.MidlineLeft);
            float labelWidth = _rowWidth - _valueWidth - 12;
            MenuTheme.Position(text.rectTransform, -(12 + _valueWidth) * 0.5f, 0, labelWidth, height);
            return row;
        }

        private Button RowButton(RectTransform row, string display, Action callback)
        {
            var button = Button(row, "Value", display, callback);
            MenuTheme.Position((RectTransform)button.transform, ValueX, 3, _valueWidth, 42);
            return button;
        }

        private void StepVolume(string label, Func<float> read, Action<float> write)
        {
            var row = Row(label);
            var value = _theme.Label(row, "Value", Percent(read()), 22, TextAlignmentOptions.Center);
            MenuTheme.Position(value.rectTransform, ValueX, 0, 110, 45);
            void Change(float amount)
            {
                float next = Mathf.Clamp01(Mathf.Round((read() + amount) * 100f) / 100f);
                write(next);
                value.text = Percent(next);
            }
            float edge = _valueWidth * 0.5f - 39;
            MenuTheme.Position((RectTransform)Button(row, "Decrease", "-", () => Change(-0.05f)).transform, ValueX - edge, 3, 78, 42);
            MenuTheme.Position((RectTransform)Button(row, "Increase", "+", () => Change(0.05f)).transform, ValueX + edge, 3, 78, 42);
        }

        private static string Percent(float value) => $"{Mathf.RoundToInt(value * 100)}%";
        private static void Value(Button button, string value) => button.GetComponentInChildren<TMP_Text>().text = value;

        private void BuildAudio()
        {
            StepVolume("Master volume", () => GamePreferences.MasterVolume, GamePreferences.SetMasterVolume);
            StepVolume("Voice chat volume", () => GamePreferences.VoiceVolume, GamePreferences.SetVoiceVolume);

            Button toggle = null;
            toggle = RowButton(Row("Microphone"), GamePreferences.MicrophoneEnabled ? "On" : "Muted", () =>
            {
                GamePreferences.SetMicrophoneEnabled(!GamePreferences.MicrophoneEnabled);
                Value(toggle, GamePreferences.MicrophoneEnabled ? "On" : "Muted");
            });

            var devices = AudioDevices.devices;
            var names = new List<string> { devices.Count == 0 ? "No microphone detected" : "System default" };
            var ids = new List<string> { "" };
            foreach (var device in devices)
            {
                names.Add(device.device.displayName);
                ids.Add(device.device.id);
            }
            Dropdown("Input device", names, Mathf.Max(0, ids.IndexOf(GamePreferences.Microphone)),
                selected => GamePreferences.SetMicrophone(ids[selected]));
            Dropdown("Transmission", new[] { "Push to talk", "Open mic" }, GamePreferences.PushToTalk ? 0 : 1,
                selected => GamePreferences.SetPushToTalk(selected == 0));
        }

        private void BuildControls()
        {
            var map = GamePreferences.Gameplay;
            if (map == null)
                return;

            string devicePath = _gamepad ? "<Gamepad>" : "<Keyboard>";
            foreach (var section in ControlGroups)
            {
                bool hasSection = false;
                foreach (string actionName in section.Actions)
                {
                    var action = map.FindAction(actionName);
                    if (action == null)
                        continue;

                    var bindingsByLabel = new Dictionary<string, List<int>>();
                    for (int i = 0; i < action.bindings.Count; i++)
                    {
                        var binding = action.bindings[i];
                        if (binding.isComposite || !binding.path.StartsWith(devicePath, StringComparison.OrdinalIgnoreCase))
                            continue;

                        string label = ControlLabel(actionName, binding);
                        if (!bindingsByLabel.TryGetValue(label, out var bindings))
                            bindingsByLabel.Add(label, bindings = new List<int>());
                        bindings.Add(i);
                    }

                    if (!hasSection && bindingsByLabel.Count > 0)
                    {
                        var heading = Row(section.Title, 35f);
                        var label = heading.GetComponentInChildren<TMP_Text>();
                        label.fontSize = 24f;
                        label.color = new Color(1f, 0.75f, 0.42f);
                        hasSection = true;
                    }

                    foreach (var row in bindingsByLabel)
                        BindingRow(row.Key, action, row.Value);
                }
            }

            RowButton(Row("All bindings"), "Restore defaults", () =>
            {
                map.RemoveAllBindingOverrides();
                GamePreferences.SaveBindings();
                ShowTab(Tab.Controls);
            });
        }

        private static string ControlLabel(string name, InputBinding binding)
        {
            if (name == "Move" && binding.isPartOfComposite)
                return binding.name.ToLowerInvariant() switch
                {
                    "up" => "Move forward",
                    "down" => "Move backward",
                    "left" => "Move left",
                    "right" => "Move right",
                    _ => "Move " + binding.name
                };

            return System.Text.RegularExpressions.Regex.Replace(name, "(?<=[a-z])(?=[A-Z])", " ");
        }

        private void BindingRow(string label, InputAction action, IReadOnlyList<int> bindings)
        {
            const float gap = 7;
            float width = (_valueWidth - gap * (bindings.Count - 1)) / bindings.Count;
            var row = Row(label);
            for (int i = 0; i < bindings.Count; i++)
            {
                int index = bindings[i];
                Button button = null;
                bool keyboard = !_gamepad;
                button = Button(row, $"Binding {i + 1}", action.GetBindingDisplayString(index),
                    () => Rebind(action, index, keyboard, button));
                float x = ValueX - _valueWidth * 0.5f + width * 0.5f + i * (width + gap);
                MenuTheme.Position((RectTransform)button.transform, x, 3, width, 42);
            }
        }

        private void Rebind(InputAction action, int index, bool keyboard, Button button)
        {
            _rebind?.Cancel();
            Value(button, keyboard ? "Press a key" : "Press a button");
            if (action.enabled)
            {
                _disabledAction = action;
                action.Disable();
            }

            _rebind = action.PerformInteractiveRebinding(index)
                .WithControlsHavingToMatchPath(keyboard ? "<Keyboard>" : "<Gamepad>")
                .OnMatchWaitForAnother(keyboard ? 0f : 0.05f)
                .WithControlsExcluding("<Gamepad>/start")
                .WithCancelingThrough("<Keyboard>/escape")
                .OnCancel(operation =>
                {
                    if (Keyboard.current?.escapeKey.wasPressedThisFrame == true)
                        _onRebindCancel?.Invoke();
                    FinishRebind(operation, action, index, button);
                })
                .OnComplete(operation =>
                {
                    GamePreferences.SaveBindings();
                    FinishRebind(operation, action, index, button);
                });
            _rebind.Start();
        }

        private void FinishRebind(InputActionRebindingExtensions.RebindingOperation operation, InputAction action, int index, Button button)
        {
            _rebind = null;
            operation.Dispose();
            _disabledAction?.Enable();
            _disabledAction = null;
            if (button)
                Value(button, action.GetBindingDisplayString(index));
        }

        private void BuildGraphics()
        {
            int quality = Mathf.Clamp(GamePreferences.Quality, 0, QualitySettings.names.Length - 1);
            bool vsync = GamePreferences.VSync;
            int limit = GamePreferences.FrameLimit;
            FullScreenMode mode = GamePreferences.DisplayMode;
            int width = GamePreferences.Width;
            int height = GamePreferences.Height;
            void Apply() => GamePreferences.SetGraphics(quality, vsync, limit, mode, width, height);

            Dropdown("Quality", QualitySettings.names, quality, i => { quality = i; Apply(); });
            Dropdown("Display mode", new[] { "Windowed", "Borderless", "Fullscreen" },
                mode == FullScreenMode.Windowed ? 0 : mode == FullScreenMode.ExclusiveFullScreen ? 2 : 1,
                i => { mode = i == 0 ? FullScreenMode.Windowed : i == 1 ? FullScreenMode.FullScreenWindow : FullScreenMode.ExclusiveFullScreen; Apply(); });

            var current = new Vector2Int(width, height);
            var resolutions = new List<Vector2Int> { current };
            foreach (var screen in Screen.resolutions)
            {
                var size = new Vector2Int(screen.width, screen.height);
                if (!resolutions.Contains(size))
                    resolutions.Add(size);
            }
            resolutions.Sort((a, b) => a.x == b.x ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x));
            var sizes = resolutions.ConvertAll(size => $"{size.x} × {size.y}");
            Dropdown("Resolution", sizes, resolutions.IndexOf(current), i => { width = resolutions[i].x; height = resolutions[i].y; Apply(); });
            Dropdown("VSync", new[] { "Off", "On" }, vsync ? 1 : 0, i => { vsync = i == 1; Apply(); });
            int[] rates = { 30, 60, 120, 144, -1 };
            int selected = Mathf.Max(0, Array.IndexOf(rates, limit));
            Dropdown("Frame limit", new[] { "30 FPS", "60 FPS", "120 FPS", "144 FPS", "Unlimited" }, selected,
                i => { limit = rates[i]; Apply(); });
        }

        private void Dropdown(string name, IReadOnlyList<string> options, int selected, Action<int> apply)
        {
            if (options.Count == 0 || !_theme.dropdown)
                return;

            var dropdown = Instantiate(_theme.dropdown, Row(name), false);
            dropdown.name = "Value";
            const float scale = 0.47f;
            var rect = (RectTransform)dropdown.transform;
            rect.localScale = Vector3.one * scale;
            MenuTheme.Position(rect, ValueX, 3, _valueWidth / scale, 90);
            dropdown.template.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 360);
            var popupScroll = dropdown.template.GetComponentInChildren<ScrollRect>(true);
            popupScroll.scrollSensitivity = 48f;

            dropdown.captionText.font = dropdown.itemText.font = _theme.font;
            dropdown.captionText.fontSize = 43;
            dropdown.itemText.fontSize = 39;
            dropdown.captionText.color = dropdown.itemText.color = MenuTheme.Text;
            dropdown.captionText.textWrappingMode = dropdown.itemText.textWrappingMode = TextWrappingModes.NoWrap;
            dropdown.captionText.overflowMode = dropdown.itemText.overflowMode = TextOverflowModes.Ellipsis;
            MenuTheme.Stretch(dropdown.captionText.rectTransform, 32, 0, 85, 0);

            rect.Find("Background").GetComponent<Image>().color = new Color(0.52f, 0.32f, 0.19f);
            rect.Find("Border").GetComponent<Image>().color = new Color(0.75f, 0.47f, 0.26f);
            rect.Find("Arrow").GetComponent<Image>().color = MenuTheme.Text;
            rect.Find("Icon").gameObject.SetActive(false);
            popupScroll.GetComponent<Image>().color = new Color(0.37f, 0.22f, 0.14f);
            dropdown.template.Find("Background").GetComponent<Image>().color = new Color(0.72f, 0.44f, 0.25f);
            var item = dropdown.template.GetComponentInChildren<Toggle>(true);
            item.targetGraphic.color = new Color(0.61f, 0.38f, 0.24f);
            item.graphic.color = MenuTheme.Text;

            dropdown.ClearOptions();
            dropdown.AddOptions(new List<string>(options));
            dropdown.SetValueWithoutNotify(selected);
            dropdown.interactable = options.Count > 1;
            dropdown.onValueChanged.AddListener(index =>
            {
                if (_audio && _theme.click)
                    _audio.PlayOneShot(_theme.click);
                apply(index);
            });
        }
    }
}


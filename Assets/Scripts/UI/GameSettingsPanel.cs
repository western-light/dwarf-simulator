using System;
using System.Collections.Generic;
using TMPro;
using PurrNet.Voice;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using DwarfSimulator.Audio;

namespace DwarfSimulator.UI
{
    public sealed class GameSettingsPanel : MonoBehaviour
    {
        private enum Tab { Audio, Controls, Graphics }

        private static readonly (string Title, string[] Actions)[] ControlGroups =
        {
            ("On foot", new[] { "Move", "Look", "Sprint", "Jump", "Crouch", "Interact", "Attack", "ToggleView", "Previous", "Next" }),
            ("Vehicle", new[] { "SteerLeft", "SteerRight", "Throttle", "Brake", "Horn", "Headlights" }),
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
        private readonly MicrophonePreview _microphonePreview = new();
        private RectTransform _microphoneFill;
        private RectTransform _thresholdMarker;
        private TMP_Text _microphoneLevel;
        private TMP_Text _microphoneStatus;
        private TMP_Text _transmissionHint;
        private Button _automaticLevelButton;
        private float _previewStartedAt;
        private float _lastMicrophoneSample;
        private float _displayedPeak;
        private bool _previewActive;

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
                StopMicrophonePreview();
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

        private void OnDisable()
        {
            _rebind?.Cancel();
            StopMicrophonePreview();
        }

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
            _rows.sizeDelta = Vector2.zero;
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
            StopMicrophonePreview();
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
            var first = _rows.GetComponentInChildren<Selectable>();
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

        private Slider SliderRow(string label, Func<float> read, Action<float> write,
            float min = 0f, float max = 1f, bool wholeNumbers = false, Func<float, string> format = null)
        {
            format ??= Percent;
            var row = Row(label);
            var value = _theme.Label(row, "Value", format(read()), 22, TextAlignmentOptions.Center);
            MenuTheme.Position(value.rectTransform, ValueX + (_valueWidth - 100f) * 0.5f, 0, 100, 45);
            var control = MenuTheme.Rect("Slider", row);
            float width = _valueWidth - 118f;
            MenuTheme.Position(control, ValueX - 59f, 3, width, 42);
            MenuTheme.Draw(control, null, Color.clear, true);
            var track = MenuTheme.Rect("Track", control);
            MenuTheme.Stretch(track, 10, 15, 10, 15);
            MenuTheme.Draw(track, _theme.button, new Color(0.23f, 0.14f, 0.10f));
            var fillArea = MenuTheme.Rect("Fill area", control);
            MenuTheme.Stretch(fillArea, 10, 15, 10, 15);
            var fill = MenuTheme.Rect("Fill", fillArea);
            MenuTheme.Stretch(fill, 0, 0, 0, 0);
            MenuTheme.Draw(fill, _theme.button, new Color(0.78f, 0.51f, 0.26f));
            var handleArea = MenuTheme.Rect("Handle area", control);
            MenuTheme.Stretch(handleArea, 10, 5, 10, 5);
            var handle = MenuTheme.Rect("Handle", handleArea);
            handle.sizeDelta = new Vector2(20, 0);
            var image = MenuTheme.Draw(handle, _theme.button, MenuTheme.Text, true);
            var slider = control.gameObject.AddComponent<Slider>();
            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.targetGraphic = image;
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = wholeNumbers;
            slider.SetValueWithoutNotify(read());
            slider.onValueChanged.AddListener(next =>
            {
                write(next);
                value.text = format(next);
            });
            return slider;
        }

        private static string Percent(float value) => $"{Mathf.RoundToInt(value * 100)}%";
        private static void Value(Button button, string value) => button.GetComponentInChildren<TMP_Text>().text = value;

        private void BuildAudio()
        {
            SliderRow("Master volume", () => GamePreferences.MasterVolume, GamePreferences.SetMasterVolume);
            SliderRow("Music volume", () => AudioPreferences.MusicVolume, AudioPreferences.SetMusicVolume);
            SliderRow("Sound effects", () => AudioPreferences.EffectsVolume, AudioPreferences.SetEffectsVolume);
            SliderRow("Ambience volume", () => AudioPreferences.AmbienceVolume, AudioPreferences.SetAmbienceVolume);
            SliderRow("Voice chat volume", () => GamePreferences.VoiceVolume, GamePreferences.SetVoiceVolume);

            Button toggle = null;
            toggle = RowButton(Row("Microphone"), GamePreferences.MicrophoneEnabled ? "On" : "Muted", () =>
            {
                GamePreferences.SetMicrophoneEnabled(!GamePreferences.MicrophoneEnabled);
                Value(toggle, GamePreferences.MicrophoneEnabled ? "On" : "Muted");
            });

            _automaticLevelButton = RowButton(Row("Voice enhancement"), GamePreferences.AutomaticMicrophoneLevel ? "On" : "Off", () =>
            {
                GamePreferences.SetAutomaticMicrophoneLevel(!GamePreferences.AutomaticMicrophoneLevel);
                Value(_automaticLevelButton, GamePreferences.AutomaticMicrophoneLevel ? "On" : "Off");
            });
            Hint("Microphone level correction", "Reduces background noise, then adjusts speech volume. The meter shows the processed signal.");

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
            BuildMicrophoneMeter();
            Dropdown("Transmission", new[] { "Voice detection", "Push to talk" }, GamePreferences.PushToTalk ? 1 : 0,
                selected => GamePreferences.SetPushToTalk(selected == 1));
            SliderRow("Detection threshold", () => GamePreferences.VoiceDetectionThresholdDb,
                GamePreferences.SetVoiceDetectionThresholdDb, -80f, 0f, true, value => $"{value:0} dB");
            Hint("Detection threshold hint", "Lower = detects quieter sounds. Higher = filters more background noise.");
            _transmissionHint = Hint("Transmission hint", "");
        }

        private TMP_Text Hint(string name, string content)
        {
            var row = MenuTheme.Rect(name, _rows);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 42f;
            var text = _theme.Label(row, "Hint", content, 16, TextAlignmentOptions.MidlineLeft);
            text.textWrappingMode = TextWrappingModes.Normal;
            MenuTheme.Stretch(text.rectTransform, 0, 0, 0, 0);
            return text;
        }

        private void BuildMicrophoneMeter()
        {
            var row = Row("Microphone level");
            _microphoneLevel = _theme.Label(row, "Level", "-- dB", 20, TextAlignmentOptions.Center);
            MenuTheme.Position(_microphoneLevel.rectTransform, ValueX + (_valueWidth - 100f) * 0.5f, 0, 100, 45);
            var track = MenuTheme.Rect("Level track", row);
            MenuTheme.Position(track, ValueX - 59f, 13, _valueWidth - 118f, 20);
            MenuTheme.Draw(track, _theme.button, new Color(0.23f, 0.14f, 0.10f));
            _microphoneFill = MenuTheme.Rect("Level fill", track);
            MenuTheme.Stretch(_microphoneFill, 0, 0, 0, 0);
            MenuTheme.Draw(_microphoneFill, null, new Color(0.42f, 0.74f, 0.36f));
            _thresholdMarker = MenuTheme.Rect("Threshold marker", track);
            _thresholdMarker.anchorMin = _thresholdMarker.anchorMax = new Vector2(0.5f, 0.5f);
            _thresholdMarker.sizeDelta = new Vector2(3, 28);
            MenuTheme.Draw(_thresholdMarker, null, MenuTheme.Text);
            _microphoneStatus = Hint("Microphone status", "Speak to test your microphone. The light marker shows the detection threshold.");
        }

        private void StopMicrophonePreview()
        {
            _microphonePreview.Dispose();
            _previewActive = false;
            _displayedPeak = 0f;
        }

        private void Update()
        {
            if (_currentTab != Tab.Audio || !_microphoneFill || (_boardInput && !_boardInput.interactable))
                return;

            var devices = AudioDevices.devices;
            Device selected = null;
            if (GamePreferences.MicrophoneEnabled)
            {
                foreach (var device in devices)
                    if (device.device.id == GamePreferences.Microphone)
                        selected = device;
                if (selected == null && devices.Count > 0)
                    selected = devices[0];
            }

            bool wasRecording = _microphonePreview.IsRecording;
            _microphonePreview.SetInput(selected);
            float now = Time.unscaledTime;
            if (!_previewActive || (!wasRecording && _microphonePreview.IsRecording))
            {
                _previewStartedAt = now;
                _lastMicrophoneSample = float.NegativeInfinity;
                _previewActive = true;
            }
            float peak = _microphonePreview.ReadPeak(out bool receivedSamples);
            if (receivedSamples)
                _lastMicrophoneSample = now;
            _displayedPeak = Mathf.Max(peak, _displayedPeak * Mathf.Exp(-Time.unscaledDeltaTime * 8f));
            float db = _displayedPeak > 0f ? Mathf.Max(-80f, 20f * Mathf.Log10(_displayedPeak)) : -80f;
            _microphoneFill.anchorMax = new Vector2(Mathf.InverseLerp(-80f, 0f, db), 1f);
            float threshold = Mathf.InverseLerp(-80f, 0f, GamePreferences.VoiceDetectionThresholdDb);
            _thresholdMarker.anchorMin = new Vector2(threshold, 0.5f);
            _thresholdMarker.anchorMax = _thresholdMarker.anchorMin;
            _microphoneLevel.text = receivedSamples || now - _lastMicrophoneSample < 0.5f ? $"{db:0} dB" : "-- dB";
            Value(_automaticLevelButton, !GamePreferences.AutomaticMicrophoneLevel ? "Off" :
                _microphonePreview.NoiseReductionAvailable == false ? "On (unavailable)" :
                _microphonePreview.IsRecording ? $"On ({_microphonePreview.GainDb:+0;-0;0} dB)" : "On");
            _microphoneStatus.text = !GamePreferences.MicrophoneEnabled ? "Microphone muted in settings." :
                !AudioDevices.hasPermission ? "Microphone permission required. Allow access to test your microphone." :
                selected == null ? "No microphone detected. Connect a microphone and select an input device." :
                !_microphonePreview.IsRecording ? $"Cannot start microphone: {_microphonePreview.Result}." :
                now - _previewStartedAt > 2f && now - _lastMicrophoneSample > 1f ? "No audio samples received. Check the input device and system microphone access." :
                GamePreferences.AutomaticMicrophoneLevel && _microphonePreview.NoiseReductionAvailable == false
                    ? "Speech noise reduction is unavailable. Automatic boost is disabled; the microphone passes through." :
                GamePreferences.AutomaticMicrophoneLevel && !_microphonePreview.SpeechDetected
                    ? "Listening for speech. Background noise is reduced before amplification." :
                db <= -79f ? "No signal. Speak or check the selected input device." :
                db >= GamePreferences.VoiceDetectionThresholdDb ? "Voice detected above the threshold." :
                "Input detected below the threshold. Lower the threshold to detect quieter speech.";

            var talk = GamePreferences.Gameplay?.FindAction("PushToTalk");
            _transmissionHint.text = GamePreferences.PushToTalk
                ? $"Hold {talk?.GetBindingDisplayString() ?? "your push-to-talk key"} to transmit. The meter works without holding it."
                : "Voice detection: voice is transmitted in the lobby or game when it exceeds the threshold.";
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

            int view = Mathf.Clamp(GamePreferences.ViewDistance, 0, 3);
            int vegetation = Mathf.Clamp(GamePreferences.Vegetation, 0, 2);
            int shadows = Mathf.Clamp(GamePreferences.Shadows, 0, 3);
            float scale = GamePreferences.RenderScale;
            bool occlusion = GamePreferences.AmbientOcclusion;
            void ApplyWorld() => GamePreferences.SetWorldGraphics(view, vegetation, shadows, scale, occlusion);
            Dropdown("View distance", new[] { "Short", "Medium", "Far", "Very far" }, view, i => { view = i; ApplyWorld(); });
            Dropdown("Vegetation", new[] { "Sparse", "Normal", "Lush" }, vegetation, i => { vegetation = i; ApplyWorld(); });
            Dropdown("Shadows", new[] { "Off", "Low", "Medium", "High" }, shadows, i => { shadows = i; ApplyWorld(); });
            float[] scales = { .5f, .67f, .8f, 1f };
            int scaleIndex = 3;
            for (int i = 0; i < scales.Length; i++)
                if (Mathf.Abs(scales[i] - scale) < .02f) scaleIndex = i;
            Dropdown("Render resolution", new[] { "50% (fastest)", "67%", "80%", "100%" }, scaleIndex,
                i => { scale = scales[i]; ApplyWorld(); });
            Dropdown("Ambient occlusion", new[] { "Off", "On" }, occlusion ? 1 : 0, i => { occlusion = i == 1; ApplyWorld(); });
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


using System.Collections.Generic;
using System.Globalization;
using DwarfSimulator.UI;
using PurrNet.Lobby;
using PurrNet.UI;
using TMPro;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DwarfSimulator.Lobby
{
    [DefaultExecutionOrder(-100)]
    public sealed class GamePauseMenu : MonoBehaviour
    {
        [SerializeField] private MenuTheme _theme;
        [SerializeField] private ViewStack _stack;

        private readonly List<CinemachineInputAxisController> _cameraInputs = new();
        private RectTransform _overlay;
        private GameSettingsPanel _settings;
        private CursorLockMode _previousLock;
        private bool _previousCursorVisible;
        private bool _paused;
        private bool _leaving;
        private Button _resumeButton;

        private void Update()
        {
            if (_leaving || GameLoadingScreen.Current)
                return;

            if (_paused)
            {
                if ((!BackInput.WasPausePressed() && !BackInput.WasBackPressed()) || !BackInput.TryConsume())
                    return;
                if (_settings)
                    _settings.Back();
                else
                    Resume();
                return;
            }

            if ((!_stack || !_stack.top) && BackInput.WasPausePressed() && BackInput.TryConsume())
                Open();
        }

        public void Open()
        {
            if (_paused || !_theme || GameLoadingScreen.Current)
                return;

            foreach (var player in FindObjectsByType<Player.PlayerInteract>())
                player.CloseForPause();

            _previousLock = Cursor.lockState;
            _previousCursorVisible = Cursor.visible;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            LocalGameplayInput.SetPaused(true);
            _paused = true;

            foreach (var camera in FindObjectsByType<CinemachineInputAxisController>())
            {
                if (!camera.enabled)
                    continue;
                _cameraInputs.Add(camera);
                camera.enabled = false;
            }

            _overlay = _theme.CreateOverlay(transform, "Pause Menu", out var panel);
            panel.sizeDelta = new Vector2(470f, 511f);
            var title = _theme.Label(panel, "Title", "Pause", 44, TextAlignmentOptions.Center);
            MenuTheme.Position(title.rectTransform, 0, 20, 375, 64);
            _resumeButton = AddAction(panel, "Resume", Resume, 101, true);
            AddAction(panel, "Settings", ShowSettings, 177);
            AddAction(panel, "Respawn", Respawn, 253);
            AddAction(panel, "Leave game", LeaveGame, 329);
            if (FindAnyObjectByType<ProceduralJourney>() is { } world)
            {
                string seed = world.Seed.ToString(CultureInfo.InvariantCulture);
                var copy = AddAction(panel, $"Copy seed · {seed}", () => GUIUtility.systemCopyBuffer = seed, 415);
                var label = copy.GetComponentInChildren<TMP_Text>();
                copy.onClick.AddListener(() => label.SetText($"Seed copied · {seed}"));
            }
            EventSystem.current?.SetSelectedGameObject(_resumeButton.gameObject);
        }

        private Button AddAction(RectTransform panel, string label, System.Action action, float y, bool accent = false)
        {
            var button = _theme.Button(panel, label, label, action, accent);
            MenuTheme.Position((RectTransform)button.transform, 0, y, 340, 55);
            return button;
        }

        private void ShowSettings()
        {
            _overlay.gameObject.SetActive(false);
            _settings = GameSettingsPanel.Show(transform, _theme, () =>
            {
                _settings = null;
                if (_paused)
                {
                    _overlay.gameObject.SetActive(true);
                    EventSystem.current?.SetSelectedGameObject(_resumeButton.gameObject);
                }
            }, () => BackInput.TryConsume());
        }

        private void Respawn()
        {
            var hasPlayer = Player.Player.TryGetLocal(out var player);
            Close(true);
            if (hasPlayer)
                player.Kill();
        }

        private void LeaveGame()
        {
            if (!GameSession.TryGet(gameObject.scene, out var session))
                session = GameSession.instance;
            if (!session)
            {
                Toaster.PushError("Cannot leave", "No game session found.");
                return;
            }

            _leaving = true;
            _overlay.gameObject.AddComponent<CanvasGroup>().interactable = false;
            session.LeaveToMenu();
        }

        private void Resume() => Close(true);

        private void OnDisable() => Close(!_leaving && gameObject.scene.isLoaded);

        private void Close(bool restoreCursor)
        {
            if (!_paused)
                return;

            _paused = false;
            LocalGameplayInput.SetPaused(false);
            foreach (var camera in _cameraInputs)
                if (camera)
                    camera.enabled = true;
            _cameraInputs.Clear();
            if (_settings)
            {
                _settings.gameObject.SetActive(false);
                Destroy(_settings.gameObject);
                _settings = null;
            }
            if (_overlay)
            {
                _overlay.gameObject.SetActive(false);
                Destroy(_overlay.gameObject);
            }

            if (restoreCursor && Player.Player.TryGetLocal(out var player) &&
                player.TryGetComponent<Player.CameraSync>(out var cameraSync) && cameraSync.TryCaptureCursor())
                return;

            Cursor.lockState = restoreCursor ? _previousLock : CursorLockMode.None;
            Cursor.visible = !restoreCursor || _previousCursorVisible;
        }
    }
}

using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DwarfSimulator.UI
{
    public sealed class GameLoadingScreen : MonoBehaviour
    {
        private const float FadeDuration = 0.45f;
        private const float MinimumCoveredDuration = 2.5f;
        private const float SpinDuration = 2.4f;
        private const int AtlasSize = 12;
        private const float CellSize = 1f / AtlasSize;
        private const float MaxAnimationStep = 1f / 30f;

        public static GameLoadingScreen Current { get; private set; }

        private CanvasGroup _fade;
        private TextMeshProUGUI _status;
        private RawImage _portrait;
        private EventSystem _eventSystem;
        private bool _navigationEnabled;
        private ThreadPriority _previousLoadingPriority;
        private float _fadeProgress;
        private float _spinTime;
        private float _coveredDuration;
        private double _lastUpdateAt;
        private bool _dismissed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCurrent() => Current = null;

        public static GameLoadingScreen Show(MenuTheme theme, string status, bool startCovered = false)
        {
            if (!Current)
            {
                var root = MenuTheme.Rect("Loading Screen", null);
                DontDestroyOnLoad(root.gameObject);
                Current = root.gameObject.AddComponent<GameLoadingScreen>();
                Current.Build(root, theme);
                Current._fade.alpha = Current._fadeProgress = startCovered ? 1f : 0f;
                Current._lastUpdateAt = Time.realtimeSinceStartupAsDouble;
                Current._previousLoadingPriority = Application.backgroundLoadingPriority;
                Application.backgroundLoadingPriority = ThreadPriority.Low;
            }

            Current._dismissed = false;
            Current._coveredDuration = 0f;
            Current.SetStatus(status);
            Current.BlockNavigation();
            return Current;
        }

        public void SetStatus(string status)
        {
            if (_status.text != status)
                _status.text = status;
        }

        public async Task WaitUntilCoveredAsync()
        {
            while (this && _fadeProgress < 1f && !_dismissed)
                await Awaitable.NextFrameAsync();
        }

        public void Dismiss() => _dismissed = true;

        private void Build(RectTransform root, MenuTheme theme)
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();
            _fade = gameObject.AddComponent<CanvasGroup>();
            MenuTheme.Draw(root, null, new Color(0.09f, 0.055f, 0.04f), true);

            var contents = MenuTheme.Rect("Contents", root);
            contents.sizeDelta = new Vector2(540f, 196f);
            var frame = MenuTheme.Rect("Portrait frame", contents);
            MenuTheme.Position(frame, 0f, 6f, 134f, 134f);
            MenuTheme.Draw(frame, theme.panel, new Color(0.24f, 0.13f, 0.075f));
            var portrait = MenuTheme.Rect("Spinning dwarf", frame);
            portrait.sizeDelta = new Vector2(128f, 128f);
            _portrait = portrait.gameObject.AddComponent<RawImage>();
            _portrait.texture = theme.loadingDwarfHead;
            _portrait.uvRect = new Rect(0f, 0f, CellSize, CellSize);
            _portrait.raycastTarget = false;
            _portrait.enabled = _portrait.texture;

            _status = theme.Label(contents, "Loading status", "", 28f, TextAlignmentOptions.Center);
            MenuTheme.Position(_status.rectTransform, 0f, 151f, 540f, 39f);
        }

        private void Update()
        {
            BlockNavigation();
            double now = Time.realtimeSinceStartupAsDouble;
            float step = Mathf.Min((float)(now - _lastUpdateAt), MaxAnimationStep);
            _lastUpdateAt = now;
            if (_fadeProgress == 1f)
                _coveredDuration += step;
            bool fadeOut = _dismissed && _coveredDuration >= MinimumCoveredDuration;
            _fadeProgress = Mathf.MoveTowards(_fadeProgress, fadeOut ? 0f : 1f, step / FadeDuration);
            _fade.alpha = Mathf.SmoothStep(0f, 1f, _fadeProgress);

            _spinTime = Mathf.Repeat(_spinTime + step, SpinDuration);
            int frame = Mathf.FloorToInt(_spinTime / SpinDuration * AtlasSize * AtlasSize);
            _portrait.uvRect = new Rect(frame % AtlasSize * CellSize, frame / AtlasSize * CellSize, CellSize, CellSize);
            if (fadeOut && _fadeProgress == 0f)
                Destroy(gameObject);
        }

        private void BlockNavigation()
        {
            var eventSystem = EventSystem.current;
            if (_eventSystem == eventSystem)
                return;

            RestoreNavigation();
            _eventSystem = eventSystem;
            if (!_eventSystem)
                return;

            _navigationEnabled = _eventSystem.sendNavigationEvents;
            _eventSystem.sendNavigationEvents = false;
            _eventSystem.SetSelectedGameObject(null);
        }

        private void RestoreNavigation()
        {
            if (_eventSystem)
                _eventSystem.sendNavigationEvents = _navigationEnabled;
        }

        private void OnDestroy()
        {
            RestoreNavigation();
            if (Current != this)
                return;

            Current = null;
            Application.backgroundLoadingPriority = _previousLoadingPriority;
        }
    }
}

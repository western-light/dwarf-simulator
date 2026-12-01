using System;
using System.Collections.Generic;
using DwarfSimulator.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DwarfSimulator.Player.Interactor
{
    public class InteractorUI : MonoBehaviour
    {
        // Retained so existing scenes can be opened without losing their serialized references.
        [SerializeField] private GameObject interactButtonPrefab;
        [SerializeField] private GameObject interactUI;
        [SerializeField] private Transform interactUITransform;
        private JourneyHud _hud;
        private Interactable _target;
        private Player _actor;
        private Action _closed;
        private readonly List<int> _visible = new();
        private InteractionWheelView _wheel;
        private InteractionPresentation[] _presentations = Array.Empty<InteractionPresentation>();
        private string[] _reasons = Array.Empty<string>();
        private Vector2 _pointer;
        private int _selected = -1;
        private IJourneyHudSource _source;
        private MonoBehaviour _sourceBehaviour;
        public bool IsOpen => _target != null;

        private void Awake()
        {
            if (interactUI) interactUI.SetActive(false);
            var root = MenuTheme.Rect("Journey HUD", null);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root.gameObject, gameObject.scene);
            _hud = root.gameObject.AddComponent<JourneyHud>();
            _hud.Build();
            _wheel = _hud.WheelRoot.gameObject.AddComponent<InteractionWheelView>();
            _wheel.Build(_hud);
        }

        private InteractionPresentation Describe(int index)
        {
            var provider = _target.GetComponent<IInteractionPresentation>();
            return provider != null ? provider.DescribeChoice(index, _actor) :
                new InteractionPresentation(_target.ChoiceName(index, _actor), _target.DisplayName);
        }

        public bool Interact(Interactable target, Player interactor, Action onClosed)
        {
            if (IsOpen || !target || !interactor || target.Choices == null) return false;
            _target = target;
            _actor = interactor;
            _selected = target.DefaultChoice(interactor);
            RefreshChoices();
            if (_visible.Count == 0) { _target = null; _actor = null; return false; }
            _closed = onClosed;
            _pointer = Vector2.zero;
            _hud.WheelRoot.gameObject.SetActive(true);
            return true;
        }

        private void RefreshChoices()
        {
            _visible.Clear();
            for (int i = 0; i < _target.Choices.Length; i++)
                if (_target.IsVisible(i, _actor)) _visible.Add(i);
            if (!_visible.Contains(_selected) && _visible.Count > 0)
            {
                _selected = _visible[0];
                foreach (int i in _visible)
                    if (_target.UnavailableReason(i, _actor) == null) { _selected = i; break; }
            }
            RefreshSelection();
        }

        private void RefreshSelection()
        {
            if (_presentations.Length != _visible.Count)
            {
                _presentations = new InteractionPresentation[_visible.Count];
                _reasons = new string[_visible.Count];
            }
            for (int i = 0; i < _visible.Count; i++)
            {
                _presentations[i] = Describe(_visible[i]);
                _reasons[i] = _target.UnavailableReason(_visible[i], _actor);
            }
            _wheel.Present(_presentations, _reasons, _visible.IndexOf(_selected));
        }

        public void UpdateSelection()
        {
            if (!IsOpen) return;
            if (Mouse.current?.rightButton.wasPressedThisFrame == true || Gamepad.current?.buttonEast.wasPressedThisFrame == true)
            { StopInteract(); return; }
            RefreshChoices();
            if (_visible.Count == 0) { StopInteract(); return; }
            var next = InputSystem.actions?.FindAction("Next");
            var previous = InputSystem.actions?.FindAction("Previous");
            float scroll = Mouse.current?.scroll.ReadValue().y ?? 0;
            int step = next?.WasPressedThisFrame() == true || scroll < 0 ? 1 : previous?.WasPressedThisFrame() == true || scroll > 0 ? -1 : 0;
            if (step != 0)
            {
                _selected = _visible[(Mathf.Max(0, _visible.IndexOf(_selected)) + step + _visible.Count) % _visible.Count];
                _pointer = Vector2.zero;
            }
            else
            {
                Vector2 stick = Gamepad.current?.rightStick.ReadValue() ?? Vector2.zero;
                if (HudInput.Gamepad && stick.sqrMagnitude > .25f) _pointer = stick * 150;
                else if (Mouse.current != null && Mouse.current.delta.ReadValue() != Vector2.zero)
                    _pointer = Vector2.ClampMagnitude(_pointer + Mouse.current.delta.ReadValue(), 150);
                if (_pointer.sqrMagnitude > 35 * 35)
                {
                    int index = RadialSelection.Index(_pointer.x, _pointer.y, _visible.Count);
                    if (index >= 0) _selected = _visible[index];
                }
            }
            RefreshSelection();
        }

        public void ConfirmInteract()
        {
            if (!IsOpen) return;
            // Revalidate the source index: occupancy and held items can change while the wheel is open.
            var target = _target;
            var actor = _actor;
            int index = _selected;
            string reason = index < 0 || !target.IsVisible(index, actor) ? "This action is no longer available" : target.UnavailableReason(index, actor);
            StopInteract();
            if (reason != null) ShowMessage(reason);
            else { target.Choices[index]?.OnInteract?.Invoke(actor); actor.NotifyInteract(); }
        }

        public void StopInteract()
        {
            if (!IsOpen && _closed == null) return;
            _target = null; _actor = null;
            _hud.WheelRoot.gameObject.SetActive(false);
            var callback = _closed; _closed = null; callback?.Invoke();
        }

        public void ShowMessage(string text) => _hud.ShowMessage(text);
        public void HideHud() => _hud.Hide();

        public void UpdateHud(Player actor, Interactable target, float progress)
        {
            HudInput.Poll();
            if (target)
            {
                var candidate = target.GetComponent<IJourneyHudSource>();
                if (candidate is MonoBehaviour behaviour) { _source = candidate; _sourceBehaviour = behaviour; }
            }
            JourneyHudData data = _sourceBehaviour && _source != null ? _source.ReadHud(actor) : default;
            if (actor.TryGetComponent<JourneyPlayer>(out var journey)) data.Checkpoint = journey.CheckpointHint;
            _hud.Present(actor, target, progress, IsOpen, data);
        }

        private void OnDestroy()
        {
            var callback = _closed; _closed = null; callback?.Invoke();
            if (_hud) Destroy(_hud.gameObject);
        }
    }
}

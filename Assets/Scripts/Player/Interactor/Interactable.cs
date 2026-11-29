using PurrNet;
using UnityEngine;
using UnityEngine.Events;

namespace DwarfSimulator.Player.Interactor
{
    public class Interactable : NetworkIdentity
    {
        [SerializeField] private Choice[] choices;
        [SerializeField] private string displayName;
        [SerializeField] private bool showTargetFrame = true;

        [Header("Glow")]
        [SerializeField] private bool glow = true;
        [SerializeField] private Color glowColor = new Color(1f, 0.82f, 0.35f);
        [SerializeField, Min(0f)] private float glowIntensity = 0.3f;

        private InteractableGlow _glow;

        public Choice[] Choices => choices;

        private void Awake()
        {
            if (!glow)
                return;
            if (!TryGetComponent(out _glow))
                _glow = gameObject.AddComponent<InteractableGlow>();
            _glow.Configure(glowColor, glowIntensity);
        }

        public void SetFocused(bool focused)
        {
            if (_glow != null)
                _glow.Focused = focused;
        }

        public void SetGlowSuppressed(bool suppressed)
        {
            if (_glow != null)
                _glow.Suppressed = suppressed;
        }

        public void SetGlow(Color color, float intensity)
        {
            glowColor = color;
            glowIntensity = intensity;
            if (_glow != null)
                _glow.Configure(color, intensity);
        }
        public string DisplayName => string.IsNullOrEmpty(displayName) ? gameObject.name : displayName;
        public bool ShowTargetFrame => showTargetFrame;

        public void AddChoice(Choice choice)
        {
            int length = choices == null ? 0 : choices.Length;
            System.Array.Resize(ref choices, length + 1);
            choices[length] = choice;
        }

        public void SetDisplayName(string value) => displayName = value;

        public bool IsVisible(int index, Player player)
        {
            if (choices == null || index < 0 || index >= choices.Length || choices[index] == null)
                return false;
            var provider = GetComponent<IInteractionVisibility>();
            return provider == null || provider.IsChoiceVisible(index, player);
        }

        public string UnavailableReason(int index, Player player)
        {
            var provider = GetComponent<IInteractionAvailability>();
            return provider != null ? provider.UnavailableReason(index, player) : null;
        }

        public string ChoiceName(int index, Player player)
        {
            var provider = GetComponent<IInteractionLabel>();
            return provider != null ? provider.ChoiceName(index, player, choices[index].Name) : choices[index].Name;
        }

        public int DefaultChoice(Player player)
        {
            if (choices == null)
                return -1;
            int first = -1;
            for (int i = 0; i < choices.Length; i++)
            {
                if (!IsVisible(i, player) || choices[i].MenuOnly || UnavailableReason(i, player) != null)
                    continue;
                if (first < 0)
                    first = i;
                if (choices[i].Default)
                    return i;
            }
            return first;
        }
    }

    public interface IInteractionAvailability
    {
        string UnavailableReason(int choiceIndex, Player player);
    }

    public interface IInteractionVisibility
    {
        bool IsChoiceVisible(int choiceIndex, Player player);
    }

    public interface IInteractionLabel
    {
        string ChoiceName(int choiceIndex, Player player, string defaultName);
    }

    [System.Serializable]
    public class Choice
    {
        public string Name;
        public Sprite Icon;
        public Color Color;
        public UnityEvent<Player> OnInteract;
        public bool Default;
        public bool MenuOnly;
    }
}
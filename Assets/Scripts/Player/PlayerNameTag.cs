using DwarfSimulator.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace DwarfSimulator.Player
{
    // In-game pseudo above each other gnome, in the colour of its team, always facing the camera.
    // Hidden for the local player, far away, and while the gnome's model is hidden (respawn, cinematics).
    [DisallowMultipleComponent]
    public sealed class PlayerNameTag : MonoBehaviour
    {
        private const float MaxDistance = 55f;

        private Player _player;
        private TextMeshPro _label;
        private Renderer _body;
        private float _height = 1.6f;
        private string _shownName;
        private int _shownTeam = -1;

        private void Awake() => _player = GetComponent<Player>();

        private void Start()
        {
            var collider = GetComponent<Collider>();
            if (collider && collider.bounds.size.y > .1f)
                _height = collider.bounds.max.y - transform.position.y + .45f;
            _body = GetComponentInChildren<SkinnedMeshRenderer>(true);

            var root = new GameObject("Name tag", typeof(RectTransform));
            root.transform.SetParent(transform, false);
            _label = root.AddComponent<TextMeshPro>();
            var theme = Resources.Load<MenuTheme>("DwarfMenuTheme");
            if (theme && theme.font) _label.font = theme.font;
            _label.alignment = TextAlignmentOptions.Center;
            _label.textWrappingMode = TextWrappingModes.NoWrap;
            _label.fontSize = 3.2f;
            _label.rectTransform.sizeDelta = new Vector2(6f, 1f);
            _label.outlineWidth = .22f;
            _label.outlineColor = new Color32(20, 16, 12, 255);
            _label.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            _label.gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            if (!_label || !_player) return;
            var camera = Camera.main;
            string pseudo = _player.DisplayName;
            bool show = camera && !string.IsNullOrEmpty(pseudo) && _player.isSpawned && !_player.isOwner &&
                        (!_body || (_body.enabled && _body.gameObject.activeInHierarchy));
            Vector3 anchor = transform.position + Vector3.up * _height;
            float distance = camera ? Vector3.Distance(camera.transform.position, anchor) : 0f;
            show &= distance < MaxDistance;
            if (_label.gameObject.activeSelf != show) _label.gameObject.SetActive(show);
            if (!show) return;

            if (pseudo != _shownName)
            {
                _shownName = pseudo;
                if (_label.font) _label.font.TryAddCharacters(pseudo);
                _label.text = pseudo;
            }
            int team = _player.JourneyTeam;
            if (team != _shownTeam)
            {
                _shownTeam = team;
                _label.color = team > 0 ? Color.Lerp(JourneyTeams.TeamColor(team), Color.white, .25f) : Color.white;
            }

            // Grows a little with distance so it stays readable, and always faces the camera.
            _label.transform.SetPositionAndRotation(anchor, camera.transform.rotation);
            _label.transform.localScale = Vector3.one * Mathf.Clamp(distance * .045f, .55f, 1.8f) / Mathf.Max(.01f, transform.lossyScale.y);
        }
    }
}

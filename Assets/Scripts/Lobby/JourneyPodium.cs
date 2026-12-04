using TMPro;
using UnityEngine;

namespace DwarfSimulator.Lobby
{
    // The finish podium on Sunset Beach: each step raises the flag and the name of the crew that earned it.
    internal sealed class JourneyPodium : MonoBehaviour
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private JourneyChallengeBoard _board;
        private Renderer[] _flags;
        private TMP_Text[] _labels;
        private readonly int[] _shown = new int[3];
        private MaterialPropertyBlock _block;
        private float _next;

        internal void Configure(JourneyChallengeBoard board, Renderer[] flags, TMP_Text[] labels)
        {
            _board = board;
            _flags = flags;
            _labels = labels;
            _block = new MaterialPropertyBlock();
            for (int i = 0; i < _flags.Length; i++) Show(i, 0);
        }

        private void Update()
        {
            if (!_board || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + .5f;
            for (int place = 0; place < _flags.Length; place++)
            {
                int team = _board.FinishedTeam(place);
                if (team != _shown[place]) Show(place, team);
            }
        }

        private void Show(int place, int team)
        {
            _shown[place] = team;
            var flag = _flags[place];
            if (flag)
            {
                flag.gameObject.SetActive(team > 0);
                if (team > 0)
                {
                    var color = DwarfSimulator.Player.JourneyTeams.TeamColor(team);
                    _block.SetColor(BaseColor, color);
                    _block.SetColor(ColorId, color);
                    flag.SetPropertyBlock(_block);
                }
            }
            if (_labels[place])
                _labels[place].text = team > 0 ? "TEAM " + team : "?";
        }
    }
}

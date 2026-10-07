using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Assets.Scripts.Match
{
    /// <summary>
    /// Affichage du match, dans la scène de jeu (l'UI ne fait pas partie des arènes) : scores, temps, messages.
    /// Suit le MatchController de l'arène chargée, qui ne connaît pas l'UI.
    /// </summary>
    public class MatchHud : MonoBehaviour
    {
        public static MatchHud Instance { get; private set; }

        [Tooltip("Textes de score, dans l'ordre des équipes. S'il y a plus d'équipes que de textes, le premier est dupliqué et les scores sont alignés")]
        [SerializeField] private List<Text> scoreTexts = new();
        [Tooltip("Visible pendant la pause après un but et en fin de match")]
        [SerializeField] private CanvasGroup pointsCanvas;
        [Tooltip("Temps restant (mode TimeLimit) ou objectif de points")]
        [SerializeField] private Text timerText;
        [Tooltip("Messages : but, mort subite, victoire...")]
        [SerializeField] private Text messageText;

        private MatchController _match;
        private readonly List<Text> _teamTexts = new();
        private readonly List<int> _shownScores = new();
        private string _goalMessage = "";
        private string _endMessage = "";
        private string _shownMessage;
        private int _shownTimer = int.MinValue;
        private bool? _pointsShown;

        void Awake()
        {
            Instance = this;
            ShowPoints(false);
            SetMessage("");
        }

        void OnEnable()
        {
            GameEvents.GoalScored += OnGoalScored;
            GameEvents.MatchEnded += OnMatchEnded;
        }

        void OnDisable()
        {
            GameEvents.GoalScored -= OnGoalScored;
            GameEvents.MatchEnded -= OnMatchEnded;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>Texte de score d'une équipe (pour les effets), ou null</summary>
        public Text GetScoreText(TeamState team) => team != null && team.Index < _teamTexts.Count ? _teamTexts[team.Index] : null;

        void Update()
        {
            var match = MatchController.Instance;
            if (match == null) return;
            if (match != _match) Bind(match);

            var teams = match.Teams;
            for (int i = 0; i < teams.Count && i < _teamTexts.Count; i++)
            {
                if (_teamTexts[i] == null || _shownScores[i] == teams[i].Score) continue;
                _shownScores[i] = teams[i].Score;
                _teamTexts[i].text = teams[i].Score.ToString();
            }

            ShowPoints(match.Phase == MatchPhase.GoalPause || match.Phase == MatchPhase.Finished);
            SetMessage(match.Phase == MatchPhase.GoalPause ? _goalMessage
                : match.Phase == MatchPhase.Finished ? _endMessage
                : match.IsSuddenDeath ? "Mort subite !"
                : "");
            UpdateTimer(match);
        }

        /// <summary>Associe un texte de score à chaque équipe du match (en dupliquant le premier s'il en manque)</summary>
        private void Bind(MatchController match)
        {
            _match = match;
            _teamTexts.Clear();
            _shownScores.Clear();
            _shownTimer = int.MinValue;

            var teams = match.Teams;
            var template = scoreTexts.FirstOrDefault(t => t != null);
            bool created = false;
            for (int i = 0; i < teams.Count; i++)
            {
                var text = i < scoreTexts.Count ? scoreTexts[i] : null;
                if (text == null && template != null)
                {
                    text = Instantiate(template, template.transform.parent);
                    text.name = $"Score {teams[i].Name}";
                    created = true;
                }
                // Le score prend la couleur de l'équipe, comme ses joueurs
                if (text != null && match.Mode.applyTeamColors) text.color = teams[i].Color;
                _teamTexts.Add(text);
                _shownScores.Add(int.MinValue);
            }

            // Textes en trop pour ce mode (ex : 4 textes pour un 1v1)
            for (int i = teams.Count; i < scoreTexts.Count; i++)
                if (scoreTexts[i] != null) scoreTexts[i].text = "";

            if (created) AlignScores(template);
        }

        private void AlignScores(Text template)
        {
            var shown = _teamTexts.Where(t => t != null).ToList();
            float spacing = Mathf.Max(template.rectTransform.rect.width, 120f) * 1.1f;
            float y = template.rectTransform.anchoredPosition.y;
            for (int i = 0; i < shown.Count; i++)
                shown[i].rectTransform.anchoredPosition = new Vector2((i - (shown.Count - 1) * 0.5f) * spacing, y);

            // Les autres textes à côté des scores (le séparateur "-" du 1v1) n'ont plus de sens
            foreach (Transform child in template.transform.parent)
                if (child.TryGetComponent<Text>(out var other) && !shown.Contains(other) && other != timerText && other != messageText)
                    child.gameObject.SetActive(false);
        }

        private void OnGoalScored(GoalInfo info) =>
            _goalMessage = info.ScoringTeam != null ? $"But pour {info.ScoringTeam.Name} !" : "But contre son camp !";

        private void OnMatchEnded(TeamState winner) =>
            _endMessage = winner != null ? $"{winner.Name} gagne !" : "Égalité !";

        private void ShowPoints(bool show)
        {
            if (pointsCanvas == null || _pointsShown == show) return;
            _pointsShown = show;
            pointsCanvas.alpha = show ? 1f : 0f;
        }

        private void SetMessage(string message)
        {
            if (messageText == null || message == _shownMessage) return;
            _shownMessage = message;
            messageText.text = message;
            messageText.enabled = !string.IsNullOrEmpty(message);
        }

        private void UpdateTimer(MatchController match)
        {
            if (timerText == null) return;

            // -1 : objectif de points, -2 : mort subite, sinon secondes restantes
            int shown = match.Mode.winCondition == WinCondition.ScoreLimit ? -1
                : match.IsSuddenDeath ? -2
                : Mathf.CeilToInt(match.TimeLeft);
            if (shown == _shownTimer) return;
            _shownTimer = shown;

            timerText.text = shown == -1 ? $"Premier à {match.Mode.scoreToWin}"
                : shown == -2 ? "Mort subite"
                : $"{shown / 60}:{shown % 60:00}";
        }
    }
}

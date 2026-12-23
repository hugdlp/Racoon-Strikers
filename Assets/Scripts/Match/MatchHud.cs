using System.Collections;
using System.Collections.Generic;
using Assets.Scripts.Core;
using Assets.Scripts.Menus;
using UnityEngine;
using UnityEngine.UIElements;

namespace Assets.Scripts.Match
{
    /// <summary>
    /// Affichage du match, dans la scène de jeu (l'UI ne fait pas partie des arènes) : scores, temps, « GOAL », mort subite.
    /// Suit le MatchController de l'arène chargée, qui ne connaît pas l'UI ; s'efface sans match, en pause et en fin de match.
    /// Écran « hud » de GameUI.uxml, partagé avec le <see cref="MatchMenu"/>.
    /// </summary>
    public class MatchHud : MonoBehaviour
    {
        public static MatchHud Instance { get; private set; }

        [SerializeField] private UIDocument document;

        private VisualElement _hud, _scoreRow;
        private Label _timer, _message, _goal;
        private MatchController _match;
        private bool _bound; // _match détruit avec l'arène devient "null" : on ne peut pas s'y fier pour savoir s'il faut délier
        private readonly List<Label> _scores = new();
        private Coroutine _goalRoutine;

        /// <summary>Un match est affiché</summary>
        public bool IsBound => _bound;

        void Awake() => Instance = this;

        void OnEnable() => GameEvents.GoalScored += OnGoalScored;

        void OnDisable() => GameEvents.GoalScored -= OnGoalScored;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Start()
        {
            if (document == null) document = FindAnyObjectByType<UIDocument>();
            var root = document != null ? document.rootVisualElement : null;
            if (root == null)
            {
                Debug.LogError("[HUD] Pas d'interface dans la scène : menu Raccoon Strikers > Installer l'interface.", this);
                enabled = false;
                return;
            }
            _hud = root.Q("hud");
            _scoreRow = root.Q("score");
            _timer = root.Q<Label>("timer");
            _message = root.Q<Label>("message");
            _goal = root.Q<Label>("goal");
            Show(_goal, false);
        }

        void Update()
        {
            var match = MatchController.Instance;
            var menu = MatchMenu.Instance;
            Show(_hud, match != null && (menu == null || menu.State == MatchMenu.MenuState.Playing));
            if (match == null)
            {
                _bound = false;
                return;
            }
            if (!_bound || match != _match) Bind(match);

            // Test des objets : ni score ni fin de manche (chrono arrêté) ; le bandeau « TEST DES OBJETS » suffit
            if (match.IsItemTest)
            {
                foreach (var s in _scores) SetText(s, "");
                SetText(_timer, "");
                SetText(_message, "");
                return;
            }

            for (int i = 0; i < _scores.Count && i < match.Teams.Count; i++) SetText(_scores[i], match.Teams[i].Score.ToString());
            SetText(_timer, match.Mode.winCondition == WinCondition.ScoreLimit ? UITexts.FirstTo(match.Mode.scoreToWin) : UITexts.Time(Mathf.CeilToInt(match.TimeLeft)));
            SetText(_message, match.IsSuddenDeath && match.Phase != MatchPhase.Finished ? UITexts.SuddenDeath : "");
        }

        /// <summary>Un score par équipe, de sa couleur, séparés par des tirets</summary>
        private void Bind(MatchController match)
        {
            _match = match;
            _bound = true;
            _scores.Clear();
            _scoreRow.Clear();
            _hud.EnableInClassList("compact", match.Teams.Count > 2);
            for (int i = 0; i < match.Teams.Count; i++)
            {
                if (i > 0) _scoreRow.Add(ScoreLabel("-", Color.white));
                var label = ScoreLabel("0", match.Mode.applyTeamColors ? match.Teams[i].Color : Color.white);
                _scoreRow.Add(label);
                _scores.Add(label);
            }
            if (_goalRoutine != null) StopCoroutine(_goalRoutine);
            Show(_goal, false);
        }

        private static Label ScoreLabel(string text, Color color)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList("score-text");
            label.style.color = color;
            return label;
        }

        /// <summary>Fait bondir le score d'une équipe (but)</summary>
        public void PunchScore(TeamState team, float scale, float duration)
        {
            if (team != null && team.Index < _scores.Count) StartCoroutine(Punch(_scores[team.Index], scale, duration));
        }

        private static IEnumerator Punch(VisualElement target, float scale, float duration)
        {
            for (float t = 0; t < duration; t += Time.unscaledDeltaTime)
            {
                float k = 1f - t / duration;
                target.style.scale = new Scale(Vector3.one * (1f + (scale - 1f) * k * k));
                yield return null;
            }
            target.style.scale = new Scale(Vector3.one);
        }

        private void OnGoalScored(GoalInfo info)
        {
            if (_goal == null) return;
            if (_goalRoutine != null) StopCoroutine(_goalRoutine);
            _goalRoutine = StartCoroutine(GoalRoutine(info));
        }

        /// <summary>« GOAL » en travers de l'écran : tombe sur l'image, tient le temps de la pause, s'efface avant la remise en jeu</summary>
        private IEnumerator GoalRoutine(GoalInfo info)
        {
            _goal.text = info.ScoringTeam != null ? UITexts.Goal : UITexts.OwnGoal;
            _goal.style.fontSize = info.ScoringTeam != null ? 170 : 110;
            _goal.style.color = info.ScoringTeam != null ? info.ScoringTeam.Color : Color.white;
            Show(_goal, true);
            const float land = 0.18f;
            float hold = _match != null ? Mathf.Clamp(_match.Mode.goalPauseDuration - 0.8f, 0.8f, 1.6f) : 1.4f;
            for (float t = 0; t < land + hold + 0.2f; t += Time.unscaledDeltaTime)
            {
                float scale = t < land ? Mathf.Lerp(2.2f, 1f, t / land) : 1f + 0.03f * Mathf.Sin((t - land) * 9f) * Mathf.Exp(-(t - land) * 4f);
                _goal.style.scale = new Scale(Vector3.one * scale);
                _goal.style.opacity = t < land ? t / land : Mathf.Clamp01((land + hold + 0.2f - t) / 0.2f);
                yield return null;
            }
            Show(_goal, false);
            _goalRoutine = null;
        }

        private static void SetText(Label label, string text)
        {
            if (label.text != text) label.text = text;
        }

        private static void Show(VisualElement element, bool visible)
        {
            var display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (element.style.display != display) element.style.display = display;
        }
    }
}

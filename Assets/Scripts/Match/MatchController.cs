using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Bot;
using Assets.Scripts.Core;
using Assets.Scripts.Player;
using Assets.Scripts.Puck;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

namespace Assets.Scripts.Match
{
    public enum MatchPhase { Kickoff, Playing, GoalPause, Finished }

    /// <summary>
    /// Déroulé d'un match dans son arène : sur la racine du prefab d'arène, à côté de l'ArenaDefinition.
    /// Crée les équipes du mode de jeu, place les joueurs, complète avec des bots, compte les buts,
    /// gère la victoire et les remises en jeu. L'affichage est fait par le MatchHud de la scène.
    /// (Pas de RequireComponent : Unity ajouterait une ArenaDefinition vide aux anciens MatchController de scène.)
    /// </summary>
    public class MatchController : MonoBehaviour
    {
        public static MatchController Instance { get; private set; }

        [Tooltip("Règles de cette arène : équipes, joueurs par équipe (les places libres sont prises par des bots), victoire. Vide = 1v1")]
        [FormerlySerializedAs("defaultMode")]
        [SerializeField] private GameModeConfig mode;
        [Tooltip("Palet de l'arène. Vide = cherché dans le prefab")]
        [SerializeField] private PuckController puck;

        [Header("Bots")]
        [Tooltip("Prefab utilisé pour les bots. Vide = prefab joueur du PlayerInputManager (son PlayerInput est retiré)")]
        [SerializeField] private GameObject botPrefab;

        private ArenaDefinition _arena;
        private GameModeConfig _mode;
        private readonly List<TeamState> _teams = new();
        private PlayerInputManager _inputManager;
        private MatchPhase _phase = MatchPhase.Kickoff;
        private float _timeLeft;
        private bool _suddenDeath;
        private Coroutine _flowCoroutine;
        private int _botCounter;

        public ArenaDefinition Arena => _arena;
        public GameModeConfig Mode => _mode;
        public IReadOnlyList<TeamState> Teams => _teams;
        public MatchPhase Phase => _phase;
        /// <summary>Temps restant en mode TimeLimit (secondes)</summary>
        public float TimeLeft => _timeLeft;
        public bool IsSuddenDeath => _suddenDeath;
        /// <summary>Point d'engagement du palet (centre de l'arène)</summary>
        public Vector3 KickoffPosition => _arena.PuckSpawnPosition;

        void Awake()
        {
            _arena = GetComponent<ArenaDefinition>();
            if (_arena == null || _arena.IsEmpty)
            {
                // Ancien câblage (MatchController dans la scène) : c'est l'arène chargée qui gère le match
                Debug.LogError($"[Match] {name} : le MatchController doit être sur la racine d'un prefab d'arène, à côté d'une ArenaDefinition remplie (buts, engagement). Il est désactivé.", this);
                enabled = false;
                return;
            }

            if (Instance != null && Instance != this)
                Debug.LogWarning($"[Match] Deux arènes actives ({Instance.name} et {name}) : c'est {name} qui gère le match.", this);
            Instance = this;
            _mode = mode != null ? mode : GameModeConfig.CreateDefault();

            if (puck == null) puck = GetComponentInChildren<PuckController>(true);
            if (puck == null) puck = FindAnyObjectByType<PuckController>();
            if (puck != null) puck.LaunchOnStart = false;
            else Debug.LogWarning($"[Match] Pas de palet dans l'arène {name}.", this);

            // Point d'engagement lu une seule fois, avant que quoi que ce soit ne bouge
            if (_arena.puckSpawn != null && _arena.puckSpawn.GetComponentInParent<PuckController>() != null)
                Debug.LogWarning("[Match] 'Puck Spawn' pointe vers le palet lui-même : on prend sa position de départ comme point d'engagement. " +
                                 "Mettez plutôt un objet vide au centre du terrain, ou laissez le champ vide (= position de l'arène).", _arena);
            _arena.CachePuckSpawn();

            CreateTeams();
        }

        void Start()
        {
            _inputManager = PlayerInputManager.instance != null ? PlayerInputManager.instance : FindAnyObjectByType<PlayerInputManager>();
            if (_inputManager != null)
            {
                _inputManager.onPlayerJoined += OnPlayerJoined;
                _inputManager.onPlayerLeft += OnPlayerLeft;
            }

            // Joueurs déjà présents dans la scène ou ayant rejoint avant ce Start
            foreach (var input in PlayerInput.all.ToList()) OnPlayerJoined(input);

            if (_mode.fillWithBots) FillWithBots();
            StartNewMatch();
        }

        void OnDestroy()
        {
            if (_inputManager != null)
            {
                _inputManager.onPlayerJoined -= OnPlayerJoined;
                _inputManager.onPlayerLeft -= OnPlayerLeft;
            }
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            if (_phase == MatchPhase.Playing && _mode.winCondition == WinCondition.TimeLimit && !_suddenDeath)
            {
                _timeLeft -= Time.deltaTime;
                if (_timeLeft <= 0)
                {
                    _timeLeft = 0;
                    OnTimeUp();
                }
            }
        }

        #region Équipes
        private void CreateTeams()
        {
            for (int i = 0; i < _mode.teams.Count; i++)
            {
                var goal = _arena.GetGoal(i)?.goal;
                if (goal == null)
                    Debug.LogWarning($"[Match] Aucun but pour l'équipe {i} ({_mode.teams[i].name}) dans l'arène {name} : elle ne peut pas encaisser de but.", this);
                _teams.Add(new TeamState(i, _mode.teams[i], goal));
            }
        }

        public TeamState GetTeam(PlayerController player) => player == null ? null : _teams.FirstOrDefault(t => t.Players.Contains(player));

        public IEnumerable<TeamState> GetOpponents(TeamState team) => _teams.Where(t => t != team);
        #endregion

        #region Joueurs et bots
        private void OnPlayerJoined(PlayerInput input)
        {
            var player = input.GetComponent<PlayerController>();
            if (player == null || GetTeam(player) != null || _teams.Count == 0) return;

            var team = FindTeamWithRoom();
            if (team == null)
            {
                // Plus de place : le joueur prend la place d'un bot (dans l'équipe qui a le moins d'humains)
                var bot = _teams
                    .OrderBy(t => t.Players.Count(p => p != null && !p.IsBot))
                    .SelectMany(t => t.Players)
                    .FirstOrDefault(p => p != null && p.IsBot);
                if (bot != null)
                {
                    team = GetTeam(bot);
                    team.Players.Remove(bot);
                    Destroy(bot.gameObject);
                }
            }
            if (team == null)
            {
                team = _teams.OrderBy(t => t.Players.Count).First();
                Debug.LogWarning($"[Match] Le mode {_mode.displayName} est complet : {input.name} est ajouté en surnombre à {team.Name}.", this);
            }

            AddPlayer(player, team);
            PlaceAtSpawn(player);
        }

        private void OnPlayerLeft(PlayerInput input)
        {
            var player = input.GetComponent<PlayerController>();
            var team = GetTeam(player);
            if (team == null) return;

            team.Players.Remove(player);
            if (_mode.fillWithBots && _phase != MatchPhase.Finished && team.HasRoom) SpawnBot(team);
        }

        private TeamState FindTeamWithRoom() => _teams
            .Where(t => t.HasRoom)
            .OrderBy(t => (float)t.Players.Count / t.Capacity)
            .ThenBy(t => t.Index)
            .FirstOrDefault();

        private void AddPlayer(PlayerController player, TeamState team)
        {
            team.Players.Add(player);
            player.AssignTeam(team.Index, team.Color, _mode.applyTeamColors);
        }

        private void FillWithBots()
        {
            foreach (var team in _teams)
                while (team.HasRoom)
                    if (SpawnBot(team) == null) return;
        }

        private PlayerController SpawnBot(TeamState team)
        {
            var prefab = botPrefab != null ? botPrefab : _inputManager != null ? _inputManager.playerPrefab : null;
            if (prefab == null)
            {
                Debug.LogWarning("[Match] Impossible de créer un bot : aucun botPrefab ni PlayerInputManager.playerPrefab.", this);
                return null;
            }

            // Instancié sous un parent inactif pour retirer le PlayerInput avant son activation
            // (sinon il rejoindrait la partie comme un humain et prendrait un périphérique)
            var holder = new GameObject("BotSpawnHolder");
            holder.SetActive(false);
            var go = Instantiate(prefab, holder.transform);
            var playerInput = go.GetComponent<PlayerInput>();
            if (playerInput != null) DestroyImmediate(playerInput);

            var difficulty = _mode.ResolveBotDifficulty();
            go.name = $"Bot {++_botCounter} ({difficulty.name})";
            go.transform.SetParent(null, false);
            Destroy(holder);

            var player = go.GetComponent<PlayerController>();
            if (player == null)
            {
                Debug.LogWarning("[Match] Le prefab de bot n'a pas de PlayerController.", this);
                Destroy(go);
                return null;
            }

            player.IsBot = true;
            player.ShowAimPreview = false;
            go.AddComponent<BotController>().Initialize(this, difficulty);

            AddPlayer(player, team);
            PlaceAtSpawn(player);
            return player;
        }

        private void PlaceAtSpawn(PlayerController player)
        {
            var team = GetTeam(player);
            if (team == null) return;

            int index = team.Players.IndexOf(player);
            var (position, facing) = _arena.GetSpawn(team.Index, index, Mathf.Max(team.Capacity, team.Players.Count), player.transform.position.y);
            player.PlaceForKickoff(position, facing);
        }

        private void PlaceAllAtSpawn()
        {
            foreach (var team in _teams)
            {
                team.Players.RemoveAll(p => p == null);
                foreach (var player in team.Players) PlaceAtSpawn(player);
            }
        }
        #endregion

        #region Déroulé du match
        private void StartNewMatch()
        {
            if (_flowCoroutine != null) StopCoroutine(_flowCoroutine);

            foreach (var team in _teams) team.Score = 0;
            _timeLeft = _mode.matchDuration;
            _suddenDeath = false;

            _flowCoroutine = StartCoroutine(KickoffRoutine(true));
        }

        private IEnumerator KickoffRoutine(bool resetPlayers)
        {
            _phase = MatchPhase.Kickoff;
            if (puck != null) puck.ResetPos(KickoffPosition);
            if (resetPlayers) PlaceAllAtSpawn();

            yield return new WaitForSeconds(_mode.kickoffDelay);

            if (puck != null) puck.LaunchRandomly();
            _phase = MatchPhase.Playing;
            _flowCoroutine = null;
        }

        /// <summary>Appelé par GoalTriggerNotifier quand un palet entre dans un but</summary>
        public void OnGoal(Collider goalCollider, PuckController scoredPuck)
        {
            if (_phase != MatchPhase.Playing) return;

            var conceding = _teams.FirstOrDefault(t => t.Goal == goalCollider);
            if (conceding == null) return; // but non utilisé par ce mode

            var scorer = scoredPuck.LastStriker != null ? scoredPuck.LastStriker.GetComponent<PlayerController>() : null;
            var scorerTeam = GetTeam(scorer);

            // Le point va à l'équipe du dernier frappeur. But contre son camp : à l'adversaire en 2 équipes, personne sinon
            TeamState scoring = scorerTeam != null && scorerTeam != conceding ? scorerTeam
                : _teams.Count == 2 ? _teams.First(t => t != conceding)
                : null;

            if (scoring != null) scoring.Score++;

            GameEvents.RaiseGoalScored(new GoalInfo
            {
                Puck = scoredPuck,
                ScoringTeam = scoring,
                ConcedingTeam = conceding,
                Scorer = scorer,
                Goal = goalCollider,
                Point = scoredPuck.transform.position,
            });

            // Le palet s'arrête dans le but (sinon il traverse le filet et sort de l'écran) ; il revient au centre à l'engagement
            scoredPuck.Freeze();

            bool isWinningGoal = scoring != null && (_mode.winCondition == WinCondition.ScoreLimit
                ? scoring.Score >= _mode.scoreToWin
                : _suddenDeath);

            if (isWinningGoal) EndMatch(scoring);
            else _flowCoroutine = StartCoroutine(GoalRoutine());
        }

        private IEnumerator GoalRoutine()
        {
            _phase = MatchPhase.GoalPause;
            yield return new WaitForSeconds(_mode.goalPauseDuration);
            yield return KickoffRoutine(_mode.resetPlayersAfterGoal);
        }

        private void OnTimeUp()
        {
            int best = _teams.Max(t => t.Score);
            var leaders = _teams.Where(t => t.Score == best).ToList();

            if (leaders.Count == 1) EndMatch(leaders[0]);
            else if (_mode.suddenDeathOnTie) _suddenDeath = true;
            else EndMatch(null);
        }

        private void EndMatch(TeamState winner)
        {
            if (_flowCoroutine != null) StopCoroutine(_flowCoroutine);
            _phase = MatchPhase.Finished;
            GameEvents.RaiseMatchEnded(winner);
            _flowCoroutine = StartCoroutine(RestartRoutine());
        }

        private IEnumerator RestartRoutine()
        {
            yield return new WaitForSeconds(_mode.restartDelay);
            StartNewMatch();
        }
        #endregion
    }
}

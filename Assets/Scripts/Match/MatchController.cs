using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Bot;
using Assets.Scripts.Core;
using Assets.Scripts.Items;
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
    /// Les choix du menu d'avant-match (<see cref="MatchSettings"/>) fixent le nombre d'humains attendus, de bots et leur niveau.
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
        private MatchSettings _settings;
        private BotDifficulty _difficulty;
        private readonly List<TeamState> _teams = new();
        private readonly List<PlayerController> _bots = new();
        private readonly List<PlayerInput> _pendingJoins = new();
        private PlayerInputManager _inputManager;
        private MatchPhase _phase = MatchPhase.Kickoff;
        private float _timeLeft;
        private bool _suddenDeath;
        private Coroutine _flowCoroutine;
        private int _botCounter;
        private ItemSpawner _items;

        public ArenaDefinition Arena => _arena;
        /// <summary>Objets au sol et jauges d'apparition</summary>
        public ItemSpawner Items => _items;
        public GameModeConfig Mode => _mode;
        /// <summary>Des objets apparaissent dans ce match (choix du menu)</summary>
        public bool ItemsEnabled => _settings == null || _settings.Items;
        /// <summary>Mode réglé sur le prefab (lisible sans instancier l'arène ; null = 1v1 par défaut)</summary>
        public GameModeConfig ConfiguredMode => mode;
        /// <summary>Nombre total de places (toutes équipes) du mode réglé sur le prefab</summary>
        public int Capacity => mode != null ? mode.teams.Sum(t => t.playerCount) : 2;
        public IReadOnlyList<TeamState> Teams => _teams;
        public MatchPhase Phase => _phase;
        /// <summary>Temps restant en mode TimeLimit (secondes)</summary>
        public float TimeLeft => _timeLeft;
        public bool IsSuddenDeath => _suddenDeath;
        /// <summary>Point d'engagement du palet (centre de l'arène)</summary>
        public Vector3 KickoffPosition => _arena.PuckSpawnPosition;
        /// <summary>Humains dans le match</summary>
        public int HumanCount => _teams.Sum(t => t.Players.Count(p => p != null && !p.IsBot));
        /// <summary>Réglages des bots : niveau choisi dans le menu, sinon celui du mode</summary>
        public BotDifficulty Difficulty => _difficulty != null ? _difficulty : _mode.ResolveBotDifficulty();
        /// <summary>Mode « Test des objets » : pas de score, pas de fin de manche (un but remet juste le palet au centre)</summary>
        public bool IsItemTest => _settings != null && _settings.ItemTest;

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
            _settings = MatchSettings.Current;
            if (_settings != null)
            {
                _difficulty = BotDifficulty.CreatePreset(_settings.BotLevel);
                _mode = _settings.Apply(_mode);
            }
            ApplyContactRules(_mode);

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

            // Objets (bouton X) : apparition et ramassage pendant le match
            _items = GetComponent<ItemSpawner>();
            if (_items == null) _items = gameObject.AddComponent<ItemSpawner>();
            _items.Initialize(this, _arena);

            if (IsItemTest)
            {
                var test = GetComponent<ItemTestController>();
                if (test == null) test = gameObject.AddComponent<ItemTestController>();
                test.Initialize(this);
            }
        }

        void Start()
        {
            _inputManager = PlayerInputManager.instance != null ? PlayerInputManager.instance : FindAnyObjectByType<PlayerInputManager>();
            if (_inputManager != null)
            {
                // Les événements C# onPlayerJoined / onPlayerLeft ne sont levés que dans ce mode (par défaut le manager fait des SendMessage)
                _inputManager.notificationBehavior = PlayerNotifications.InvokeCSharpEvents;
                _inputManager.onPlayerJoined += OnPlayerJoined;
                _inputManager.onPlayerLeft += OnPlayerLeft;
            }

            // Joueurs déjà présents dans la scène ou ayant rejoint avant ce Start
            foreach (var input in PlayerInput.all.ToList()) Join(input);

            FillWithBots();
            UpdateJoining();
            StartNewMatch();
        }

        void OnDestroy()
        {
            if (_inputManager != null)
            {
                _inputManager.onPlayerJoined -= OnPlayerJoined;
                _inputManager.onPlayerLeft -= OnPlayerLeft;
            }
            // Les bots sont à ce match : ils partent avec l'arène (les humains restent)
            foreach (var bot in _bots)
                if (bot != null) Destroy(bot.gameObject);
            _bots.Clear();
            if (Instance == this)
            {
                Instance = null;
                ApplyContactRules(null);
            }
        }

        /// <summary>
        /// Règles de contact du mode : collisions entre joueurs (calque Player contre lui-même, ignoré par défaut dans le projet)
        /// et friendly fire. null = retour aux réglages du projet entre deux matchs.
        /// </summary>
        private static void ApplyContactRules(GameModeConfig rules)
        {
            PlayerController.FriendlyFire = rules == null || rules.friendlyFire;
            int playerLayer = LayerMask.NameToLayer("Player");
            if (playerLayer >= 0) Physics.IgnoreLayerCollision(playerLayer, playerLayer, rules == null || !rules.playerCollisions);
        }

        void Update()
        {
            if (_pendingJoins.Count > 0)
            {
                var joins = _pendingJoins.ToList();
                _pendingJoins.Clear();
                foreach (var input in joins)
                    if (input != null) Join(input);
            }

            if (_phase == MatchPhase.Playing && _mode.winCondition == WinCondition.TimeLimit && !_suddenDeath && !IsItemTest)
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
        /// <summary>
        /// Manette qui rejoint en cours de match : l'événement part de l'OnEnable du PlayerInput, avant les Awake
        /// du PlayerController et de ses visuels, donc le joueur est placé au prochain Update.
        /// </summary>
        private void OnPlayerJoined(PlayerInput input) => _pendingJoins.Add(input);

        private void Join(PlayerInput input)
        {
            var player = input.GetComponent<PlayerController>();
            if (player == null || GetTeam(player) != null || _teams.Count == 0) return;

            var team = ChosenTeam(input) ?? FindTeamWithRoom();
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
                    _bots.Remove(bot);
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
            UpdateJoining();
        }

        /// <summary>Équipe choisie dans le menu par ce joueur, s'il y reste une place</summary>
        private TeamState ChosenTeam(PlayerInput input) =>
            _settings != null && _settings.TeamOfPlayer.TryGetValue(input.playerIndex, out int index) && index >= 0 && index < _teams.Count && _teams[index].HasRoom
                ? _teams[index] : null;

        private void OnPlayerLeft(PlayerInput input)
        {
            var player = input.GetComponent<PlayerController>();
            var team = GetTeam(player);
            if (team == null) return;

            team.Players.Remove(player);
            // Sans menu, un bot reprend la place ; avec, la place attend que l'humain revienne
            if (_settings == null && _mode.fillWithBots && _phase != MatchPhase.Finished && team.HasRoom) SpawnBot(team);
            UpdateJoining();
        }

        /// <summary>Avec le menu (manettes appairées avant le match) : on ne peut rejoindre en cours de match que s'il reste une place libre</summary>
        private void UpdateJoining()
        {
            if (_settings == null || _inputManager == null) return;
            if (FindTeamWithRoom() != null) _inputManager.EnableJoining();
            else _inputManager.DisableJoining();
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

        /// <summary>
        /// Sans menu : toutes les places libres (si le mode le demande). Avec : le nombre de bots choisi,
        /// en laissant leurs places aux humains attendus.
        /// </summary>
        private void FillWithBots()
        {
            int toSpawn;
            if (_settings == null)
            {
                if (!_mode.fillWithBots) return;
                toSpawn = int.MaxValue;
            }
            else
            {
                int free = _teams.Sum(t => Mathf.Max(0, t.Capacity - t.Players.Count));
                int reserved = Mathf.Max(0, _settings.HumanCount - HumanCount);
                toSpawn = Mathf.Min(_settings.BotCount, free - reserved);
            }

            for (int i = 0; i < toSpawn; i++)
            {
                var team = FindTeamWithRoom();
                if (team == null || SpawnBot(team) == null) return;
            }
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

            var difficulty = Difficulty;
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
            _bots.Add(player);

            AddPlayer(player, team);
            PlaceAtSpawn(player);
            return player;
        }

        private void PlaceAtSpawn(PlayerController player)
        {
            if (GetTeam(player) == null) return;
            var (position, facing) = GetRespawn(player);
            player.PlaceForKickoff(position, facing);
        }

        /// <summary>Point d'apparition d'un joueur (mise en jeu, retour après une éjection)</summary>
        public (Vector3 position, Vector3 facing) GetRespawn(PlayerController player)
        {
            var team = GetTeam(player);
            if (team == null) return (player.transform.position, player.Forward);
            int index = Mathf.Max(0, team.Players.IndexOf(player));
            return _arena.GetSpawn(team.Index, index, Mathf.Max(team.Capacity, team.Players.Count), player.transform.position.y);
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
            if (_items != null) _items.ResetForNewMatch();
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
            // Palet en carton (leurre) : il disparaît, pas de point. Testé avant la phase : un leurre ne marque jamais,
            // et s'il entrait pendant une pause ou un engagement il resterait coincé dans le filet (le trigger ne se redéclenche pas)
            if (scoredPuck != null && scoredPuck.IsDecoy)
            {
                var cardboard = scoredPuck.GetComponent<CardboardPuck>();
                if (cardboard != null) cardboard.Vanish();
                return;
            }

            if (_phase != MatchPhase.Playing) return;

            var conceding = _teams.FirstOrDefault(t => t.Goal == goalCollider);
            if (conceding == null) return; // but non utilisé par ce mode

            // Test des objets : pas de point ni de pause, rien ne disparaît ; le palet revient juste au centre
            if (IsItemTest)
            {
                scoredPuck.Freeze();
                if (_flowCoroutine != null) StopCoroutine(_flowCoroutine);
                _flowCoroutine = StartCoroutine(TestRelaunchRoutine(scoredPuck));
                return;
            }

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

        private IEnumerator TestRelaunchRoutine(PuckController scoredPuck)
        {
            yield return new WaitForSeconds(0.5f);
            if (scoredPuck != null) scoredPuck.ResetPos(KickoffPosition);
            yield return new WaitForSeconds(0.3f);
            if (scoredPuck != null) scoredPuck.LaunchRandomly();
            _flowCoroutine = null;
        }

        /// <summary>Test des objets : tout remettre à zéro (objets au sol, en main, caddies, cartons ; palet et joueurs à leur place)</summary>
        public void ResetForItemTest()
        {
            if (_flowCoroutine != null) StopCoroutine(_flowCoroutine);
            if (_items != null) _items.ResetForNewMatch();
            _flowCoroutine = StartCoroutine(KickoffRoutine(true));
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
            _flowCoroutine = _settings != null && _settings.WaitForRematch ? null : StartCoroutine(RestartRoutine());
        }

        /// <summary>Revanche : même arène, mêmes joueurs, scores à zéro</summary>
        public void StartRematch() => StartNewMatch();

        private IEnumerator RestartRoutine()
        {
            yield return new WaitForSeconds(_mode.restartDelay);
            StartNewMatch();
        }
        #endregion
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Bot;
using Assets.Scripts.CameraRig;
using Assets.Scripts.Core;
using Assets.Scripts.Juice;
using Assets.Scripts.Menus;
using Assets.Scripts.Player;
using Assets.Scripts.Tuning;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Assets.Scripts.Match
{
    /// <summary>Écrans du menu, dans l'ordre de la maquette</summary>
    public enum MenuScreen { None, Title, Settings, Credits, Controls, Join, Mode, Teams, Maps, Ready, Modifiers, Pause, Win }

    /// <summary>Chacun pour soi ou deux équipes : fixe aussi les maps proposées et la caméra par défaut</summary>
    public enum PlayStyle { Ffa, Teams }

    /// <summary>
    /// Déroulé des menus : titre, manettes qui rejoignent, bots, mode, équipes, map, réglages du match, puis pause et fin de match.
    /// Ne dessine rien : <see cref="MenuView"/> affiche son état (Assets/UI/GameUI.uxml) et lui renvoie les clics.
    /// Les joueurs rejoignent en appuyant sur un bouton de leur manette (PlayerInputManager) et se déconnectent avec B.
    /// Charge l'arène via l'ArenaLoader et transmet ses choix au MatchController par <see cref="MatchSettings"/>.
    /// </summary>
    public class MatchMenu : MonoBehaviour
    {
        public enum MenuState { Setup, Playing, Paused, Finished }
        public const int MaxPlayers = 4;
        private const int MaxTeamSize = 2;

        public static MatchMenu Instance { get; private set; }

        [Tooltip("Document UI Toolkit (GameUI.uxml), partagé avec le MatchHud. Menu Raccoon Strikers > Installer l'interface")]
        [SerializeField] private UIDocument document;
        [Tooltip("Mémorise les derniers choix (PlayerPrefs)")]
        [SerializeField] private bool rememberChoices = true;
        [Tooltip("Caméra par défaut en équipes. Vide = celle de la scène ; en chacun pour soi, c'est toujours celle de la scène (vue de dessus)")]
        [SerializeField] private CameraProfile teamsCamera;
        [Tooltip("Attente entre la fin du match et l'écran de victoire (s)")]
        [SerializeField] private float winScreenDelay = 1.8f;

        /// <summary>Conditions de victoire proposées dans les modifiers : score à atteindre, ou durée en secondes si le score vaut 0</summary>
        public static readonly (int score, float time)[] WinRules = { (3, 0f), (5, 0f), (7, 0f), (10, 0f), (0, 120f), (0, 180f), (0, 300f) };

        private ArenaLoader _loader;
        private PhysicsTuningController _physics;
        private CameraTuningController _camera;
        private PlayerInputManager _inputManager;
        private MenuView _view;

        private MenuState _state = MenuState.Setup;
        private MenuScreen _screen = MenuScreen.None;
        private MenuScreen _controlsFrom = MenuScreen.Settings;
        private int _cursor;
        private PlayStyle _style = PlayStyle.Teams;
        private int _arenaIndex;
        private int _bots = 1;
        private BotLevel _botLevel = BotLevel.Normal;
        private int _winRule = 1;
        private bool _items = true;
        private bool _itemTest; // mode « Test des objets » : choisi sur la ligne des objets (ON / OFF / TEST)
        private int _physicsIndex;      // 0 = valeurs d'origine, puis les configs du PhysicsTuningController
        private int _cameraIndex = -1;  // -1 = selon le mode, sinon index dans CameraTuningController.Entries
        private float _ignoreInputUntil;
        private readonly Dictionary<int, int> _teamPicks = new();     // playerIndex -> équipe choisie (absent = pas encore)
        private readonly Dictionary<int, Vector2Int> _stickDirections = new();
        private readonly Dictionary<PlayerInput, float> _joinedAt = new();
        private readonly List<PlayerInput> _pendingParks = new();
        private readonly List<ArenaDefinition> _candidates = new();

        /// <summary>Boutons de menu pressés à cette image sur un périphérique</summary>
        private struct Press
        {
            public InputDevice Device;
            public bool Up, Down, Left, Right, Confirm, Back, Start;
            public int Horizontal => Right ? 1 : Left ? -1 : 0;
            public int Vertical => Down ? 1 : Up ? -1 : 0;
            public bool Any => Up || Down || Left || Right || Confirm || Back || Start;
        }

        #region État lu par la vue
        public MenuState State => _state;
        public MenuScreen Screen => _screen;
        /// <summary>Ligne ou tuile sélectionnée dans l'écran</summary>
        public int Cursor => _cursor;
        public PlayStyle Style { get => _style; set => _style = value; }
        public int ArenaIndex { get => _arenaIndex; set => _arenaIndex = Wrap(value, _loader != null ? _loader.Arenas.Count : 0); }
        public int Bots { get => _bots; set => _bots = Mathf.Clamp(value, 0, MaxBots); }
        public BotLevel BotLevel { get => _botLevel; set => _botLevel = value; }
        public int WinRule { get => _winRule; set => _winRule = Wrap(value, WinRules.Length); }
        public bool ItemsEnabled { get => _items; set => _items = value; }
        /// <summary>Mode « Test des objets » au lieu d'un match (pas de score ni de fin de manche, panneau pour se donner les objets)</summary>
        public bool ItemTest { get => _itemTest; set => _itemTest = value; }
        /// <summary>Valeur affichée sur la ligne des objets</summary>
        public string ItemsLabel => _itemTest ? UITexts.Test : _items ? UITexts.On : UITexts.Off;
        /// <summary>0 = valeurs d'origine, puis les configs du PhysicsTuningController dans l'ordre</summary>
        public int PhysicsIndex { get => _physicsIndex; set => _physicsIndex = Wrap(value, 1 + (_physics != null ? _physics.Presets.Count : 0)); }
        /// <summary>-1 = selon le mode, sinon index dans CameraTuningController.Entries (0 = caméra de la scène)</summary>
        public int CameraIndex { get => _cameraIndex; set => _cameraIndex = Wrap(value + 1, 1 + CameraCount) - 1; }
        public ArenaDefinition SelectedArena => _loader != null && _arenaIndex < _loader.Arenas.Count ? _loader.Arenas[_arenaIndex] : null;
        /// <summary>Maps jouables avec ce mode et ce nombre de joueurs</summary>
        public IReadOnlyList<ArenaDefinition> Candidates => _candidates;
        /// <summary>Joueurs humains = manettes (ou clavier) appairées</summary>
        public int Humans => PlayerInput.all.Count;
        /// <summary>Joueurs et bots choisis sur l'écran des manettes</summary>
        public int Seats => Mathf.Min(MaxPlayers, Humans + _bots);
        /// <summary>Joueurs et bots du prochain match : en équipes, les bots s'ajoutent pour que les deux soient égales ; sans bot choisi, trois joueurs font un 2 contre 1</summary>
        public int Participants => _style == PlayStyle.Ffa || _bots == 0 ? Seats : 2 * TeamSize;
        /// <summary>Joueurs dans l'ordre des cartes</summary>
        public List<PlayerInput> Players => PlayerInput.all.OrderBy(p => p.playerIndex).ToList();
        /// <summary>Le dernier à avoir touché le menu est au clavier (pour nommer le bouton à presser)</summary>
        public bool KeyboardInUse { get; private set; } = true;
        /// <summary>Équipe qui a gagné le match affiché par l'écran de fin (null = égalité)</summary>
        public TeamState Winner { get; private set; }
        /// <summary>Le match en cours se joue à deux équipes de plusieurs joueurs</summary>
        public bool TeamMatch => _style == PlayStyle.Teams;
        public string PhysicsLabel => _physicsIndex == 0 || _physics == null ? UITexts.Default : _physics.Presets[_physicsIndex - 1].name.Replace('_', ' ').ToUpperInvariant();
        public string CameraLabel => _cameraIndex < 0 || _camera == null ? UITexts.Auto : _cameraIndex == 0 ? UITexts.TopDown : _camera.Entries[_cameraIndex].Name.ToUpperInvariant();

        /// <summary>Pourquoi on ne peut pas lancer le match, ou null</summary>
        public string StartProblem => Humans == 0 ? UITexts.NoPlayer : SelectedArena == null || !_candidates.Contains(SelectedArena) ? UITexts.NoMap : null;

        private int MaxBots => Mathf.Max(0, MaxPlayers - Humans);
        private int CameraCount => _camera != null ? _camera.Entries.Count : 0;
        /// <summary>Places par équipe en mode équipes</summary>
        public int TeamSize => Seats <= 2 ? 1 : MaxTeamSize;
        /// <summary>L'écran des équipes ne sert qu'à plus de deux : à deux, c'est un contre un</summary>
        public bool NeedsTeams => _style == PlayStyle.Teams && Seats > 2;
        /// <summary>Tous les joueurs ont choisi leur équipe : les bots n'ont plus qu'à compléter</summary>
        public bool AllPicked => Humans > 0 && Players.All(p => PickOf(p) >= 0);
        private int PicksOf(int side) => Players.Count(p => PickOf(p) == side);

        /// <summary>
        /// Équipe de chaque carte (joueurs puis bots) dans le match : en chacun pour soi, une par carte ; en équipes, le choix des joueurs,
        /// puis ceux qui n'ont pas choisi et les bots complètent l'équipe la moins remplie (même règle que le MatchController).
        /// </summary>
        public int[] TeamOfSlots()
        {
            var teams = new int[Participants];
            if (_style == PlayStyle.Ffa)
            {
                for (int i = 0; i < teams.Length; i++) teams[i] = i;
                return teams;
            }
            var players = Players;
            var count = new int[2];
            for (int i = 0; i < teams.Length; i++)
            {
                teams[i] = NeedsTeams && i < players.Count ? PickOf(players[i]) : -1;
                if (teams[i] >= 0 && count[teams[i]] >= TeamSize) teams[i] = -1;
                if (teams[i] >= 0) count[teams[i]]++;
            }
            for (int i = 0; i < teams.Length; i++)
            {
                if (teams[i] >= 0) continue;
                teams[i] = count[1] < count[0] ? 1 : 0;
                count[teams[i]]++;
            }
            return teams;
        }

        /// <summary>Équipe choisie par ce joueur, -1 s'il est encore au milieu</summary>
        public int PickOf(PlayerInput input) => _teamPicks.TryGetValue(input.playerIndex, out int team) ? team : -1;
        #endregion

        void Awake()
        {
            Instance = this;
        }

        void Start()
        {
            _loader = ArenaLoader.Instance != null ? ArenaLoader.Instance : FindAnyObjectByType<ArenaLoader>();
            _physics = FindAnyObjectByType<PhysicsTuningController>();
            _camera = CameraTuningController.Instance != null ? CameraTuningController.Instance : FindAnyObjectByType<CameraTuningController>();
            _inputManager = PlayerInputManager.instance != null ? PlayerInputManager.instance : FindAnyObjectByType<PlayerInputManager>();
            if (_loader == null) Debug.LogWarning("[Menu] Pas d'ArenaLoader dans la scène : aucune arène à proposer.", this);
            if (document == null) document = FindAnyObjectByType<UIDocument>();
            if (document != null && document.rootVisualElement != null) _view = new MenuView(this, document.rootVisualElement);
            else Debug.LogError("[Menu] Pas d'interface dans la scène : menu Raccoon Strikers > Installer l'interface.", this);
            if (_inputManager != null)
            {
                // Les événements C# onPlayerJoined / onPlayerLeft ne sont levés que dans ce mode (par défaut le manager fait des SendMessage)
                _inputManager.notificationBehavior = PlayerNotifications.InvokeCSharpEvents;
                _inputManager.onPlayerJoined += OnPlayerJoined;
            }
            GameEvents.MatchEnded += OnMatchEnded;

            // Première vraie map de la liste (les arènes génériques servent d'entraînement), puis le dernier choix du joueur
            if (_loader != null) _arenaIndex = Mathf.Max(0, _loader.Arenas.ToList().FindIndex(a => a != null && a.name.StartsWith("Map_")));
            LoadChoices();

            // Arène déjà en jeu (posée dans la scène, ou chargée d'office par un outil) : pas de menu, Échap l'ouvre
            if (_loader != null && _loader.Current != null)
            {
                _state = MenuState.Playing;
                return;
            }

            // Le joueur posé d'avance dans la scène (prototype) n'a pas de manette choisie : sur le menu,
            // chacun rejoint en appuyant sur un bouton de la sienne (le clavier compris), pour que joueurs = manettes
            foreach (var input in PlayerInput.all.ToList()) Destroy(input.gameObject);
            ShowSetup(MenuScreen.Title);
        }

        void OnDestroy()
        {
            GameEvents.MatchEnded -= OnMatchEnded;
            if (_inputManager != null) _inputManager.onPlayerJoined -= OnPlayerJoined;
            if (GameFeelController.Paused)
            {
                GameFeelController.Paused = false;
                Time.timeScale = 1f;
            }
            if (Instance == this) Instance = null;
        }

        #region Déroulé
        /// <summary>Affiche un écran d'avant-match (sans match en cours)</summary>
        public void ShowSetup(MenuScreen screen)
        {
            _state = MenuState.Setup;
            foreach (var player in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
                if (!player.IsBot) Park(player, true);
            Open(screen);
        }

        /// <summary>Change d'écran</summary>
        public void Open(MenuScreen screen)
        {
            if (screen == MenuScreen.Controls) _controlsFrom = _screen;
            _screen = screen;
            _cursor = screen == MenuScreen.Mode ? (int)_style : 0;
            if (screen == MenuScreen.Maps || screen == MenuScreen.Ready) RefreshCandidates();
            if (_state != MenuState.Setup || _inputManager == null) return;
            // On ne rejoint que sur l'écran des manettes
            if (screen == MenuScreen.Join) _inputManager.EnableJoining();
            else _inputManager.DisableJoining();
        }

        /// <summary>Écran suivant de la préparation du match</summary>
        public void Next()
        {
            switch (_screen)
            {
                case MenuScreen.Join: if (Humans > 0) Open(MenuScreen.Mode); break;
                case MenuScreen.Mode: Open(NeedsTeams ? MenuScreen.Teams : MenuScreen.Maps); break;
                case MenuScreen.Teams: Open(MenuScreen.Maps); break;
                case MenuScreen.Maps: if (StartProblem == null) Open(MenuScreen.Ready); break;
                case MenuScreen.Ready: StartMatch(); break;
            }
        }

        /// <summary>Retour en arrière</summary>
        public void GoBack()
        {
            switch (_screen)
            {
                case MenuScreen.Settings: SaveChoices(); Open(MenuScreen.Title); break;
                case MenuScreen.Credits:
                case MenuScreen.Join: Open(MenuScreen.Title); break;
                case MenuScreen.Controls: Open(_controlsFrom); break;
                case MenuScreen.Mode: Open(MenuScreen.Join); break;
                case MenuScreen.Teams: Open(MenuScreen.Mode); break;
                case MenuScreen.Maps: Open(NeedsTeams ? MenuScreen.Teams : MenuScreen.Mode); break;
                case MenuScreen.Ready: Open(MenuScreen.Maps); break;
                case MenuScreen.Modifiers: Open(MenuScreen.Ready); break;
                case MenuScreen.Pause: Resume(); break;
            }
        }

        /// <summary>Applique les choix (physique, caméra, réglages du match) et charge l'arène</summary>
        public void StartMatch()
        {
            RefreshCandidates();
            string problem = StartProblem;
            if (problem != null || _loader == null)
            {
                Debug.LogWarning($"[Menu] {problem ?? "Pas d'ArenaLoader"}", this);
                return;
            }

            var settings = new MatchSettings
            {
                HumanCount = Humans, BotCount = Participants - Humans, BotLevel = _botLevel, Items = _items || _itemTest, ItemTest = _itemTest, WaitForRematch = true,
                ScoreToWin = WinRules[_winRule].score, MatchDuration = WinRules[_winRule].time,
            };
            var players = Players;
            var teams = TeamOfSlots();
            for (int i = 0; i < players.Count && i < teams.Length; i++) settings.TeamOfPlayer[players[i].playerIndex] = teams[i];
            MatchSettings.Current = settings;

            if (_physics != null) _physics.SetConfig(_physicsIndex == 0 ? null : _physics.Presets[_physicsIndex - 1]);
            if (_camera != null) _camera.ActivateEntry(_cameraIndex >= 0 ? _cameraIndex : DefaultCamera());
            SaveChoices();

            foreach (var player in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
                if (!player.IsBot) Park(player, false);
            _loader.Load(SelectedArena);
            _state = MenuState.Playing;
            _screen = MenuScreen.None;
        }

        /// <summary>En équipes la caméra « Impasse », en chacun pour soi celle de la scène, vue de dessus</summary>
        private int DefaultCamera()
        {
            if (_style == PlayStyle.Teams && teamsCamera != null)
                for (int i = 0; i < _camera.Entries.Count; i++)
                    if (_camera.Entries[i].Profile == teamsCamera) return i;
            return 0;
        }

        public void Pause()
        {
            if (_state != MenuState.Playing) return;
            _state = MenuState.Paused;
            GameFeelController.Paused = true;
            Time.timeScale = 0f;
            // Mettre en pause pendant une charge ne doit pas tirer (DeactivateInput relâche le bouton de tir)
            foreach (var player in PlayerController.All)
                if (player != null && !player.IsBot) player.CancelCharge();
            SetHumanInput(false);
            _view?.ShowSnapshot(GameSnapshot.Take(Camera.main));
            Open(MenuScreen.Pause);
        }

        public void Resume()
        {
            if (_state != MenuState.Paused) return;
            GameFeelController.Paused = false;
            Time.timeScale = 1f;
            SetHumanInput(true);
            _state = MenuState.Playing;
            _screen = MenuScreen.None;
        }

        private void OnMatchEnded(TeamState winner)
        {
            Winner = winner;
            if (_state == MenuState.Playing && MatchSettings.Current != null) StartCoroutine(WinRoutine());
        }

        private IEnumerator WinRoutine()
        {
            var match = MatchController.Instance;
            yield return new WaitForSeconds(winScreenDelay);
            // Mis en pause pile à la fin : on attend la reprise ; retour au menu : le match n'existe plus
            while (_state == MenuState.Paused) yield return null;
            if (_state != MenuState.Playing || match == null || MatchController.Instance != match) yield break;
            _state = MenuState.Finished;
            SetHumanInput(false);
            _view?.ShowSnapshot(GameSnapshot.Take(Camera.main));
            _ignoreInputUntil = Time.unscaledTime + 0.6f;   // on martelait encore le tir : pas de revanche par accident
            Open(MenuScreen.Win);
        }

        /// <summary>Même match, mêmes joueurs, scores à zéro</summary>
        public void Rematch()
        {
            if (_state != MenuState.Finished) return;
            _state = MenuState.Playing;
            _screen = MenuScreen.None;
            SetHumanInput(true);
            if (MatchController.Instance != null) MatchController.Instance.StartRematch();
        }

        /// <summary>Quitte le match en cours (arène et bots retirés, les humains restent) et revient au menu</summary>
        public void ReturnToMenu(MenuScreen screen = MenuScreen.Title)
        {
            GameFeelController.Paused = false;
            Time.timeScale = 1f;
            if (_loader != null) _loader.Unload();
            MatchSettings.Current = null;
            Winner = null;
            ShowSetup(screen);
        }

        public void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
        #endregion

        #region Manettes (joueurs)
        /// <summary>
        /// Manette qui rejoint pendant le menu : son joueur attend le match, garé. L'objet vient d'être instancié
        /// (l'événement part de l'OnEnable du PlayerInput, avant les Awake du PlayerController et de ses visuels) : garé au prochain Update.
        /// </summary>
        private void OnPlayerJoined(PlayerInput input)
        {
            _joinedAt[input] = Time.unscaledTime;
            _teamPicks.Remove(input.playerIndex);
            if (_state == MenuState.Setup) _pendingParks.Add(input);
        }

        private void ParkPending()
        {
            if (_pendingParks.Count == 0) return;
            foreach (var input in _pendingParks)
            {
                var player = input != null ? input.GetComponent<PlayerController>() : null;
                if (player != null) Park(player, true);
            }
            _pendingParks.Clear();
        }

        /// <summary>Retire un joueur : ses manettes sont libérées (un bouton les fait rejoindre à nouveau)</summary>
        public void Disconnect(PlayerInput input)
        {
            if (input == null) return;
            _joinedAt.Remove(input);
            _teamPicks.Remove(input.playerIndex);
            Destroy(input.gameObject);
        }

        /// <summary>Joueur appairé à ce périphérique, ou null</summary>
        public static PlayerInput PlayerOf(InputDevice device) =>
            device == null ? null : PlayerInput.all.FirstOrDefault(p => p.devices.Contains(device));

        /// <summary>Vient de rejoindre : le bouton qui l'a fait rejoindre ne compte pas aussi comme une commande du menu</summary>
        private bool JustJoined(PlayerInput input) => input != null && _joinedAt.TryGetValue(input, out float at) && Time.unscaledTime < at + 0.3f;

        /// <summary>Un humain attend le match hors du jeu : immobile, sans réagir à sa manette (son PlayerInput reste appairé)</summary>
        private static void Park(PlayerController player, bool park)
        {
            var input = player.GetComponent<PlayerInput>();
            if (park)
            {
                int index = input != null ? input.playerIndex : 0;
                player.PlaceForKickoff(new Vector3(index * 1.5f, player.transform.position.y, 0f), Vector3.right);
                player.enabled = false;
                if (input != null) input.DeactivateInput();
            }
            else
            {
                player.enabled = true;
                if (input != null) input.ActivateInput();
            }
        }

        private static void SetHumanInput(bool active)
        {
            foreach (var input in PlayerInput.all)
            {
                if (active) input.ActivateInput();
                else input.DeactivateInput();
            }
        }

        /// <summary>« GAME » sur l'écran titre : celui qui a validé rejoint directement</summary>
        private void OpenJoin(InputDevice device)
        {
            Open(MenuScreen.Join);
            if (device == null || device is Mouse || _inputManager == null || PlayerOf(device) != null || Humans >= MaxPlayers) return;
            _inputManager.JoinPlayer(pairWithDevice: device);
        }

        /// <summary>Déplace un joueur vers l'équipe de gauche (-1) ou de droite (1), en repassant par le milieu ; une équipe pleine est refusée</summary>
        public void PickTeam(PlayerInput input, int direction)
        {
            if (input == null || direction == 0) return;
            int current = PickOf(input), side = direction < 0 ? 0 : 1;
            if (current == side) return;
            if (current >= 0) _teamPicks.Remove(input.playerIndex);
            else JoinTeam(input, side);
        }

        /// <summary>Met un joueur dans une équipe (0 = gauche, 1 = droite) s'il y reste une place, d'où qu'il vienne</summary>
        public void JoinTeam(PlayerInput input, int side)
        {
            if (input != null && PickOf(input) != side && PicksOf(side) < MaxTeamSize) _teamPicks[input.playerIndex] = side;
        }

        /// <summary>Clic sur la tuile d'un joueur : équipe de gauche, de droite, milieu</summary>
        public void CycleTeam(PlayerInput input)
        {
            if (input == null) return;
            int next = PickOf(input) + 1;
            _teamPicks.Remove(input.playerIndex);
            while (next < 2 && PicksOf(next) >= MaxTeamSize) next++;
            if (next < 2) _teamPicks[input.playerIndex] = next;
        }
        #endregion

        #region Choix
        /// <summary>Survol ou clic d'une ligne</summary>
        public void Select(int cursor) => _cursor = cursor;

        /// <summary>Gauche / droite sur la ligne sélectionnée de l'écran</summary>
        public void Step(int direction)
        {
            switch (_screen)
            {
                case MenuScreen.Join when _cursor == 0: Bots += direction; break;
                case MenuScreen.Join: _botLevel = (BotLevel)Wrap((int)_botLevel + direction, Enum.GetValues(typeof(BotLevel)).Length); break;
                case MenuScreen.Mode: _style = direction < 0 ? PlayStyle.Ffa : PlayStyle.Teams; _cursor = (int)_style; break;
                case MenuScreen.Maps: StepMap(direction); break;
                case MenuScreen.Settings when _cursor == 0: SetVolume(AudioListener.volume + direction * 0.1f); break;
                case MenuScreen.Settings when _cursor == 1: ToggleFullscreen(); break;
                case MenuScreen.Modifiers:
                    if (_cursor == 0) WinRule += direction;
                    else if (_cursor == 1) StepItems(direction);
                    else if (_cursor == 2) PhysicsIndex += direction;
                    else CameraIndex += direction;
                    break;
            }
        }

        /// <summary>Ligne des objets : ON → OFF → TEST (mode « Test des objets ») → ON</summary>
        private void StepItems(int direction)
        {
            int current = _itemTest ? 2 : _items ? 0 : 1;
            int next = Wrap(current + direction, 3);
            _items = next != 1;
            _itemTest = next == 2;
        }

        private static void SetVolume(float volume) => AudioListener.volume = Mathf.Round(Mathf.Clamp01(volume) * 10f) / 10f;

        private static void ToggleFullscreen() =>
            UnityEngine.Screen.fullScreenMode = UnityEngine.Screen.fullScreen ? FullScreenMode.Windowed : FullScreenMode.FullScreenWindow;

        /// <summary>Valide la ligne sélectionnée</summary>
        public void Confirm(InputDevice device = null)
        {
            switch (_screen)
            {
                case MenuScreen.Title:
                    if (_cursor == 0) OpenJoin(device);
                    else if (_cursor == 1) Open(MenuScreen.Settings);
                    else if (_cursor == 2) Open(MenuScreen.Credits);
                    else Quit();
                    break;
                case MenuScreen.Settings:
                    if (_cursor == 2) Open(MenuScreen.Controls);
                    else Step(1);
                    break;
                case MenuScreen.Credits:
                case MenuScreen.Controls: GoBack(); break;
                case MenuScreen.Ready:
                    if (_cursor == 0) StartMatch();
                    else Open(MenuScreen.Modifiers);
                    break;
                case MenuScreen.Teams:
                    // Valider sans avoir choisi = aller dans l'équipe la moins remplie ; on continue quand tout le monde est placé
                    var player = PlayerOf(device);
                    if (AllPicked) Next();
                    else if (player != null && PickOf(player) < 0) JoinTeam(player, PicksOf(1) < PicksOf(0) ? 1 : 0);
                    break;
                case MenuScreen.Modifiers: Step(1); break;
                case MenuScreen.Pause:
                    if (_cursor == 0) Resume();
                    else if (_cursor == 1) Open(MenuScreen.Controls);
                    else ReturnToMenu();
                    break;
                case MenuScreen.Win:
                    if (_cursor == 0) Rematch();
                    else ReturnToMenu(_cursor == 1 ? MenuScreen.Maps : MenuScreen.Title);
                    break;
                default: Next(); break;
            }
        }

        /// <summary>Lignes parcourues avec haut / bas dans cet écran</summary>
        private int RowCount => _screen switch
        {
            MenuScreen.Title => 4,
            MenuScreen.Settings => 3,
            MenuScreen.Join => 2,
            MenuScreen.Modifiers => 4,
            MenuScreen.Ready => 2,
            MenuScreen.Pause => 3,
            MenuScreen.Win => 3,
            _ => 0,
        };

        private static MatchController MatchOf(ArenaDefinition arena) => arena != null && arena.TryGetComponent<MatchController>(out var match) ? match : null;

        /// <summary>Maps du mode : autant de buts que de joueurs en chacun pour soi, deux équipes d'un ou deux sinon. Les vraies maps d'abord</summary>
        private void RefreshCandidates()
        {
            _candidates.Clear();
            if (_loader == null) return;
            int teams = _style == PlayStyle.Ffa ? Mathf.Clamp(Participants, 2, MaxPlayers) : 2;
            int size = _style == PlayStyle.Ffa ? 1 : TeamSize;
            foreach (var arena in _loader.Arenas)
            {
                var match = MatchOf(arena);
                if (match == null) continue;
                var mode = match.ConfiguredMode;
                bool fits = mode != null ? mode.teams.Count == teams && mode.teams.All(t => t.playerCount == size) : teams == 2 && size == 1;
                if (fits) _candidates.Add(arena);
            }
            var sorted = _candidates.OrderBy(a => a.name.StartsWith("Map_") ? 0 : 1).ToList();
            _candidates.Clear();
            _candidates.AddRange(sorted);
            if (_candidates.Count > 0 && !_candidates.Contains(SelectedArena)) SelectMap(_candidates[0]);
        }

        public void SelectMap(ArenaDefinition arena)
        {
            for (int i = 0; i < _loader.Arenas.Count; i++)
                if (_loader.Arenas[i] == arena) _arenaIndex = i;
        }

        private void StepMap(int direction)
        {
            if (_candidates.Count == 0) return;
            SelectMap(_candidates[Wrap(_candidates.IndexOf(SelectedArena) + direction, _candidates.Count)]);
        }

        private static int Wrap(int value, int count) => count <= 0 ? 0 : ((value % count) + count) % count;

        private void LoadChoices()
        {
            if (!rememberChoices) return;
            if (_loader != null)
            {
                string arenaName = PlayerPrefs.GetString("RS.Menu.Map", "");
                for (int i = 0; i < _loader.Arenas.Count; i++)
                    if (_loader.Arenas[i] != null && _loader.Arenas[i].name == arenaName) _arenaIndex = i;
            }
            _style = (PlayStyle)PlayerPrefs.GetInt("RS.Menu.Style", (int)_style);
            _bots = Mathf.Clamp(PlayerPrefs.GetInt("RS.Menu.Bots", _bots), 0, MaxPlayers - 1);
            _botLevel = (BotLevel)PlayerPrefs.GetInt("RS.Menu.BotLevel", (int)_botLevel);
            WinRule = PlayerPrefs.GetInt("RS.Menu.Win", _winRule);
            _items = PlayerPrefs.GetInt("RS.Menu.Items", 1) == 1;
            _itemTest = PlayerPrefs.GetInt("RS.Menu.ItemTest", 0) == 1;
            SetVolume(PlayerPrefs.GetFloat("RS.Volume", 1f));
            if (_physics != null)
            {
                string physicsName = PlayerPrefs.GetString("RS.Menu.Physics", "");
                for (int i = 0; i < _physics.Presets.Count; i++)
                    if (_physics.Presets[i] != null && _physics.Presets[i].name == physicsName) _physicsIndex = i + 1;
            }
            if (_camera != null)
            {
                // Nouvelle clé : l'ancien menu mémorisait toujours une caméra, la caméra par défaut dépend maintenant du mode
                string cameraName = PlayerPrefs.GetString("RS.Menu.CameraChoice", "");
                for (int i = 0; i < _camera.Entries.Count; i++)
                    if (_camera.Entries[i].Name == cameraName) _cameraIndex = i;
            }
        }

        private void SaveChoices()
        {
            if (!rememberChoices) return;
            PlayerPrefs.SetString("RS.Menu.Map", SelectedArena != null ? SelectedArena.name : "");
            PlayerPrefs.SetInt("RS.Menu.Style", (int)_style);
            PlayerPrefs.SetInt("RS.Menu.Bots", _bots);
            PlayerPrefs.SetInt("RS.Menu.BotLevel", (int)_botLevel);
            PlayerPrefs.SetInt("RS.Menu.Win", _winRule);
            PlayerPrefs.SetInt("RS.Menu.Items", _items ? 1 : 0);
            PlayerPrefs.SetInt("RS.Menu.ItemTest", _itemTest ? 1 : 0);
            PlayerPrefs.SetFloat("RS.Volume", AudioListener.volume);
            PlayerPrefs.SetString("RS.Menu.Physics", _physicsIndex == 0 || _physics == null ? "" : _physics.Presets[_physicsIndex - 1].name);
            PlayerPrefs.SetString("RS.Menu.CameraChoice", _cameraIndex < 0 || _camera == null ? "" : _camera.Entries[_cameraIndex].Name);
            PlayerPrefs.Save();
        }
        #endregion

        #region Entrées (clavier, manettes)
        void Update()
        {
            ParkPending();
            foreach (var press in ReadPresses())
            {
                if (Time.unscaledTime < _ignoreInputUntil) break;
                KeyboardInUse = press.Device is Keyboard;
                if (HandlePress(press)) break;   // l'écran a changé : les autres boutons de cette image ne le concernent pas
            }
            if (_state == MenuState.Setup) _bots = Mathf.Clamp(_bots, 0, MaxBots);   // des manettes ont pu rejoindre
            _view?.Refresh();
        }

        /// <summary>Vrai si l'écran a changé</summary>
        private bool HandlePress(Press press)
        {
            var before = (_screen, _state);
            if (_state == MenuState.Playing)
            {
                if (press.Start || (press.Back && press.Device is Keyboard)) Pause();   // B = dash en jeu
                return before != (_screen, _state);
            }

            if (_screen == MenuScreen.Join)
            {
                var player = PlayerOf(press.Device);
                bool ready = player != null && !JustJoined(player);
                if (press.Back && press.Device is Keyboard { escapeKey: { wasPressedThisFrame: true } })
                {
                    if (JustJoined(player)) Disconnect(player);      // Échap venait aussi de faire rejoindre le clavier
                    GoBack();
                }
                else if (!ready) return false;
                else if (press.Back)
                {
                    Disconnect(player);
                    if (Humans <= 1) GoBack();                       // le dernier joueur s'en va (son objet disparaît à la fin de l'image)
                }
                else if (press.Start || press.Confirm) Next();
                else
                {
                    if (press.Vertical != 0) _cursor = Wrap(_cursor + press.Vertical, RowCount);
                    if (press.Horizontal != 0) Step(press.Horizontal);
                }
                return before != (_screen, _state);
            }

            if (press.Back) GoBack();
            else if (press.Start && _screen == MenuScreen.Pause) Resume();
            else if (press.Start && _screen == MenuScreen.Ready) StartMatch();
            else if (press.Start || press.Confirm) Confirm(press.Device);
            else if (_screen == MenuScreen.Teams) PickTeam(PlayerOf(press.Device), press.Horizontal);
            else if (_screen == MenuScreen.Ready) _cursor = Wrap(_cursor + 1, 2);
            else
            {
                if (press.Vertical != 0 && RowCount > 0) _cursor = Wrap(_cursor + press.Vertical, RowCount);
                if (press.Horizontal != 0) Step(press.Horizontal);
            }
            return before != (_screen, _state);
        }

        private List<Press> ReadPresses()
        {
            var presses = new List<Press>();
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                var press = new Press
                {
                    Device = keyboard,
                    Up = keyboard.upArrowKey.wasPressedThisFrame || keyboard.wKey.wasPressedThisFrame,
                    Down = keyboard.downArrowKey.wasPressedThisFrame || keyboard.sKey.wasPressedThisFrame,
                    Left = keyboard.leftArrowKey.wasPressedThisFrame || keyboard.aKey.wasPressedThisFrame,
                    Right = keyboard.rightArrowKey.wasPressedThisFrame || keyboard.dKey.wasPressedThisFrame,
                    Confirm = keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame,
                    Back = keyboard.escapeKey.wasPressedThisFrame || (_state != MenuState.Playing && keyboard.backspaceKey.wasPressedThisFrame),
                };
                if (press.Any) presses.Add(press);
            }
            foreach (var pad in Gamepad.all)
            {
                var step = StickStep(pad);
                var press = new Press
                {
                    Device = pad,
                    Up = pad.dpad.up.wasPressedThisFrame || step.y > 0,
                    Down = pad.dpad.down.wasPressedThisFrame || step.y < 0,
                    Left = pad.dpad.left.wasPressedThisFrame || step.x < 0,
                    Right = pad.dpad.right.wasPressedThisFrame || step.x > 0,
                    Confirm = pad.buttonSouth.wasPressedThisFrame,
                    Back = pad.buttonEast.wasPressedThisFrame,
                    Start = pad.startButton.wasPressedThisFrame,
                };
                if (press.Any) presses.Add(press);
            }
            return presses;
        }

        /// <summary>Le stick gauche agit comme une croix : un pas à chaque fois qu'il dépasse le seuil dans une direction</summary>
        private Vector2Int StickStep(Gamepad pad)
        {
            Vector2 stick = pad.leftStick.ReadValue();
            var direction = new Vector2Int(stick.x > 0.5f ? 1 : stick.x < -0.5f ? -1 : 0, stick.y > 0.5f ? 1 : stick.y < -0.5f ? -1 : 0);
            _stickDirections.TryGetValue(pad.deviceId, out var previous);
            _stickDirections[pad.deviceId] = direction;
            return new Vector2Int(direction.x != previous.x ? direction.x : 0, direction.y != previous.y ? direction.y : 0);
        }
        #endregion
    }
}

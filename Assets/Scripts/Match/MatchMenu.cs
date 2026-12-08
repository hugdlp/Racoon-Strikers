using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Bot;
using Assets.Scripts.CameraRig;
using Assets.Scripts.Juice;
using Assets.Scripts.Player;
using Assets.Scripts.Tuning;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Assets.Scripts.Match
{
    /// <summary>
    /// Menu d'avant-match (arène, manettes appairées = joueurs, bots, physique, caméra) et menu de pause
    /// (Échap / Start : reprendre, retour au menu, quitter). IMGUI, navigable au clavier, à la manette et à la souris.
    /// Les joueurs rejoignent sur le menu en appuyant sur un bouton de leur manette (PlayerInputManager) et peuvent
    /// se déconnecter (B, ou le bouton de leur ligne). Charge l'arène via l'ArenaLoader et transmet ses choix au
    /// MatchController par <see cref="MatchSettings"/>.
    /// </summary>
    public class MatchMenu : MonoBehaviour
    {
        public enum MenuState { Setup, Playing, Paused }
        private enum Row { Arena, Bots, BotLevel, Physics, Camera, Play }
        private enum PauseRow { Resume, Menu, Quit }

        public static MatchMenu Instance { get; private set; }

        [Tooltip("Mémorise les derniers choix (PlayerPrefs)")]
        [SerializeField] private bool rememberChoices = true;

        private ArenaLoader _loader;
        private PhysicsTuningController _physics;
        private CameraTuningController _camera;
        private PlayerInputManager _inputManager;

        private MenuState _state = MenuState.Setup;
        private int _row;
        private int _pauseRow;
        private int _arenaIndex;
        private int _bots = 1;
        private BotLevel _botLevel = BotLevel.Normal;
        private int _physicsIndex;   // 0 = valeurs d'origine, puis les configs du PhysicsTuningController
        private int _cameraIndex;    // index dans CameraTuningController.Entries
        private readonly Dictionary<int, Vector2Int> _stickDirections = new();
        private readonly Dictionary<PlayerInput, float> _joinedAt = new();
        private readonly List<PlayerInput> _pendingParks = new();

        private GUIStyle _titleStyle, _subtitleStyle, _rowStyle, _rowSelectedStyle, _valueStyle, _valueSelectedStyle, _arrowStyle, _playStyle, _playSelectedStyle, _hintStyle, _deviceStyle, _warningStyle;

        private struct Nav
        {
            public bool Up, Down, Left, Right, Confirm, Cancel, Start;
        }

        public MenuState State => _state;
        public int ArenaIndex { get => _arenaIndex; set { _arenaIndex = Wrap(value, ArenaCount); ClampBots(); } }
        public int Bots { get => _bots; set => _bots = Mathf.Clamp(value, 0, MaxBots); }
        public BotLevel BotLevel { get => _botLevel; set => _botLevel = value; }
        /// <summary>0 = valeurs d'origine, puis les configs du PhysicsTuningController dans l'ordre</summary>
        public int PhysicsIndex { get => _physicsIndex; set => _physicsIndex = Wrap(value, PhysicsCount); }
        /// <summary>Index dans CameraTuningController.Entries (0 = caméra de la scène)</summary>
        public int CameraIndex { get => _cameraIndex; set => _cameraIndex = Wrap(value, CameraCount); }
        public ArenaDefinition SelectedArena => _loader != null && _arenaIndex < ArenaCount ? _loader.Arenas[_arenaIndex] : null;
        /// <summary>Joueurs humains = manettes (ou clavier) appairées</summary>
        public int Humans => PlayerInput.all.Count;
        /// <summary>Pourquoi on ne peut pas lancer le match, ou null</summary>
        public string StartProblem =>
            SelectedArena == null ? "Aucune arène dans la liste de l'ArenaLoader"
            : Humans == 0 ? "Appuyez sur un bouton de votre manette (ou une touche) pour rejoindre"
            : Humans > Capacity ? $"Trop de joueurs pour cette arène ({Humans} manettes pour {Capacity} places) : déconnectez-en ou changez d'arène"
            : null;

        private int ArenaCount => _loader != null ? _loader.Arenas.Count : 0;
        private int Capacity => SelectedArena != null && SelectedArena.TryGetComponent<MatchController>(out var match) ? match.Capacity : 2;
        private int MaxBots => Mathf.Max(0, Capacity - Humans);
        private int PhysicsCount => 1 + (_physics != null ? _physics.Presets.Count : 0);
        private int CameraCount => _camera != null ? _camera.Entries.Count : 1;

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
            if (_inputManager != null)
            {
                // Les événements C# onPlayerJoined / onPlayerLeft ne sont levés que dans ce mode (par défaut le manager fait des SendMessage)
                _inputManager.notificationBehavior = PlayerNotifications.InvokeCSharpEvents;
                _inputManager.onPlayerJoined += OnPlayerJoined;
            }

            if (_loader != null) _arenaIndex = Mathf.Max(0, _loader.Selected);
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
            ShowSetup(false);
        }

        void OnDestroy()
        {
            if (_inputManager != null) _inputManager.onPlayerJoined -= OnPlayerJoined;
            if (GameFeelController.Paused)
            {
                GameFeelController.Paused = false;
                Time.timeScale = 1f;
            }
            if (Instance == this) Instance = null;
        }

        #region Déroulé
        /// <summary>Affiche le menu d'avant-match (sans match en cours) ; les manettes peuvent rejoindre</summary>
        public void ShowSetup(bool cursorOnPlay)
        {
            _state = MenuState.Setup;
            _row = cursorOnPlay ? (int)Row.Play : (int)Row.Arena;
            if (_inputManager != null) _inputManager.EnableJoining();
            foreach (var player in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
                if (!player.IsBot) Park(player, true);
            ClampBots();
        }

        /// <summary>Applique les choix (physique, caméra, réglages du match) et charge l'arène</summary>
        public void StartMatch()
        {
            string problem = StartProblem;
            if (problem != null || _loader == null)
            {
                Debug.LogWarning($"[Menu] {problem ?? "Pas d'ArenaLoader"}", this);
                return;
            }

            MatchSettings.Current = new MatchSettings { HumanCount = Humans, BotCount = _bots, BotLevel = _botLevel };
            if (_physics != null) _physics.SetConfig(_physicsIndex == 0 ? null : _physics.Presets[_physicsIndex - 1]);
            if (_camera != null) _camera.ActivateEntry(_cameraIndex);
            SaveChoices();

            foreach (var player in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
                if (!player.IsBot) Park(player, false);
            _loader.Load(SelectedArena);
            _state = MenuState.Playing;
        }

        public void Pause()
        {
            if (_state != MenuState.Playing) return;
            _state = MenuState.Paused;
            _pauseRow = (int)PauseRow.Resume;
            GameFeelController.Paused = true;
            Time.timeScale = 0f;
            SetHumanInput(false);
        }

        public void Resume()
        {
            if (_state != MenuState.Paused) return;
            GameFeelController.Paused = false;
            Time.timeScale = 1f;
            SetHumanInput(true);
            _state = MenuState.Playing;
        }

        /// <summary>Quitte le match en cours (arène et bots retirés, les humains restent) et revient au menu</summary>
        public void ReturnToMenu()
        {
            GameFeelController.Paused = false;
            Time.timeScale = 1f;
            if (_loader != null) _loader.Unload();
            MatchSettings.Current = null;
            ShowSetup(true);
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
            ClampBots();
        }

        /// <summary>Retire un joueur : ses manettes sont libérées (un bouton les fait rejoindre à nouveau)</summary>
        public void Disconnect(PlayerInput input)
        {
            if (input == null) return;
            _joinedAt.Remove(input);
            Destroy(input.gameObject);
        }

        /// <summary>Joueur appairé à ce périphérique, ou null</summary>
        public static PlayerInput PlayerOf(InputDevice device) =>
            PlayerInput.all.FirstOrDefault(p => p.devices.Contains(device));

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

        private static string DeviceLabel(InputDevice device) => device switch
        {
            Keyboard => "Clavier",
            Mouse => "Souris",
            _ => device.displayName,
        };

        private static string DevicesLabel(PlayerInput input) =>
            input.devices.Count == 0 ? "aucun périphérique" : string.Join(" + ", input.devices.Select(DeviceLabel));

        /// <summary>Déconnexion demandée sur un périphérique (B sur sa manette, Retour arrière au clavier), sauf s'il vient de rejoindre avec ce même bouton</summary>
        private void HandleDisconnectRequests()
        {
            foreach (var pad in Gamepad.all)
                if (pad.buttonEast.wasPressedThisFrame) RequestDisconnect(pad);
            if (Keyboard.current != null && Keyboard.current.backspaceKey.wasPressedThisFrame) RequestDisconnect(Keyboard.current);
        }

        private void RequestDisconnect(InputDevice device)
        {
            var input = PlayerOf(device);
            if (input == null) return;
            if (_joinedAt.TryGetValue(input, out float joinedAt) && Time.unscaledTime < joinedAt + 0.5f) return;
            Disconnect(input);
        }
        #endregion

        #region Choix
        private void Step(Row row, int direction)
        {
            switch (row)
            {
                case Row.Arena: ArenaIndex += direction; break;
                case Row.Bots: Bots += direction; break;
                case Row.BotLevel:
                    int levels = Enum.GetValues(typeof(BotLevel)).Length;
                    _botLevel = (BotLevel)Wrap((int)_botLevel + direction, levels);
                    break;
                case Row.Physics: PhysicsIndex += direction; break;
                case Row.Camera: CameraIndex += direction; break;
            }
        }

        private void ClampBots() => _bots = Mathf.Clamp(_bots, 0, MaxBots);

        private static int Wrap(int value, int count) => count <= 0 ? 0 : ((value % count) + count) % count;

        private string ArenaLabel()
        {
            var arena = SelectedArena;
            if (arena == null) return "aucune";
            var mode = arena.TryGetComponent<MatchController>(out var match) ? match.ConfiguredMode : null;
            return mode != null ? $"{arena.DisplayName}  ({mode.displayName})" : arena.DisplayName;
        }

        private string PhysicsLabel() => _physicsIndex == 0 || _physics == null ? "Valeurs d'origine" : _physics.Presets[_physicsIndex - 1].name;
        private string CameraLabel() => _camera != null && _cameraIndex < _camera.Entries.Count ? _camera.Entries[_cameraIndex].Name : "Caméra de la scène";

        private void LoadChoices()
        {
            if (!rememberChoices) return;
            if (_loader != null)
            {
                string arenaName = PlayerPrefs.GetString("RS.Menu.Arena", "");
                for (int i = 0; i < _loader.Arenas.Count; i++)
                    if (_loader.Arenas[i] != null && _loader.Arenas[i].name == arenaName) _arenaIndex = i;
            }
            _bots = PlayerPrefs.GetInt("RS.Menu.Bots", _bots);
            _botLevel = (BotLevel)PlayerPrefs.GetInt("RS.Menu.BotLevel", (int)_botLevel);
            if (_physics != null)
            {
                string physicsName = PlayerPrefs.GetString("RS.Menu.Physics", "");
                for (int i = 0; i < _physics.Presets.Count; i++)
                    if (_physics.Presets[i] != null && _physics.Presets[i].name == physicsName) _physicsIndex = i + 1;
            }
            if (_camera != null)
            {
                string cameraName = PlayerPrefs.GetString("RS.Menu.Camera", "");
                for (int i = 0; i < _camera.Entries.Count; i++)
                    if (_camera.Entries[i].Name == cameraName) _cameraIndex = i;
            }
            ClampBots();
        }

        private void SaveChoices()
        {
            if (!rememberChoices) return;
            PlayerPrefs.SetString("RS.Menu.Arena", SelectedArena != null ? SelectedArena.name : "");
            PlayerPrefs.SetInt("RS.Menu.Bots", _bots);
            PlayerPrefs.SetInt("RS.Menu.BotLevel", (int)_botLevel);
            PlayerPrefs.SetString("RS.Menu.Physics", _physicsIndex == 0 ? "" : PhysicsLabel());
            PlayerPrefs.SetString("RS.Menu.Camera", CameraLabel());
            PlayerPrefs.Save();
        }
        #endregion

        #region Entrées (clavier, manettes)
        void Update()
        {
            var nav = ReadNav();
            switch (_state)
            {
                case MenuState.Setup:
                    ParkPending();
                    HandleDisconnectRequests();
                    ClampBots(); // des manettes ont pu rejoindre ou partir
                    int rowCount = Enum.GetValues(typeof(Row)).Length;
                    if (nav.Up) _row = Wrap(_row - 1, rowCount);
                    if (nav.Down) _row = Wrap(_row + 1, rowCount);
                    if (nav.Left) Step((Row)_row, -1);
                    if (nav.Right) Step((Row)_row, 1);
                    if (nav.Start || (nav.Confirm && (Row)_row == Row.Play)) StartMatch();
                    else if (nav.Confirm) Step((Row)_row, 1);
                    break;
                case MenuState.Playing:
                    if (nav.Start || nav.Cancel) Pause();
                    break;
                case MenuState.Paused:
                    int pauseCount = Enum.GetValues(typeof(PauseRow)).Length;
                    if (nav.Up) _pauseRow = Wrap(_pauseRow - 1, pauseCount);
                    if (nav.Down) _pauseRow = Wrap(_pauseRow + 1, pauseCount);
                    if (nav.Cancel || nav.Start) Resume();
                    else if (nav.Confirm) ExecutePause((PauseRow)_pauseRow);
                    break;
            }
        }

        private void ExecutePause(PauseRow row)
        {
            switch (row)
            {
                case PauseRow.Resume: Resume(); break;
                case PauseRow.Menu: ReturnToMenu(); break;
                case PauseRow.Quit: Quit(); break;
            }
        }

        private Nav ReadNav()
        {
            var nav = new Nav();
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                nav.Up = keyboard.upArrowKey.wasPressedThisFrame || keyboard.wKey.wasPressedThisFrame || keyboard.zKey.wasPressedThisFrame;
                nav.Down = keyboard.downArrowKey.wasPressedThisFrame || keyboard.sKey.wasPressedThisFrame;
                nav.Left = keyboard.leftArrowKey.wasPressedThisFrame || keyboard.aKey.wasPressedThisFrame || keyboard.qKey.wasPressedThisFrame;
                nav.Right = keyboard.rightArrowKey.wasPressedThisFrame || keyboard.dKey.wasPressedThisFrame;
                nav.Confirm = keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame;
                nav.Cancel = keyboard.escapeKey.wasPressedThisFrame;
            }
            foreach (var pad in Gamepad.all)
            {
                var step = StickStep(pad);
                nav.Up |= pad.dpad.up.wasPressedThisFrame || step.y > 0;
                nav.Down |= pad.dpad.down.wasPressedThisFrame || step.y < 0;
                nav.Left |= pad.dpad.left.wasPressedThisFrame || step.x < 0;
                nav.Right |= pad.dpad.right.wasPressedThisFrame || step.x > 0;
                nav.Confirm |= pad.buttonSouth.wasPressedThisFrame;
                // B = dash en jeu, se déconnecter sur le menu d'avant-match (HandleDisconnectRequests)
                nav.Cancel |= pad.buttonEast.wasPressedThisFrame && _state == MenuState.Paused;
                nav.Start |= pad.startButton.wasPressedThisFrame;
            }
            return nav;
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

        #region Affichage
        void OnGUI()
        {
            // Taille lisible quelle que soit la résolution (référence 1080p)
            float scale = Mathf.Max(1f, Screen.height / 1080f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float width = Screen.width / scale;
            float height = Screen.height / scale;
            InitStyles();

            switch (_state)
            {
                case MenuState.Setup: DrawSetup(width, height); break;
                case MenuState.Playing: GUI.Label(new Rect(width - 190f, 8f, 180f, 22f), "Échap / Start : pause", _hintStyle); break;
                case MenuState.Paused: DrawPause(width, height); break;
            }
        }

        private void DrawSetup(float width, float height)
        {
            Backdrop(width, height, 0.92f);
            const float panelWidth = 760f, panelHeight = 680f;
            GUILayout.BeginArea(new Rect((width - panelWidth) * 0.5f, (height - panelHeight) * 0.5f, panelWidth, panelHeight), GUI.skin.box);
            GUILayout.Label("Raccoon Strikers", _titleStyle);
            GUILayout.Label("Avant-match", _subtitleStyle);
            GUILayout.Space(10f);

            DrawChoiceRow(Row.Arena, "Arène", ArenaLabel());
            DrawPlayers();
            DrawChoiceRow(Row.Bots, "Bots", _bots + (MaxBots == 0 ? "  (plus de place)" : ""));
            DrawChoiceRow(Row.BotLevel, "Niveau des bots", _botLevel.ToString());
            DrawChoiceRow(Row.Physics, "Physique", PhysicsLabel());
            DrawChoiceRow(Row.Camera, "Caméra", CameraLabel());

            GUILayout.Space(12f);
            string problem = StartProblem;
            bool playSelected = (Row)_row == Row.Play;
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            bool wasEnabled = GUI.enabled;
            GUI.enabled = problem == null;
            if (GUILayout.Button(playSelected ? "> Jouer <" : "Jouer", playSelected ? _playSelectedStyle : _playStyle, GUILayout.Width(260f), GUILayout.Height(52f))) StartMatch();
            GUI.enabled = wasEnabled;
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            // Toujours dessiné (même vide) : même structure entre les passes Layout et Repaint
            GUILayout.Label(problem ?? "", _warningStyle, GUILayout.Height(24f));

            GUILayout.FlexibleSpace();
            GUILayout.Label("Haut / Bas : choisir   Gauche / Droite : changer   Entrée ou A : valider   Start : jouer", _hintStyle);
            GUILayout.Label($"En jeu : Échap ou Start = pause   {(_physics != null ? _physics.TogglePanelKey + " = physique   " : "")}{(_camera != null ? _camera.TogglePanelKey + " = caméra   " + _camera.NextProfileKey + " = caméra suivante" : "")}", _hintStyle);
            GUILayout.EndArea();
        }

        /// <summary>Joueurs = manettes appairées : une ligne par joueur avec ses périphériques et un bouton pour le déconnecter</summary>
        private void DrawPlayers()
        {
            GUILayout.BeginHorizontal(GUILayout.Height(40f));
            GUILayout.Label("Joueurs", _rowStyle, GUILayout.Width(240f));
            GUILayout.Label($"{Humans}  (manettes appairées, {Capacity} places)", _valueStyle, GUILayout.ExpandWidth(true), GUILayout.Height(34f));
            GUILayout.EndHorizontal();

            foreach (var input in PlayerInput.all.OrderBy(p => p.playerIndex).ToList())
            {
                GUILayout.BeginHorizontal(GUILayout.Height(28f));
                GUILayout.Space(40f);
                GUILayout.Label($"Joueur {input.playerIndex + 1}", _deviceStyle, GUILayout.Width(120f));
                GUILayout.Label(DevicesLabel(input), _deviceStyle, GUILayout.ExpandWidth(true));
                if (GUILayout.Button(new GUIContent("Déconnecter", "Ou B sur sa manette / Retour arrière au clavier"), GUILayout.Width(130f), GUILayout.Height(24f))) Disconnect(input);
                GUILayout.Space(40f);
                GUILayout.EndHorizontal();
            }
            GUILayout.Label("Un bouton sur une manette libre (ou une touche) = rejoindre   B ou Retour arrière = se déconnecter", _hintStyle);
            GUILayout.Space(6f);
        }

        private void DrawChoiceRow(Row row, string label, string value)
        {
            bool selected = (int)row == _row;
            GUILayout.BeginHorizontal(GUILayout.Height(40f));
            GUILayout.Label(selected ? "> " + label : label, selected ? _rowSelectedStyle : _rowStyle, GUILayout.Width(240f));
            if (GUILayout.Button("<", _arrowStyle, GUILayout.Width(40f), GUILayout.Height(34f)))
            {
                _row = (int)row;
                Step(row, -1);
            }
            GUILayout.Label(value, selected ? _valueSelectedStyle : _valueStyle, GUILayout.ExpandWidth(true), GUILayout.Height(34f));
            if (GUILayout.Button(">", _arrowStyle, GUILayout.Width(40f), GUILayout.Height(34f)))
            {
                _row = (int)row;
                Step(row, 1);
            }
            GUILayout.EndHorizontal();
        }

        private void DrawPause(float width, float height)
        {
            Backdrop(width, height, 0.6f);
            const float panelWidth = 420f, panelHeight = 320f;
            GUILayout.BeginArea(new Rect((width - panelWidth) * 0.5f, (height - panelHeight) * 0.5f, panelWidth, panelHeight), GUI.skin.box);
            GUILayout.Label("Pause", _titleStyle);
            GUILayout.Space(16f);
            DrawPauseButton(PauseRow.Resume, "Reprendre");
            DrawPauseButton(PauseRow.Menu, "Retour au menu");
            DrawPauseButton(PauseRow.Quit, "Quitter le jeu");
            GUILayout.FlexibleSpace();
            GUILayout.Label("Échap ou B : reprendre", _hintStyle);
            GUILayout.EndArea();
        }

        private void DrawPauseButton(PauseRow row, string label)
        {
            bool selected = (int)row == _pauseRow;
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(selected ? $"> {label} <" : label, selected ? _playSelectedStyle : _playStyle, GUILayout.Width(300f), GUILayout.Height(48f))) ExecutePause(row);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Space(6f);
        }

        private static void Backdrop(float width, float height, float alpha)
        {
            GUI.color = new Color(0.05f, 0.05f, 0.07f, alpha);
            GUI.DrawTexture(new Rect(0f, 0f, width, height), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        private void InitStyles()
        {
            if (_titleStyle != null) return;
            var highlight = new Color(1f, 0.85f, 0.3f);
            _titleStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 34 };
            _subtitleStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 18 };
            _rowStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, alignment = TextAnchor.MiddleLeft };
            _rowSelectedStyle = new GUIStyle(_rowStyle) { fontStyle = FontStyle.Bold };
            _rowSelectedStyle.normal.textColor = highlight;
            _valueStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, alignment = TextAnchor.MiddleCenter };
            _valueSelectedStyle = new GUIStyle(_valueStyle) { fontStyle = FontStyle.Bold };
            _valueSelectedStyle.normal.textColor = highlight;
            _arrowStyle = new GUIStyle(GUI.skin.button) { fontSize = 20, fontStyle = FontStyle.Bold };
            _playStyle = new GUIStyle(GUI.skin.button) { fontSize = 22, fontStyle = FontStyle.Bold };
            _playSelectedStyle = new GUIStyle(_playStyle);
            _playSelectedStyle.normal.textColor = highlight;
            _playSelectedStyle.hover.textColor = highlight;
            _hintStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true, alignment = TextAnchor.MiddleCenter };
            _deviceStyle = new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.MiddleLeft };
            _warningStyle = new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true, alignment = TextAnchor.MiddleCenter };
            _warningStyle.normal.textColor = new Color(1f, 0.55f, 0.4f);
        }
        #endregion
    }
}

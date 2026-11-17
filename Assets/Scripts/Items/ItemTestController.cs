using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Bot;
using Assets.Scripts.Core;
using Assets.Scripts.Match;
using Assets.Scripts.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Assets.Scripts.Items
{
    /// <summary>
    /// Mode « Test des objets » (choisi dans le menu d'avant-match) : on prend le temps d'essayer chaque objet.
    /// Pas de score ni de fin de manche (le MatchController remet juste le palet au centre après un but), rien ne disparaît
    /// à cause d'un but. Panneau en bas au centre (affichage seul, tout passe par les raccourcis) :
    /// <list type="bullet">
    /// <item>Clavier : 1-7 donne un objet au joueur au clavier (Maj + chiffre : aux bots), 0 vide la main,
    /// I objet infini, N apparition normale des objets, C bots immobiles, R réinitialiser, H cacher le panneau.</item>
    /// <item>Manette : LB / RB donnent l'objet précédent / suivant à ce joueur, Select réinitialise.</item>
    /// </list>
    /// Ajouté par le MatchController sur la racine de l'arène quand <see cref="MatchSettings.ItemTest"/> est vrai.
    /// </summary>
    public class ItemTestController : MonoBehaviour
    {
        public static ItemTestController Active { get; private set; }

        /// <summary>Les objets dans l'ordre des touches 1 à 7</summary>
        public static readonly ItemKind[] Kinds =
        {
            ItemKind.EnergyDrink, ItemKind.Chocolate, ItemKind.CanThrower, ItemKind.Firecracker, ItemKind.Decoy, ItemKind.Cart, ItemKind.Bat,
        };

        /// <summary>Un objet utilisé revient aussitôt dans la main (humains)</summary>
        public bool Infinite { get; set; } = true;
        /// <summary>Les bots ne bougent plus : des cibles</summary>
        public bool BotsStill { get; set; } = true;
        public bool PanelVisible { get; set; } = true;
        /// <summary>Apparition normale des objets (jauges)</summary>
        public bool NaturalSpawns
        {
            get => _match != null && _match.Items != null && _match.Items.NaturalSpawns;
            set { if (_match != null && _match.Items != null) _match.Items.NaturalSpawns = value; }
        }

        private MatchController _match;
        private readonly Dictionary<int, int> _padSelection = new();
        private GUIStyle _titleStyle, _textStyle, _buttonStyle, _buttonHeldStyle, _hintStyle, _hintCenteredStyle;

        public void Initialize(MatchController match)
        {
            _match = match;
            NaturalSpawns = false;
        }

        void OnEnable()
        {
            Active = this;
            GameEvents.ItemUsed += OnItemUsed;
        }

        void OnDisable()
        {
            if (Active == this) Active = null;
            GameEvents.ItemUsed -= OnItemUsed;
            // Les bots reprennent la main si le mode s'arrête
            foreach (var player in PlayerController.All)
            {
                var bot = player != null ? player.GetComponent<BotController>() : null;
                if (bot != null) bot.enabled = true;
            }
        }

        #region Objets
        /// <summary>Met cet objet dans la main du joueur (remplace celui qu'il tenait)</summary>
        public static void GiveTo(PlayerController player, ItemKind kind)
        {
            if (player == null || player.Items == null) return;
            player.Items.SetHeld(kind);
        }

        private void OnItemUsed(PlayerController player, ItemKind kind)
        {
            if (!Infinite || player == null || player.IsBot) return;
            StartCoroutine(Refill(player, kind));
        }

        /// <summary>Objet infini : il revient dans la main juste après (le temps que l'objet utilisé parte)</summary>
        private static IEnumerator Refill(PlayerController player, ItemKind kind)
        {
            yield return new WaitForSeconds(0.25f);
            if (player != null && player.Items != null && !player.Items.HasItem) player.Items.SetHeld(kind);
        }

        /// <summary>Tout remettre à zéro : objets (sol, mains, caddies, cartons), palet au centre, joueurs à leur place</summary>
        public void ResetAll()
        {
            if (_match == null) return;
            _match.ResetForItemTest();
        }
        #endregion

        void Update()
        {
            ApplyBotsStill();
            // En pause (panneau masqué), les raccourcis ne doivent rien faire : Select réinitialisait tout sans retour visible
            if (MatchMenu.Instance != null && MatchMenu.Instance.State != MatchMenu.MenuState.Playing) return;

            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                bool shift = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
                var digits = new[] { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9 };
                var numpad = new[] { Key.Numpad1, Key.Numpad2, Key.Numpad3, Key.Numpad4, Key.Numpad5, Key.Numpad6, Key.Numpad7, Key.Numpad8, Key.Numpad9 };
                for (int i = 0; i < Kinds.Length && i < digits.Length; i++)
                {
                    if (!keyboard[digits[i]].wasPressedThisFrame && !keyboard[numpad[i]].wasPressedThisFrame) continue;
                    if (shift) GiveToBots(Kinds[i]);
                    else GiveTo(KeyboardPlayer(), Kinds[i]);
                }
                if (keyboard.digit0Key.wasPressedThisFrame || keyboard.numpad0Key.wasPressedThisFrame)
                {
                    var player = KeyboardPlayer();
                    if (player != null && player.Items != null) player.Items.SetHeld(ItemKind.None);
                }
                if (keyboard.iKey.wasPressedThisFrame) Infinite = !Infinite;
                if (keyboard.nKey.wasPressedThisFrame) NaturalSpawns = !NaturalSpawns;
                if (keyboard.cKey.wasPressedThisFrame) BotsStill = !BotsStill;
                if (keyboard.rKey.wasPressedThisFrame) ResetAll();
                if (keyboard.hKey.wasPressedThisFrame) PanelVisible = !PanelVisible;
            }

            foreach (var pad in Gamepad.all)
            {
                int step = pad.rightShoulder.wasPressedThisFrame ? 1 : pad.leftShoulder.wasPressedThisFrame ? -1 : 0;
                if (step != 0)
                {
                    var player = PlayerOf(pad);
                    if (player != null)
                    {
                        _padSelection.TryGetValue(pad.deviceId, out int index);
                        // Première pression : l'objet affiché ; ensuite on avance dans la liste
                        if (player.Items != null && player.Items.Held == Kinds[Wrap(index)]) index += step;
                        index = Wrap(index);
                        _padSelection[pad.deviceId] = index;
                        GiveTo(player, Kinds[index]);
                    }
                }
                if (pad.selectButton.wasPressedThisFrame) ResetAll();
            }
        }

        private void ApplyBotsStill()
        {
            foreach (var player in PlayerController.All)
            {
                if (player == null || !player.IsBot) continue;
                var bot = player.GetComponent<BotController>();
                if (bot == null) continue;
                bool shouldRun = !BotsStill;
                if (bot.enabled == shouldRun) continue;
                bot.enabled = shouldRun;
                if (!shouldRun) player.CancelCharge();
            }
        }

        private void GiveToBots(ItemKind kind)
        {
            foreach (var player in PlayerController.All)
                if (player != null && player.IsBot) GiveTo(player, kind);
        }

        private static int Wrap(int index) => ((index % Kinds.Length) + Kinds.Length) % Kinds.Length;

        /// <summary>Le joueur qui joue au clavier, sinon le premier humain</summary>
        private static PlayerController KeyboardPlayer()
        {
            PlayerController first = null;
            foreach (var input in PlayerInput.all)
            {
                var player = input.GetComponent<PlayerController>();
                if (player == null || player.IsBot) continue;
                first ??= player;
                if (input.devices.Any(d => d is Keyboard || d is Mouse)) return player;
            }
            return first;
        }

        private static PlayerController PlayerOf(Gamepad pad)
        {
            foreach (var input in PlayerInput.all)
                if (input.devices.Contains(pad)) return input.GetComponent<PlayerController>();
            return null;
        }

        #region Panneau
        void OnGUI()
        {
            if (MatchMenu.Instance != null && MatchMenu.Instance.State != MatchMenu.MenuState.Playing) return;
            float scale = Mathf.Max(1f, Screen.height / 1080f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float width = Screen.width / scale, height = Screen.height / scale;
            InitStyles();

            // Tout est centré en bas de l'écran : le haut est aux toasts (physique, caméra, objets), les côtés aux
            // panneaux F1 (gauche) et F3 (droite), le centre haut au panneau F5 ; rien ne se chevauche
            const float panelWidth = 640f, panelHeight = 236f;
            // Bandeau : on sait toujours qu'on est en test (au-dessus du panneau, ou de l'indice quand il est caché)
            float bannerY = PanelVisible ? height - panelHeight - 44f : height - 60f;
            GUI.Label(new Rect(width * 0.5f - 200f, bannerY, 400f, 30f), "TEST DES OBJETS", _titleStyle);
            if (!PanelVisible)
            {
                GUI.Label(new Rect((width - 300f) * 0.5f, height - 30f, 300f, 24f), "H : panneau de test", _hintCenteredStyle);
                return;
            }

            GUILayout.BeginArea(new Rect((width - panelWidth) * 0.5f, height - panelHeight - 10f, panelWidth, panelHeight), GUI.skin.box);
            var player = KeyboardPlayer();
            var held = player != null && player.Items != null ? player.Items.Held : ItemKind.None;

            // Pas de boutons cliquables : le clic gauche est aussi l'action Attack de l'Input System (lue avant l'IMGUI),
            // un clic sur le panneau faisait tirer (ou lançait le caddie piloté). Tout a déjà son raccourci clavier / manette.
            GUILayout.BeginHorizontal();
            for (int i = 0; i < Kinds.Length; i++)
            {
                string label = $"{i + 1}\n{ShortName(Kinds[i])}";
                GUILayout.Label(label, Kinds[i] == held ? _buttonHeldStyle : _buttonStyle, GUILayout.Height(54f));
            }
            GUILayout.EndHorizontal();
            GUILayout.Label("Chiffre : dans ta main   Maj + chiffre : aux bots   0 : main vide   Manette : LB / RB", _hintStyle);
            GUILayout.Space(4f);

            Toggle("I", "Objet infini (il revient après usage)", Infinite);
            Toggle("N", "Objets qui apparaissent normalement", NaturalSpawns);
            Toggle("C", "Bots immobiles (cibles)", BotsStill);

            GUILayout.BeginHorizontal();
            GUILayout.Label("R : réinitialiser (objets, palet, joueurs)", _buttonStyle, GUILayout.Height(30f));
            GUILayout.Label("H : cacher", _buttonStyle, GUILayout.Width(110f), GUILayout.Height(30f));
            GUILayout.EndHorizontal();
            GUILayout.Label("Pas de score ni de fin de manche : un but remet juste le palet au centre.   Manette : Select = réinitialiser", _hintStyle);
            GUILayout.EndArea();
        }

        /// <summary>Option affichée (cochée ou non), changée seulement par sa touche</summary>
        private void Toggle(string key, string label, bool value)
        {
            GUILayout.Label($"{(value ? "[x]" : "[  ]")}  {key} : {label}", _textStyle, GUILayout.Height(24f));
        }

        private static string ShortName(ItemKind kind) => kind switch
        {
            ItemKind.EnergyDrink => "Boisson",
            ItemKind.Chocolate => "Chocolat",
            ItemKind.CanThrower => "Conserve",
            ItemKind.Firecracker => "Pétard",
            ItemKind.Decoy => "Carton",
            ItemKind.Cart => "Caddie",
            ItemKind.Bat => "Batte",
            _ => kind.ToString(),
        };

        private void InitStyles()
        {
            if (_titleStyle != null) return;
            var highlight = new Color(1f, 0.85f, 0.3f);
            _titleStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 20 };
            _titleStyle.normal.textColor = highlight;
            _textStyle = new GUIStyle(GUI.skin.label) { fontSize = 15 };
            _buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 15 };
            _buttonStyle.hover = _buttonStyle.normal; // simples libellés : pas d'effet de survol qui les ferait passer pour des boutons
            _buttonHeldStyle = new GUIStyle(_buttonStyle) { fontStyle = FontStyle.Bold };
            _buttonHeldStyle.normal.textColor = highlight;
            _buttonHeldStyle.hover.textColor = highlight;
            _hintStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true };
            _hintCenteredStyle = new GUIStyle(_hintStyle) { alignment = TextAnchor.MiddleCenter };
        }
        #endregion
    }
}

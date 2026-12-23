using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Match;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Assets.Scripts.Menus
{
    /// <summary>
    /// Affiche l'état du <see cref="MatchMenu"/> dans GameUI.uxml et lui renvoie la souris. La mise en page est dans le UXML et le USS
    /// (UI Builder), les textes dans <see cref="UITexts"/> : les éléments sont retrouvés par leur nom, ne pas les renommer.
    /// </summary>
    public class MenuView
    {
        private static readonly Color Ink = new(0.075f, 0.065f, 0.06f);
        private static readonly Color Paper = new(1f, 0.99f, 0.965f);
        private static readonly Color Dark = new(0.27f, 0.26f, 0.25f);
        /// <summary>Couleurs des cartes, dans l'ordre des équipes : celles des modes de jeu (Assets/Data/Modes)</summary>
        public static readonly Color[] TeamColors = { new(0.25f, 0.55f, 1f), new(1f, 0.35f, 0.3f), new(0.35f, 0.85f, 0.35f), new(1f, 0.85f, 0.2f) };

        private readonly MatchMenu _menu;
        private readonly VisualElement _root;
        private readonly VisualElement _background, _snapshot, _cards, _back;
        private readonly Dictionary<MenuScreen, VisualElement> _screens = new();

        public MenuView(MatchMenu menu, VisualElement root)
        {
            _menu = menu;
            _root = root;
            _background = root.Q("background");
            _snapshot = root.Q("snapshot");
            _cards = root.Q("cards");
            _back = root.Q("back");
            foreach (var (screen, name) in new[]
                     {
                         (MenuScreen.Title, "title"), (MenuScreen.Settings, "settings"), (MenuScreen.Credits, "credits"), (MenuScreen.Controls, "controls"), (MenuScreen.Join, "join"),
                         (MenuScreen.Mode, "mode"), (MenuScreen.Teams, "teams"), (MenuScreen.Maps, "maps"), (MenuScreen.Ready, "ready"), (MenuScreen.Modifiers, "modifiers"),
                         (MenuScreen.Pause, "pause"), (MenuScreen.Win, "win"),
                     })
                _screens[screen] = root.Q(name);
            SetTexts();
            BindMouse();
            Refresh();
        }

        /// <summary>Photo floue du jeu derrière la pause et la fin de match</summary>
        public void ShowSnapshot(Texture texture)
        {
            _snapshot.style.backgroundImage = texture is RenderTexture rt ? Background.FromRenderTexture(rt) : new StyleBackground(StyleKeyword.None);
        }

        #region Textes et souris
        private void SetTexts()
        {
            Text("logo-top", UITexts.LogoTop);
            Text("logo-bottom", UITexts.LogoBottom);
            Options("title", UITexts.Game, UITexts.Settings, UITexts.Credits, UITexts.Quit);
            Options("pause", UITexts.Resume, UITexts.Controls, UITexts.Quit);
            Options("win", UITexts.NewGame, UITexts.ChangeMap, UITexts.BackToMenu);
            Text("mode-heading", UITexts.GameMode);
            Text("mode-0-label", UITexts.Ffa);
            Text("mode-1-label", UITexts.Teams);
            Text("mode-0-text", "1 v 1 v 1");
            Text("mode-1-text", "2 v 2");
            Text("teams-heading", UITexts.PickTeams);
            Text("team-0-name", UITexts.Blue);
            Text("team-1-name", UITexts.Red);
            Text("teams-go-text", UITexts.Continue);
            Text("maps-heading", UITexts.Maps);
            Text("ready-heading", UITexts.Ready);
            Text("modifiers-label", UITexts.Modifiers);
            Text("modifiers-heading", UITexts.Modifiers);
            Text("fight-text", UITexts.Fight);
            Text("mod-0-label", UITexts.Win);
            Text("mod-1-label", UITexts.Items);
            Text("mod-2-label", UITexts.Physics);
            Text("mod-3-label", UITexts.Camera);
            Text("settings-heading", UITexts.Settings);
            Text("set-0-label", UITexts.Volume);
            Text("set-1-label", UITexts.Fullscreen);
            Text("set-2-text", UITexts.Controls);
            Text("credits-heading", UITexts.Credits);
            Text("credits-text", UITexts.CreditsText);
            Text("controls-heading", UITexts.Controls);
            Text("pause-heading", UITexts.Pause);
            Text("got-it-text", UITexts.GotIt);
            Text("join-hint", UITexts.NoPlayer);
            Text("back", "◀ " + UITexts.Back);

            var keyboard = Keyboard.current;
            string letters = keyboard == null ? "WASD" : (keyboard.wKey.displayName + keyboard.aKey.displayName + keyboard.sKey.displayName + keyboard.dKey.displayName).ToUpperInvariant();
            string item = keyboard == null ? "E" : keyboard.eKey.displayName.ToUpperInvariant();
            Control(0, UITexts.Move, UITexts.PadMove, letters);
            Control(1, UITexts.Dash, UITexts.PadDash, UITexts.MouseDash);
            Control(2, UITexts.Shoot, UITexts.PadShoot, UITexts.MouseShoot);
            Control(3, UITexts.Object, UITexts.PadObject, item);
        }

        private void Control(int index, string action, string pad, string keyboard)
        {
            Text($"control-{index}-name", action);
            Text($"control-{index}-pad", pad);
            Text($"control-{index}-keyboard", keyboard);
        }

        private void Options(string prefix, params string[] texts)
        {
            for (int i = 0; i < texts.Length; i++) Text($"{prefix}-{i}-text", texts[i]);
        }

        private void BindMouse()
        {
            foreach (var (prefix, count) in new[] { ("title", 4), ("pause", 3), ("win", 3) })
                for (int i = 0; i < count; i++) Hot($"{prefix}-{i}", i, () => _menu.Confirm());
            Hot("set-2", 2, () => _menu.Confirm());
            Row("bots", 0);
            Row("level", 1);
            for (int i = 0; i < 4; i++) Row($"mod-{i}", i);
            for (int i = 0; i < 2; i++) Row($"set-{i}", i);
            Click("band", _menu.Next);
            Click("back", _menu.GoBack);
            Click("got-it", _menu.GoBack);
            Click("mode-0", () => ChooseMode(PlayStyle.Ffa));
            Click("mode-1", () => ChooseMode(PlayStyle.Teams));
            Click("maps-left", () => _menu.Step(-1));
            Click("maps-right", () => _menu.Step(1));
            Click("map-0", () => _menu.Step(-1));
            Click("map-2", () => _menu.Step(1));
            Click("map-1", _menu.Next);
            Hot("fight", 0, () => _menu.Confirm());
            Hot("modifiers-tile", 1, () => _menu.Confirm());
            for (int i = 0; i < 4; i++)
            {
                int slot = i;
                Click($"pick-{i}", () => _menu.CycleTeam(_menu.Players.ElementAtOrDefault(slot)));
                Click($"card-{i}", () =>
                {
                    if (_menu.Screen == MenuScreen.Teams) _menu.CycleTeam(_menu.Players.ElementAtOrDefault(slot));
                });
            }
            // À la souris : cliquer une équipe la rejoint, « CONTINUE » valide
            Click("team-0", () => _menu.JoinTeam(MousePlayer(), 0));
            Click("team-1", () => _menu.JoinTeam(MousePlayer(), 1));
            Click("teams-go", _menu.Next);
        }

        /// <summary>Joueur que la souris place : celui du clavier, sauf si seul un autre n'a pas encore d'équipe</summary>
        private PlayerInput MousePlayer()
        {
            var keyboard = MatchMenu.PlayerOf(Keyboard.current);
            if (keyboard != null && _menu.PickOf(keyboard) < 0) return keyboard;
            return _menu.Players.FirstOrDefault(p => _menu.PickOf(p) < 0) ?? keyboard ?? _menu.Players.FirstOrDefault();
        }

        private void ChooseMode(PlayStyle style)
        {
            _menu.Style = style;
            _menu.Next();
        }

        private void Click(string name, System.Action action)
        {
            var element = _root.Q(name);
            element.pickingMode = PickingMode.Position;
            element.RegisterCallback<PointerDownEvent>(e =>
            {
                e.StopPropagation();
                action();
            });
        }

        /// <summary>Élément qui se sélectionne au survol et se valide au clic</summary>
        private void Hot(string name, int cursor, System.Action action)
        {
            _root.Q(name).RegisterCallback<PointerEnterEvent>(_ => _menu.Select(cursor));
            Click(name, () =>
            {
                _menu.Select(cursor);
                action();
            });
        }

        private void Row(string name, int cursor)
        {
            _root.Q(name).RegisterCallback<PointerEnterEvent>(_ => _menu.Select(cursor));
            foreach (var (side, direction) in new[] { ("left", -1), ("right", 1) })
                Click($"{name}-{side}", () =>
                {
                    _menu.Select(cursor);
                    _menu.Step(direction);
                });
        }
        #endregion

        #region Affichage
        /// <summary>Met l'écran à jour d'après l'état du menu (appelé chaque image ; un élément inchangé n'est pas redessiné)</summary>
        public void Refresh()
        {
            bool setup = _menu.State == MatchMenu.MenuState.Setup;
            var screen = _menu.Screen;
            foreach (var (key, element) in _screens) Show(element, key == screen);
            Show(_background, setup);
            Show(_snapshot, !setup && screen != MenuScreen.None);
            Show(_back, screen is MenuScreen.Settings or MenuScreen.Credits or MenuScreen.Join or MenuScreen.Mode or MenuScreen.Teams or MenuScreen.Maps or MenuScreen.Ready or MenuScreen.Modifiers);
            bool cards = screen is MenuScreen.Join or MenuScreen.Mode or MenuScreen.Teams or MenuScreen.Maps or MenuScreen.Ready;
            Show(_cards, cards);
            if (cards) RefreshCards(screen);

            switch (screen)
            {
                case MenuScreen.Title: RefreshOptions("title", 4); break;
                case MenuScreen.Pause: RefreshOptions("pause", 3); break;
                case MenuScreen.Controls: Selected("got-it", true); break;
                case MenuScreen.Win: RefreshWin(); break;
                case MenuScreen.Join: RefreshJoin(); break;
                case MenuScreen.Mode: RefreshMode(); break;
                case MenuScreen.Teams: RefreshTeams(); break;
                case MenuScreen.Maps: RefreshMaps(); break;
                case MenuScreen.Ready: RefreshReady(); break;
                case MenuScreen.Modifiers: RefreshModifiers(); break;
                case MenuScreen.Settings:
                    Value("set-0", $"{Mathf.RoundToInt(AudioListener.volume * 100f)}", 0);
                    Value("set-1", Screen.fullScreen ? UITexts.On : UITexts.Off, 1);
                    Selected("set-2", _menu.Cursor == 2);
                    break;
            }
        }

        private void RefreshCards(MenuScreen screen)
        {
            var players = _menu.Players;
            var teams = _menu.TeamOfSlots();
            // La couleur d'équipe n'arrive qu'une fois les équipes choisies ; avant, chacun a la sienne
            bool byTeam = _menu.Style == PlayStyle.Teams && (screen is MenuScreen.Teams or MenuScreen.Maps or MenuScreen.Ready);
            int count = screen is MenuScreen.Join or MenuScreen.Mode ? _menu.Seats : _menu.Participants;
            for (int i = 0; i < 4; i++)
            {
                bool human = i < players.Count, bot = !human && i < count && players.Count > 0;
                bool undecided = screen == MenuScreen.Teams && (human ? _menu.PickOf(players[i]) < 0 : !_menu.AllPicked);
                var color = !human && !bot || undecided ? Paper : TeamColors[byTeam ? teams[i] : i];
                Card($"card-{i}", human || bot, color,
                    human ? UITexts.Player(i) : bot ? UITexts.Bot : i == (players.Count == 0 ? 0 : count) && screen == MenuScreen.Join ? UITexts.PressToJoin : "",
                    human ? Device(players[i]) : bot ? UITexts.Level(_menu.BotLevel) : "");
            }
        }

        private void Card(string name, bool filled, Color color, string title, string info)
        {
            _root.Q<JaggedCard>(name).fill = color;
            Text($"{name}-title", title);
            _root.Q($"{name}-title").EnableInClassList("card-empty", !filled);
            Text($"{name}-info", info);
        }

        private static string Device(PlayerInput input)
        {
            var device = input.devices.FirstOrDefault(d => d is not Mouse);
            if (device == null) return "";
            if (device is Keyboard) return "KEYBOARD";
            string name = device.displayName.ToUpperInvariant();
            return name.Contains("XBOX") || name.Contains("XINPUT") ? "XBOX" : name.Contains("DUAL") || name.Contains("PLAYSTATION") || name.Contains("WIRELESS CONTROLLER") ? "PLAYSTATION"
                : name.Contains("PRO CONTROLLER") || name.Contains("SWITCH") ? "SWITCH" : "GAMEPAD";
        }

        private void RefreshOptions(string prefix, int count)
        {
            for (int i = 0; i < count; i++) Selected($"{prefix}-{i}", i == _menu.Cursor);
        }

        private void RefreshJoin()
        {
            bool ready = _menu.Humans > 0;
            Show(_root.Q("band"), ready);
            Show(_root.Q("begin"), ready);
            Show(_root.Q("bots"), ready);
            Show(_root.Q("level"), ready && _menu.Bots > 0);
            Show(_root.Q("join-hint"), !ready);
            Text("begin", UITexts.PressToBegin(_menu.KeyboardInUse ? "ENTER" : Gamepad.current != null && Gamepad.current.displayName.Contains("Pro Controller") ? "+" : "START"));
            Value("bots", UITexts.Bots(_menu.Bots), 0);
            Value("level", UITexts.Level(_menu.BotLevel), 1);
        }

        private void RefreshMode()
        {
            for (int i = 0; i < 2; i++)
            {
                bool selected = (int)_menu.Style == i;
                Tile($"mode-{i}", selected);
                _root.Q($"mode-{i}-label").EnableInClassList("off", !selected);
            }
            int count = Mathf.Max(2, _menu.Seats);
            Text("mode-0-text", string.Join(" v ", Enumerable.Repeat("1", count)));
            Text("mode-1-text", _menu.TeamSize == 1 ? "1 v 1" : _menu.Seats == 3 && _menu.Bots == 0 ? "2 v 1" : "2 v 2");
        }

        // Écran des équipes : un cube par joueur, au milieu tant qu'il n'a pas choisi, puis dans le panneau de son équipe
        private const float CubeWidth = 150f, CubeHeight = 76f, CubeGap = 10f, CubesCenterY = 556f, TeamCubesCenterY = 587f;
        private static readonly float[] TeamCenterX = { 168f, 1112f };

        private void RefreshTeams()
        {
            var players = _menu.Players;
            var teams = _menu.TeamOfSlots();
            bool done = _menu.AllPicked;
            var waiting = Enumerable.Range(0, players.Count).Where(i => _menu.PickOf(players[i]) < 0).ToList();
            for (int side = 0; side < 2; side++) _root.Q<JaggedCard>($"team-{side}").fill = TeamColors[side];
            for (int i = 0; i < 4; i++)
            {
                // Les bots n'arrivent qu'à la fin : ils complètent les équipes tout seuls
                bool human = i < players.Count, bot = !human && done && i < teams.Length;
                int side = human ? _menu.PickOf(players[i]) : bot ? teams[i] : -1;
                var cube = _root.Q<JaggedCard>($"pick-{i}");
                cube.fill = bot ? Color.Lerp(TeamColors[side], Ink, 0.45f) : Ink;
                cube.style.opacity = human || bot ? 1f : 0f;
                // Tant que d'autres choisissent, un clic sur un cube déjà placé vaut pour le panneau qu'il couvre
                cube.pickingMode = human && (side < 0 || done) ? PickingMode.Position : PickingMode.Ignore;
                Text($"pick-{i}-text", human ? UITexts.Player(i) : UITexts.Bot);

                float x = 640f, y = CubesCenterY;
                if (side >= 0)
                {
                    var mates = Enumerable.Range(0, teams.Length).Where(k => k < players.Count ? _menu.PickOf(players[k]) == side : done && teams[k] == side).ToList();
                    x = TeamCenterX[side];
                    y = TeamCubesCenterY + (mates.IndexOf(i) - (mates.Count - 1) * 0.5f) * (CubeHeight + CubeGap);
                }
                else if (human)
                {
                    int place = waiting.IndexOf(i), row = place / 2, rows = (waiting.Count + 1) / 2, inRow = Mathf.Min(2, waiting.Count - row * 2);
                    x += (place % 2 - (inRow - 1) * 0.5f) * (CubeWidth + CubeGap);
                    y += (row - (rows - 1) * 0.5f) * (CubeHeight + CubeGap);
                }
                cube.style.left = x - CubeWidth * 0.5f;
                cube.style.top = y - CubeHeight * 0.5f;
            }
            Show(_root.Q("teams-left"), !done);
            Show(_root.Q("teams-right"), !done);
            Show(_root.Q("teams-go"), done);
            Selected("teams-go", true);
        }

        private void RefreshMaps()
        {
            var maps = _menu.Candidates;
            int count = maps.Count, current = count == 0 ? -1 : Mathf.Max(0, maps.ToList().IndexOf(_menu.SelectedArena));
            Map("map-1", count == 0 ? null : maps[current], true);
            Map("map-0", count > 2 || (count == 2 && current == 1) ? maps[(current - 1 + count) % count] : null, false);
            Map("map-2", count > 2 || (count == 2 && current == 0) ? maps[(current + 1) % count] : null, false);
            Show(_root.Q("maps-left"), count > 1);
            Show(_root.Q("maps-right"), count > 1);
        }

        private void Map(string name, ArenaDefinition arena, bool selected)
        {
            var tile = _root.Q<JaggedCard>(name);
            Show(tile, arena != null || selected);
            tile.fill = selected ? Ink : new Color(0.72f, 0.70f, 0.67f);
            tile.EnableInClassList("off", !selected);
            var image = _root.Q(name + "-image");
            var preview = arena != null ? arena.preview : null;
            if (image.style.backgroundImage.value.texture != preview) image.style.backgroundImage = preview;
            _root.Q(name + "-text").AddToClassList("map-text");
            Text(name + "-text", UITexts.Map(arena));
        }

        private void RefreshReady()
        {
            bool fight = _menu.Cursor == 0;
            _root.Q<JaggedCard>("fight").fill = fight ? new Color(1f, 0.82f, 0.16f) : new Color(0.83f, 0.81f, 0.77f);
            Tile("modifiers-tile", !fight);
            _root.Q("modifiers-label").EnableInClassList("off", fight);
            Text("modifiers-summary", $"{WinLabel}\n\n{UITexts.Items} {(_menu.ItemsEnabled ? UITexts.On : UITexts.Off)}\n\n{_menu.PhysicsLabel}");
        }

        private string WinLabel
        {
            get
            {
                var (score, time) = MatchMenu.WinRules[_menu.WinRule];
                return score > 0 ? UITexts.FirstTo(score) : UITexts.Time(time);
            }
        }

        private void RefreshModifiers()
        {
            Value("mod-0", WinLabel, 0);
            Value("mod-1", _menu.ItemsEnabled ? UITexts.On : UITexts.Off, 1);
            Value("mod-2", _menu.PhysicsLabel, 2);
            Value("mod-3", _menu.CameraLabel, 3);
        }

        private void RefreshWin()
        {
            RefreshOptions("win", 3);
            var winner = _menu.Winner;
            var match = MatchController.Instance;
            Text("win-heading", winner == null ? UITexts.Draw : UITexts.Wins(UITexts.Team(winner.Name), _menu.TeamMatch));
            _root.Q("win-heading").style.color = winner != null ? Color.Lerp(winner.Color, Ink, 0.25f) : Ink;
            var humans = _menu.Players;
            for (int i = 0; i < 2; i++)
            {
                var player = winner != null && match != null && i < winner.Players.Count ? winner.Players[i] : null;
                Show(_root.Q($"winner-{i}"), player != null);
                if (player == null) continue;
                int slot = humans.FindIndex(p => p.gameObject == player.gameObject);
                Card($"winner-{i}", true, winner.Color, slot >= 0 ? UITexts.Player(slot) : UITexts.Bot, "");
            }
        }

        private void Tile(string name, bool selected)
        {
            _root.Q<JaggedCard>(name).fill = selected ? Dark : new Color(0.70f, 0.68f, 0.65f);
            _root.Q(name).style.scale = new Scale(Vector3.one * (selected ? 1.06f : 1f));
        }

        private void Value(string row, string value, int cursor)
        {
            Text($"{row}-value", value);
            Selected(row, _menu.Cursor == cursor);
        }

        private void Selected(string name, bool selected)
        {
            var element = _root.Q<JaggedCard>(name);
            element.fill = selected ? Ink : Color.clear;
            element.EnableInClassList("selected", selected);
        }

        private void Text(string name, string text)
        {
            var label = _root.Q<Label>(name);
            if (label != null && label.text != text) label.text = text;
        }

        private static void Show(VisualElement element, bool visible)
        {
            var display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (element.style.display != display) element.style.display = display;
        }
        #endregion
    }
}

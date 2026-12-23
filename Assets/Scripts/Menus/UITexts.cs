using System.Collections.Generic;
using Assets.Scripts.Bot;
using Assets.Scripts.Match;

namespace Assets.Scripts.Menus
{
    /// <summary>
    /// Tous les textes affichés par l'interface (menus, HUD), en anglais comme la maquette : c'est ici qu'on traduit.
    /// Les textes fixes de GameUI.uxml sont remplacés au lancement par ceux-ci.
    /// </summary>
    public static class UITexts
    {
        public const string LogoTop = "RACCOON", LogoBottom = "STRIKERS";
        public const string Game = "GAME", Settings = "SETTINGS", Credits = "CREDITS", Quit = "QUIT";
        public const string PressToJoin = "PRESS\nTO JOIN", Bot = "BOT", Back = "BACK";
        public const string GameMode = "GAME MODE", Ffa = "FFA", Teams = "TEAMS";
        public const string PickTeams = "PICK TEAMS", Blue = "BLUE", Red = "RED", Continue = "CONTINUE", Maps = "MAPS", Ready = "READY", Modifiers = "MODIFIERS", Fight = "FIGHT!";
        public const string Win = "WIN", Items = "ITEMS", Physics = "PHYSICS", Camera = "CAMERA", Auto = "AUTO", Default = "DEFAULT", TopDown = "TOP DOWN";
        public const string Volume = "VOLUME", Fullscreen = "FULLSCREEN", On = "ON", Off = "OFF", Test = "TEST";
        public const string Pause = "PAUSE", Resume = "RESUME", Controls = "CONTROLS", GotIt = "GOT IT";
        public const string Move = "MOVE", Dash = "DASH", Shoot = "SHOOT", Object = "OBJECT";
        public const string NewGame = "NEW GAME", ChangeMap = "CHANGE MAP", BackToMenu = "BACK TO MENU";
        public const string Goal = "GOAL", OwnGoal = "OWN GOAL", SuddenDeath = "SUDDEN DEATH", Draw = "DRAW";
        public const string NoMap = "NO MAP FOR THIS MODE", NoPlayer = "PRESS ANY BUTTON TO JOIN";
        public const string CreditsText = "A GAME BY BLACE GAMES\n\nFONT  CLIMATE CRISIS (OFL)\nEFFECTS  EPIC TOON FX, FEEL";

        // Commandes : manette, puis clavier / souris (les lettres de déplacement suivent la disposition du clavier)
        public const string PadMove = "L STICK", PadDash = "B", PadShoot = "A", PadObject = "X";
        public const string MouseDash = "R CLICK", MouseShoot = "L CLICK";

        public static string PressToBegin(string button) => $"PRESS {button} TO BEGIN";
        public static string Bots(int count) => count == 1 ? "1 BOT" : $"{count} BOTS";
        public static string Player(int slot) => $"P{slot + 1}";
        public static string FirstTo(int score) => $"FIRST TO {score}";
        public static string Time(float seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:00}";
        public static string Wins(string team, bool teams) => teams ? $"{team} TEAM\nWINS" : $"{team}\nWINS";

        public static string Level(BotLevel level) => level switch
        {
            BotLevel.Facile => "EASY",
            BotLevel.Difficile => "HARD",
            _ => "NORMAL",
        };

        private static readonly Dictionary<string, string> TeamNames = new()
        {
            { "Bleus", "BLUE" }, { "Rouges", "RED" }, { "Verts", "GREEN" }, { "Jaunes", "YELLOW" }, { "Violets", "PURPLE" }, { "Oranges", "ORANGE" },
        };

        public static string Team(string name) => TeamNames.TryGetValue(name, out var text) ? text : name.ToUpperInvariant();

        /// <summary>Nom de map affiché : les arènes génériques sont des terrains d'entraînement</summary>
        public static string Map(ArenaDefinition arena) =>
            arena == null ? NoMap
            : arena.name.StartsWith("Map_Impasse") ? "TRASH SQUARE"
            : arena.name.StartsWith("Arene_") ? "TRAINING"
            : arena.DisplayName.ToUpperInvariant();
    }
}

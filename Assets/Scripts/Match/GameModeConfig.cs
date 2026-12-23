using System;
using System.Collections.Generic;
using Assets.Scripts.Bot;
using UnityEngine;

namespace Assets.Scripts.Match
{
    public enum WinCondition
    {
        /// <summary>La première équipe à X points gagne</summary>
        ScoreLimit,
        /// <summary>L'équipe qui a le plus de points au bout de X minutes gagne</summary>
        TimeLimit,
    }

    [Serializable]
    public class TeamDefinition
    {
        public string name = "Équipe";
        public Color color = Color.white;
        [Min(1)] public int playerCount = 1;

        public TeamDefinition() { }

        public TeamDefinition(string name, Color color, int playerCount)
        {
            this.name = name;
            this.color = color;
            this.playerCount = playerCount;
        }
    }

    /// <summary>
    /// Règles d'un mode de jeu (1v1, 2v2, 1v1v1v1, FFA...), choisi par le MatchController de chaque arène :
    /// l'arène fournit les buts et les placements (ArenaDefinition), le mode fournit les équipes et les conditions de victoire.
    /// </summary>
    [CreateAssetMenu(fileName = "GameMode", menuName = "Raccoon Strikers/Mode de jeu")]
    public class GameModeConfig : ScriptableObject
    {
        [Header("Équipes")]
        public string displayName = "1v1";
        [Tooltip("Une entrée par équipe. FFA = autant d'équipes que de joueurs, 1 joueur chacune")]
        public List<TeamDefinition> teams = new()
        {
            new TeamDefinition("Bleus", new Color(0.25f, 0.55f, 1f), 1),
            new TeamDefinition("Rouges", new Color(1f, 0.35f, 0.3f), 1),
        };
        [Tooltip("Colore les joueurs et leur score avec la couleur de leur équipe")]
        public bool applyTeamColors = true;

        [Header("Contacts entre joueurs")]
        [Tooltip("Les joueurs se bousculent (collisions physiques) ; un dash ou une glissade qui percute un joueur le sonne")]
        public bool playerCollisions = true;
        [Tooltip("Les coéquipiers aussi peuvent être sonnés ou mis KO (tirs, dashs). Décoché : seuls les adversaires")]
        public bool friendlyFire = true;

        [Header("Victoire")]
        public WinCondition winCondition = WinCondition.ScoreLimit;
        [Min(1)] public int scoreToWin = 5;
        [Tooltip("Durée du match en secondes (mode TimeLimit)")]
        [Min(10)] public float matchDuration = 180f;
        [Tooltip("Mode TimeLimit : en cas d'égalité à la fin du temps, le prochain but gagne")]
        public bool suddenDeathOnTie = true;

        [Header("Déroulement")]
        [Tooltip("Pause après un but avant la remise en jeu (s)")]
        [Min(0)] public float goalPauseDuration = 3f;
        [Tooltip("Délai avant l'engagement au début du match et après un but (s)")]
        [Min(0)] public float kickoffDelay = 1f;
        [Tooltip("Replace les joueurs à leur point d'apparition après chaque but")]
        public bool resetPlayersAfterGoal = true;
        [Tooltip("Délai avant de relancer un nouveau match une fois terminé (s)")]
        [Min(0)] public float restartDelay = 6f;

        [Header("Bots")]
        [Tooltip("Complète les places libres avec des bots. Un joueur qui rejoint prend la place d'un bot")]
        public bool fillWithBots = true;
        public BotLevel botLevel = BotLevel.Normal;
        [Tooltip("Réglages de bot personnalisés (remplace botLevel si renseigné)")]
        public BotDifficulty botDifficultyOverride;

        private BotDifficulty _runtimeDifficulty;

        public BotDifficulty ResolveBotDifficulty()
        {
            if (botDifficultyOverride != null) return botDifficultyOverride;
            if (_runtimeDifficulty == null || _runtimeDifficulty.level != botLevel)
                _runtimeDifficulty = BotDifficulty.CreatePreset(botLevel);
            return _runtimeDifficulty;
        }

        /// <summary>Mode utilisé quand aucun asset n'est assigné : 1v1, premier à 5, complété par un bot</summary>
        public static GameModeConfig CreateDefault()
        {
            var mode = CreateInstance<GameModeConfig>();
            mode.name = "1v1 (défaut)";
            return mode;
        }
    }
}

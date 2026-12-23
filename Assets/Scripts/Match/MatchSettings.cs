using System.Collections.Generic;
using Assets.Scripts.Bot;
using UnityEngine;

namespace Assets.Scripts.Match
{
    /// <summary>
    /// Choix faits dans le menu d'avant-match, lus par le MatchController de l'arène chargée.
    /// Null = pas de menu : le mode de l'arène décide seul (places libres remplies par des bots).
    /// </summary>
    public class MatchSettings
    {
        public static MatchSettings Current { get; set; }

        /// <summary>Nombre de joueurs humains attendus : leurs places ne sont pas prises par des bots, ils rejoignent en appuyant sur un bouton</summary>
        public int HumanCount = 1;
        /// <summary>Nombre de bots ajoutés (dans la limite des places libres)</summary>
        public int BotCount = 1;
        public BotLevel BotLevel = BotLevel.Normal;
        /// <summary>Mode « Test des objets » : pas de score ni de fin de manche, panneau pour se donner les objets</summary>
        public bool ItemTest;
        /// <summary>Équipe choisie par chaque joueur (PlayerInput.playerIndex -> index d'équipe). Absent, ou équipe pleine : placement automatique</summary>
        public readonly Dictionary<int, int> TeamOfPlayer = new();
        /// <summary>Score à atteindre (0 = pas de limite de score)</summary>
        public int ScoreToWin;
        /// <summary>Durée du match en secondes (0 = pas de limite de temps). Ni score ni durée : règle du mode de l'arène</summary>
        public float MatchDuration;
        public bool Items = true;
        /// <summary>Fin de match : on attend <see cref="MatchController.StartRematch"/> au lieu de relancer tout seul</summary>
        public bool WaitForRematch;

        /// <summary>Mode de l'arène avec la condition de victoire choisie (une copie : l'asset n'est pas modifié)</summary>
        public GameModeConfig Apply(GameModeConfig mode)
        {
            if (ScoreToWin <= 0 && MatchDuration <= 0f) return mode;
            var copy = Object.Instantiate(mode);
            copy.name = mode.name;
            copy.winCondition = ScoreToWin > 0 ? WinCondition.ScoreLimit : WinCondition.TimeLimit;
            if (ScoreToWin > 0) copy.scoreToWin = ScoreToWin;
            else copy.matchDuration = MatchDuration;
            return copy;
        }
    }
}

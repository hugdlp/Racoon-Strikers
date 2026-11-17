using Assets.Scripts.Bot;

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
    }
}

using UnityEngine;

namespace Assets.Scripts.Bot
{
    public enum BotLevel { Facile, Normal, Difficile }

    /// <summary>
    /// Réglages de comportement d'un bot. Des presets sont générés par code (CreatePreset),
    /// un asset peut être créé pour ajuster finement (Create > Raccoon Strikers > Difficulté de bot).
    /// </summary>
    [CreateAssetMenu(fileName = "BotDifficulty", menuName = "Raccoon Strikers/Difficulté de bot")]
    public class BotDifficulty : ScriptableObject
    {
        [Tooltip("Preset dont sont issues les valeurs (informatif)")]
        public BotLevel level = BotLevel.Normal;

        [Header("Perception")]
        [Tooltip("Délai entre deux décisions (s). Plus bas = réagit plus vite")]
        [Min(0.02f)] public float reactionTime = 0.25f;
        [Tooltip("Anticipation de la trajectoire du palet (s) : jusqu'où le bot cherche un point d'interception. 0 = court après le palet")]
        [Min(0)] public float anticipation = 0.8f;
        [Tooltip("Chance par décision de garder la décision précédente (hésitation)")]
        [Range(0, 1)] public float mistakeChance = 0.1f;

        [Header("Déplacement")]
        [Tooltip("Amplitude max du stick virtuel (1 = vitesse max)")]
        [Range(0.1f, 1)] public float moveSpeed = 0.85f;
        [Tooltip("Tendance à revenir défendre son but quand le palet approche")]
        [Range(0, 1)] public float defenseBias = 0.5f;
        [Tooltip("Chance d'esquiver un palet à pleine vitesse qui arrive dessus")]
        [Range(0, 1)] public float dodgeChance = 0.35f;

        [Header("Tir")]
        [Tooltip("Nombre d'angles de visée testés (simulation de trajectoire)")]
        [Range(1, 48)] public int aimSamples = 12;
        [Tooltip("Erreur de visée max en degrés")]
        [Range(0, 90)] public float aimError = 15f;
        [Tooltip("Charge visée avant de tirer (0 = tap, 1 = charge complète)")]
        [Range(0, 1)] public float chargeAmount = 0.5f;
        [Tooltip("Temps max passé à viser avant de tirer quand même (s)")]
        [Min(0.1f)] public float maxAimTime = 0.8f;

        [Header("Dash")]
        [Tooltip("Chance de dasher sur le palet quand il est bien aligné avec le but adverse")]
        [Range(0, 1)] public float dashChance = 0.25f;

        [Header("Objets")]
        [Tooltip("Chance par décision d'aller ramasser un objet de son camp quand rien ne presse")]
        [Range(0, 1)] public float itemPickupChance = 0.5f;
        [Tooltip("Chance par décision d'utiliser son objet quand c'est le bon moment")]
        [Range(0, 1)] public float itemUseChance = 0.5f;
        [Tooltip("Chance de suivre le faux palet quand un adversaire tire avec le leurre")]
        [Range(0, 1)] public float decoyGullibility = 0.5f;

        public static BotDifficulty CreatePreset(BotLevel level)
        {
            var d = CreateInstance<BotDifficulty>();
            d.name = $"Bot {level}";
            d.level = level;
            switch (level)
            {
                case BotLevel.Facile:
                    d.reactionTime = 0.45f;
                    d.anticipation = 0.3f;
                    d.mistakeChance = 0.25f;
                    d.moveSpeed = 0.65f;
                    d.defenseBias = 0.25f;
                    d.dodgeChance = 0.05f;
                    d.aimSamples = 6;
                    d.aimError = 35f;
                    d.chargeAmount = 0.2f;
                    d.maxAimTime = 0.5f;
                    d.dashChance = 0.05f;
                    d.itemPickupChance = 0.25f;
                    d.itemUseChance = 0.25f;
                    d.decoyGullibility = 0.7f;
                    break;
                case BotLevel.Normal:
                    // valeurs par défaut des champs
                    break;
                case BotLevel.Difficile:
                    d.reactionTime = 0.1f;
                    d.anticipation = 1.5f;
                    d.mistakeChance = 0.02f;
                    d.moveSpeed = 1f;
                    d.defenseBias = 0.7f;
                    d.dodgeChance = 0.75f;
                    d.aimSamples = 24;
                    d.aimError = 4f;
                    d.chargeAmount = 0.8f;
                    d.maxAimTime = 1f;
                    d.dashChance = 0.5f;
                    d.itemPickupChance = 0.8f;
                    d.itemUseChance = 0.8f;
                    d.decoyGullibility = 0.3f;
                    break;
            }
            return d;
        }
    }
}

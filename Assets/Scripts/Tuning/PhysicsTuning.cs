using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Assets.Scripts.Tuning
{
    /// <summary>
    /// Config de réglages physiques. Chaque ligne cochée remplace la valeur d'origine des objets (prefab / scène),
    /// chaque ligne décochée la laisse intacte : une config vide (tout décoché) ne change rien au jeu.
    /// La config active est choisie par le <see cref="PhysicsTuningController"/> de la scène et s'applique en direct.
    /// Les valeurs par défaut ci-dessous sont celles du jeu au moment de la création (voir "Lire les valeurs d'origine").
    /// </summary>
    [CreateAssetMenu(fileName = "Physique", menuName = "Raccoon Strikers/Réglages physiques")]
    public class PhysicsTuning : ScriptableObject
    {
        [Tooltip("Ce que cette config teste et ce qu'il faut observer (affiché dans le panneau en jeu)")]
        [TextArea(2, 6)]
        public string description;

        [Header("Joueur : déplacement")]
        [Tuning("Vitesse de déplacement", 0f, 15f)]
        [Tooltip("Vitesse normale du joueur (unités/s)")]
        public TunableFloat moveSpeed = new(5.8f);

        [Tuning("Vitesse pendant la charge (× vitesse)", 0f, 1f)]
        [Tooltip("Fraction de la vitesse gardée en chargeant un tir (palet hors de la zone d'arrêt)")]
        public TunableFloat chargingMoveFactor = new(0.2f);

        [Tuning("Vitesse de rotation", 1f, 60f)]
        [Tooltip("Rapidité avec laquelle le joueur s'oriente vers le stick")]
        public TunableFloat turnSpeed = new(20f);

        [Header("Joueur : tir")]
        [Tuning("Puissance min (tap)", 0f, 15f)]
        [Tooltip("Puissance d'un tir tapé ou au début de la charge")]
        public TunableFloat shootMinPower = new(3.8f);

        [Tuning("Puissance max (charge complète)", 0f, 15f)]
        public TunableFloat shootMaxPower = new(6f);

        [Tuning("Durée de charge max (s)", 0.05f, 3f)]
        [Tooltip("Temps pour atteindre la puissance max")]
        public TunableFloat maxChargeTime = new(0.7f);

        [Tuning("Seuil du tap (s)", 0f, 0.5f)]
        [Tooltip("En dessous, le tir est un tap à puissance min")]
        public TunableFloat tapThreshold = new(0.15f);

        [Tuning("Délai entre deux tirs (s)", 0f, 2f)]
        public TunableFloat shootCooldown = new(0.5f);

        [Header("Joueur : dash et glissade")]
        [Tuning("Vitesse du dash", 0f, 40f)]
        public TunableFloat dashSpeed = new(15f);

        [Tuning("Durée du dash (s)", 0.02f, 1f)]
        public TunableFloat dashTime = new(0.15f);

        [Tuning("Puissance du dash sur le palet", 0f, 15f)]
        public TunableFloat dashPower = new(5f);

        [Tuning("Délai entre deux dashs (s)", 0f, 2f)]
        public TunableFloat dashCooldown = new(0.3f);

        [Tuning("Vitesse de glissade", 0f, 30f)]
        public TunableFloat glideSpeed = new(11f);

        [Tuning("Durée max de glissade (s)", 0f, 3f)]
        public TunableFloat glideTime = new(1f);

        [Tuning("Friction de glissade", 0f, 1f)]
        [Tooltip("Part de la vitesse de glissade gardée après 1 s (1 = aucune perte)")]
        public TunableFloat glideFriction = new(0.08f);

        [Tuning("Courbure de glissade", 0f, 5f)]
        [Tooltip("Capacité à incurver la glissade au stick")]
        public TunableFloat glideCurveStrength = new(0.8f);

        [Header("Joueur : straff")]
        [Tuning("Vitesse du straff", 0f, 30f)]
        public TunableFloat straffSpeed = new(9f);

        [Tuning("Durée du straff (s)", 0f, 0.5f)]
        public TunableFloat straffTime = new(0.11f);

        [Header("Zones de détection du joueur (rayon local, ×0.35 environ en monde)")]
        [Tuning("Zone d'arrêt (réception, KO)", 0f, 3f)]
        public TunableFloat stopZoneRadius = new(0.85f);

        [Tuning("Zone de tir", 0f, 6f)]
        public TunableFloat shootZoneRadius = new(2.4f);

        [Tuning("Zone de tir élargie (après un tir)", 0f, 6f)]
        public TunableFloat shootZoneExpandedRadius = new(3.2f);

        [Tuning("Zone de dash (visée auto)", 0f, 10f)]
        public TunableFloat dashZoneRadius = new(4.5f);

        [Tuning("Zone de frappe en dash", 0f, 5f)]
        public TunableFloat dashShootZoneRadius = new(1.5f);

        [Tuning("Zone de straff", 0f, 8f)]
        public TunableFloat straffZoneRadius = new(3.5f);

        [Header("Palet")]
        [Tuning("Vitesse min", 0f, 30f)]
        [Tooltip("Le palet libre ne descend jamais sous cette vitesse")]
        public TunableFloat puckMinSpeed = new(7f);

        [Tuning("Vitesse d'éjection (KO)", 0f, 50f)]
        [Tooltip("Au-dessus, le palet met KO le joueur touché")]
        public TunableFloat puckEjectionSpeed = new(18f);

        [Tuning("Friction (par pas physique)", 0.9f, 1f)]
        [Tooltip("Vitesse gardée à chaque pas physique au-dessus de la vitesse min (1 = aucune perte). Dépend de la fréquence physique")]
        public TunableFloat puckFriction = new(0.98f);

        [Tuning("Force de la courbe", 0f, 5f)]
        [Tooltip("Rapidité avec laquelle un tir courbé tourne vers sa direction finale")]
        public TunableFloat puckSwerveStrength = new(1f);

        [Tuning("Influence de la vitesse du palet", 0.5f, 20f)]
        [Tooltip("Plus haut = la vitesse du palet avant le tir s'ajoute moins à la puissance")]
        public TunableFloat puckSpeedInfluence = new(6f);

        [Tuning("Freinage du palet stoppé", 0f, 100f)]
        [Tooltip("Rapidité avec laquelle le palet s'immobilise quand un joueur le stoppe")]
        public TunableFloat puckStopBrake = new(30f);

        [Tuning("Vitesse d'un tir ultra", 20f, 200f)]
        [Tooltip("Un tir qui part plus vite que ça (relancer un palet lancé à pleine vitesse) traverse les joueurs sans être dévié et les éjecte")]
        public TunableFloat puckUltraShotSpeed = new(60f);

        [Tuning("Rebonds d'un tir ultra", 1f, 6f)]
        [Tooltip("Le tir ultra s'arrête à ce rebond sur un mur (2 = il garde un rebond, perdu au deuxième)")]
        public TunableFloat puckUltraMaxBounces = new(2f);

        [Tuning("Distance avant rebond qui coupe l'ultra", 0f, 30f)]
        [Tooltip("Si le tir ultra a déjà parcouru plus que ça quand il touche un mur (but raté), il s'arrête dès ce rebond ; un petit rebond proche le garde")]
        public TunableFloat puckUltraBounceDistance = new(6f);

        [Tuning("Vitesse après la fin d'un ultra", 0f, 40f)]
        [Tooltip("Vitesse du palet quand un rebond coupe le tir ultra (sous la vitesse d'éjection, il ne met plus KO)")]
        public TunableFloat puckUltraEndSpeed = new(15f);

        [Tuning("Vitesse max", 10f, 120f)]
        [Tooltip("Le palet ne dépasse jamais cette vitesse (tirs enchaînés sur un palet déjà rapide)")]
        public TunableFloat puckMaxSpeed = new(80f);

        [Tuning("Délai entre deux pinchs (s)", 0f, 1f)]
        [Tooltip("Un même joueur ne peut pas re-pincer le palet avant ce délai (évite qu'il le coince en le poussant)")]
        public TunableFloat puckPinchCooldown = new(0.25f);

        [Tuning("Distance du mur pour dévier le pinch", 0f, 3f)]
        [Tooltip("Mur à moins de cette distance devant le palet pincé : il part le long du mur au lieu de s'y écraser. 0 = désactivé")]
        public TunableFloat puckPinchWallDistance = new(0.6f);

        [Header("Contacts entre joueurs")]
        [Tuning("Durée sonné (s)", 0f, 2f)]
        [Tooltip("Temps pendant lequel un joueur sonné (coup de queue, tacle) ne peut rien faire")]
        public TunableFloat hitStunTime = new(0.4f);

        [Tuning("Portée du coup de queue", 0f, 3f)]
        [Tooltip("Quand un joueur tire, les autres joueurs à moins de cette distance (unités monde) sont sonnés")]
        public TunableFloat swingRadius = new(1f);

        [Tuning("Recul sur coup de queue", 0f, 30f)]
        [Tooltip("Vitesse de recul d'un joueur sonné par le coup de queue d'un tir")]
        public TunableFloat swingKnockback = new(6f);

        [Tuning("Recul sur tacle", 0f, 30f)]
        [Tooltip("Vitesse de recul d'un joueur percuté par un dash ou une glissade")]
        public TunableFloat tackleKnockback = new(8f);

        [Tuning("Vitesse min du tacle", 0f, 30f)]
        [Tooltip("Vitesse du dash / de la glissade vers le joueur percuté à partir de laquelle il est sonné")]
        public TunableFloat tackleMinSpeed = new(6f);

        [Tuning("Freinage sonné", 0.5f, 30f)]
        [Tooltip("Freinage du recul d'un joueur sonné (par seconde) : plus bas = il glisse plus loin, jusqu'au palet s'il est envoyé dessus")]
        public TunableFloat hitBrake = new(5f);

        [Header("Monde")]
        [Tuning("Fréquence physique (Hz)", 30f, 240f)]
        [Tooltip("Pas physiques par seconde. La friction du palet s'appliquant à chaque pas, la changer modifie aussi le freinage")]
        public TunableFloat physicsRate = new(120f);

        #region Config active
        /// <summary>Config appliquée aux objets (null = valeurs d'origine)</summary>
        public static PhysicsTuning Active { get; private set; }

        /// <summary>Levé quand la config active change ou qu'une de ses valeurs est modifiée</summary>
        public static event Action Changed;

        public static void SetActive(PhysicsTuning tuning)
        {
            Active = tuning;
            NotifyChanged();
        }

        public static void NotifyChanged() => Changed?.Invoke();

        // Modification dans l'inspecteur pendant le jeu : application immédiate
        private void OnValidate()
        {
            if (Application.isPlaying && this == Active) NotifyChanged();
        }
        #endregion

        #region Valeurs d'origine
        private static readonly Dictionary<string, float> Origins = new();

        /// <summary>Mémorise la valeur d'origine d'un réglage (la première remontée est gardée)</summary>
        public static void ReportOrigin(string name, float value) => Origins.TryAdd(name, value);

        public static bool TryGetOrigin(string name, out float value) => Origins.TryGetValue(name, out value);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Active = null;
            Changed = null;
            Origins.Clear();
        }
        #endregion

        #region Description des champs (inspecteur, panneau en jeu)
        public sealed class Field
        {
            public string Name;
            public string Label;
            public string Section;
            public string Tooltip;
            public float Min;
            public float Max;
            public FieldInfo Info;

            public TunableFloat Get(PhysicsTuning tuning) => (TunableFloat)Info.GetValue(tuning);
            public void Set(PhysicsTuning tuning, TunableFloat value) => Info.SetValue(tuning, value);
        }

        private static List<Field> _fields;
        private static Dictionary<string, Field> _fieldsByName;

        /// <summary>Tous les réglages, dans l'ordre de déclaration</summary>
        public static IReadOnlyList<Field> Fields
        {
            get
            {
                if (_fields == null) BuildFields();
                return _fields;
            }
        }

        public static Field FindField(string name)
        {
            if (_fields == null) BuildFields();
            if (_fieldsByName.TryGetValue(name, out var field)) return field;
            Debug.LogError($"[PhysicsTuning] Réglage inconnu : {name}");
            return null;
        }

        public TunableFloat Get(string name)
        {
            var field = FindField(name);
            return field != null ? field.Get(this) : default;
        }

        private static void BuildFields()
        {
            _fields = new List<Field>();
            _fieldsByName = new Dictionary<string, Field>();
            string section = "";

            foreach (var info in typeof(PhysicsTuning).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (info.FieldType != typeof(TunableFloat)) continue;

                var header = info.GetCustomAttribute<HeaderAttribute>();
                if (header != null) section = header.header;
                var tuning = info.GetCustomAttribute<TuningAttribute>();
                var tooltip = info.GetCustomAttribute<TooltipAttribute>();

                var field = new Field
                {
                    Name = info.Name,
                    Label = tuning != null ? tuning.Label : info.Name,
                    Section = section,
                    Tooltip = tooltip != null ? tooltip.tooltip : "",
                    Min = tuning != null ? tuning.Min : 0f,
                    Max = tuning != null ? tuning.Max : 0f,
                    Info = info,
                };
                _fields.Add(field);
                _fieldsByName[info.Name] = field;
            }
        }
        #endregion
    }
}

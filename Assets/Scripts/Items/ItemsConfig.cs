using System;
using Assets.Scripts.Tuning;
using UnityEngine;

namespace Assets.Scripts.Items
{
    /// <summary>Réglages communs à tous les objets d'un même type pour le tirage</summary>
    [Serializable]
    public class ItemDrawSettings
    {
        [Tooltip("L'objet peut apparaître")]
        [Label("Peut apparaître")] public bool enabled = true;
        [Tooltip("Chance relative d'être tiré (courant = 1, rare = 0.4, très rare = 0.15)")]
        [Tuning("Poids au tirage", 0f, 3f)] public float weight = 1f;
        [Tooltip("Puissance de l'objet pour le rattrapage : 1 = le plus fort (l'équipe menée le tire plus souvent), 0 = le plus faible (c'est plutôt l'équipe qui mène qui le tire)")]
        [Tuning("Puissance (rattrapage)", 0f, 1f)] public float power = 0.5f;
    }

    /// <summary>Boisson énergisante : le joueur va plus vite (déplacement, dash, glissade) pendant quelques secondes</summary>
    [Serializable]
    public class EnergyDrinkSettings
    {
        [Label("Tirage")] public ItemDrawSettings draw = new() { power = 0.8f };
        [Tooltip("Durée de l'effet. Boire pendant l'effet relance la durée (pas de cumul de vitesse)")]
        [Tuning("Durée (s)", 0.5f, 10f)] public float duration = 6f;
        [Tooltip("Multiplie la vitesse de déplacement (la charge reste aussi lente que d'habitude)")]
        [Tuning("Vitesse (×)", 1f, 3f)] public float speedMultiplier = 1.5f;
        [Tooltip("Multiplie la vitesse du dash et de la glissade")]
        [Tuning("Dash et glissade (×)", 1f, 3f)] public float dashMultiplier = 1.2f;
        [Tooltip("Sur la fin de l'effet, la traînée s'amincit et pâlit pendant cette durée (pas de compteur affiché)")]
        [Tuning("Fondu de fin (s)", 0f, 3f)] public float fadeOutDuration = 1.2f;
        [Tooltip("Couleur de la canette, du cercle au sol et de la traînée")]
        public Color color = new(0.45f, 1f, 0.25f);
    }

    /// <summary>Barre de chocolat : tirs plus forts pendant quelques secondes, mais le joueur est plus lent (déplacement et dash)</summary>
    [Serializable]
    public class ChocolateSettings
    {
        [Label("Tirage")] public ItemDrawSettings draw = new() { weight = 0.4f, power = 1f };
        [Tooltip("Durée de l'effet. Manger pendant l'effet relance la durée ; prendre une boisson le remplace")]
        [Tuning("Durée (s)", 0.5f, 10f)] public float duration = 5f;
        [Tooltip("Multiplie la puissance des tirs (tap, charge, straff) : un tir chargé dépasse bien plus souvent la vitesse qui met KO")]
        [Tuning("Puissance de tir (×)", 1f, 3f)] public float shootMultiplier = 1.5f;
        [Tooltip("Multiplie la vitesse de déplacement")]
        [Tuning("Vitesse (×)", 0.3f, 1f)] public float speedMultiplier = 0.75f;
        [Tooltip("Multiplie la vitesse du dash et de la glissade")]
        [Tuning("Dash et glissade (×)", 0.3f, 1f)] public float dashMultiplier = 0.75f;
        [Tooltip("Sur la fin de l'effet, les miettes se raréfient pendant cette durée (pas de compteur affiché)")]
        [Tuning("Fondu de fin (s)", 0f, 3f)] public float fadeOutDuration = 1.2f;
        [Tooltip("Couleur du chocolat et des miettes")]
        public Color color = new(0.55f, 0.32f, 0.15f);
        [Tooltip("Couleur du papier")]
        public Color wrapperColor = new(0.95f, 0.75f, 0.2f);
    }

    /// <summary>
    /// Lance-conserve : une conserve part tout droit devant le joueur. Elle traverse le palet et les barrières des joueurs,
    /// s'arrête au premier mur. Un adversaire touché est éjecté vers l'arrière puis sort du jeu un moment (dur à placer, mais ça fait très mal).
    /// </summary>
    [Serializable]
    public class CanThrowerSettings
    {
        [Label("Tirage")] public ItemDrawSettings draw = new() { weight = 1f, power = 0f };
        [Tuning("Vitesse de la conserve", 4f, 40f)] public float speed = 16f;
        [Tooltip("Distance max parcourue (par défaut : jusqu'au mur ou au premier adversaire)")]
        [Tuning("Portée", 2f, 60f)] public float range = 60f;
        [Tooltip("Distance au centre d'un joueur à partir de laquelle il est touché")]
        [Tuning("Rayon de touche", 0.1f, 1.5f)] public float hitRadius = 0.55f;
        [Tooltip("Taille de la conserve en vol")]
        [Tuning("Taille en vol", 0.5f, 3f)] public float projectileScale = 1.6f;
        [Tooltip("Vitesse à laquelle le joueur touché est projeté vers l'arrière (direction de la conserve)")]
        [Tuning("Vitesse d'éjection", 0f, 25f)] public float knockbackSpeed = 10f;
        [Tooltip("Durée de l'envol avant de disparaître (on doit bien le voir partir)")]
        [Tuning("Durée de l'éjection (s)", 0f, 2f)] public float knockbackTime = 0.8f;
        [Tooltip("Hauteur de l'envol (0 = glisse au sol)")]
        [Tuning("Hauteur de l'envol", 0f, 6f)] public float flightHeight = 2.5f;
        [Tooltip("Coché : après l'éjection, le joueur disparaît et réapparaît à son point d'apparition. Décoché : il reste KO sur place")]
        [Label("Sort du jeu puis réapparaît")] public bool removeFromPlay = true;
        [Tooltip("Temps hors du jeu après l'éjection, avant de réapparaître (ou durée du KO s'il ne sort pas du jeu)")]
        [Tuning("Hors jeu / KO (s)", 0f, 6f)] public float outTime = 1.6f;
        [Tooltip("Après sa réapparition, le joueur ne peut pas être touché par une conserve pendant ce temps (il clignote)")]
        [Tuning("Invulnérable après (s)", 0f, 3f)] public float respawnImmunity = 1f;
        public Color color = new(0.72f, 0.74f, 0.78f);
        [Tooltip("Couleur de l'étiquette de la conserve et du cercle au sol")]
        public Color labelColor = new(0.9f, 0.25f, 0.2f);
    }

    /// <summary>
    /// Pétard : lancé en cloche devant le joueur (passe au-dessus des barrières), un cercle rouge marque au sol où il va tomber.
    /// Il explose peu après : tous les joueurs dans la zone (lanceur compris) sont mis KO et repoussés depuis le centre, le palet est soufflé.
    /// </summary>
    [Serializable]
    public class FirecrackerSettings
    {
        [Label("Tirage")] public ItemDrawSettings draw = new() { weight = 0.4f, power = 0.4f };
        [Tooltip("Distance du point de chute devant le joueur (raccourcie par un mur)")]
        [Tuning("Portée", 1f, 12f)] public float range = 7f;
        [Tuning("Durée du vol (s)", 0.1f, 1.5f)] public float flightTime = 0.55f;
        [Tuning("Hauteur du vol", 0f, 3f)] public float arcHeight = 1.2f;
        [Tooltip("Petits rebonds à l'arrivée au sol (0 = s'arrête net)")]
        [Tuning("Nombre de rebonds", 0f, 4f)] public float bounceCount = 2f;
        [Tooltip("Hauteur du premier rebond (les suivants sont plus petits)")]
        [Tuning("Hauteur des rebonds", 0f, 1f)] public float bounceHeight = 0.18f;
        [Tooltip("Distance parcourue au premier rebond (les suivants sont plus courts)")]
        [Tuning("Longueur des rebonds", 0f, 1.5f)] public float bounceDistance = 0.35f;
        [Tuning("Durée du premier rebond (s)", 0.05f, 0.6f)] public float bounceTime = 0.16f;
        [Tooltip("Délai entre l'arrêt et l'explosion : le temps de s'écarter")]
        [Tuning("Mèche au sol (s)", 0f, 2f)] public float fuseTime = 0.4f;
        [Tuning("Rayon de l'explosion", 0.3f, 4f)] public float radius = 1.725f;
        [Tooltip("Durée du KO des joueurs pris dans l'explosion (ils restent sur le terrain)")]
        [Tuning("KO (s)", 0f, 5f)] public float koTime = 1.5f;
        [Tooltip("Vitesse à laquelle un joueur au centre est repoussé (moitié au bord de la zone)")]
        [Tuning("Recul des joueurs", 0f, 20f)] public float knockbackSpeed = 8f;
        [Tuning("Durée du recul (s)", 0f, 1f)] public float knockbackTime = 0.3f;
        [Tooltip("Vitesse donnée au palet soufflé au bord de l'explosion (au-dessus de 18 il met KO, mais le frottement l'y ramène en quelques centimètres)")]
        [Tuning("Souffle sur le palet (bord)", 0f, 60f)] public float puckBlastSpeed = 20f;
        [Tooltip("Vitesse donnée au palet au cœur de l'explosion : un vrai tir qui met KO (36 m/s ≈ 7 m dangereux, un tap part à ~27)")]
        [Tuning("Souffle sur le palet (cœur)", 0f, 60f)] public float puckBlastCoreSpeed = 36f;
        public Color color = new(0.85f, 0.14f, 0.1f);
        [Tooltip("Couleur des bandes, des étincelles de la mèche et du cercle au sol de l'objet")]
        public Color accentColor = new(1f, 0.78f, 0.15f);

        public int Bounces => Mathf.Clamp(Mathf.RoundToInt(bounceCount), 0, 6);
        /// <summary>Longueur, hauteur et durée du rebond n (chacun plus petit que le précédent)</summary>
        public (float distance, float height, float time) Bounce(int index) =>
            (bounceDistance * Mathf.Pow(0.45f, index), bounceHeight * Mathf.Pow(0.4f, index), bounceTime * Mathf.Pow(0.65f, index));

        public float BouncesDistance { get { float d = 0f; for (int i = 0; i < Bounces; i++) d += Bounce(i).distance; return d; } }
        public float BouncesTime { get { float t = 0f; for (int i = 0; i < Bounces; i++) t += Bounce(i).time; return t; } }
        /// <summary>Du lancer à l'explosion</summary>
        public float TotalTime => flightTime + BouncesTime + fuseTime;
    }

    /// <summary>
    /// Batte de baseball : X = un seul coup, tout de suite, dans un arc devant le joueur. Ce qui est touché part tout droit
    /// là où regarde le joueur, sans courbe : palet (tir qui met KO, ultra sous chocolat ; il garde sa vitesse s'il arrivait
    /// plus vite), conserve renvoyée, pétard en flèche qui explose au premier contact, caddie envoyé, adversaire mis KO.
    /// La batte est consommée, touché ou raté.
    /// </summary>
    [Serializable]
    public class BatSettings
    {
        [Label("Tirage")] public ItemDrawSettings draw = new() { weight = 0.4f, power = 0.5f };
        [Tooltip("Distance au centre du joueur jusqu'où la batte touche")]
        [Tuning("Portée", 0.5f, 3f)] public float reach = 1.3f;
        [Tooltip("Ouverture de l'arc devant le joueur (degrés)")]
        [Tuning("Angle de l'arc (°)", 30f, 360f)] public float arcAngle = 160f;
        [Tooltip("Durée pendant laquelle le coup touche ce qui entre dans l'arc (fenêtre pour parer)")]
        [Tuning("Fenêtre du coup (s)", 0.02f, 0.5f)] public float activeTime = 0.15f;
        [Tooltip("Straff, comme pour le tir : palet devant mais un peu trop loin (jusqu'à portée + cette distance), ou à côté / derrière dans la zone de straff : petit dash vers lui avant le coup")]
        [Tuning("Straff : distance en plus", 0f, 2f)] public float lungeDistance = 0.6f;

        [Header("Palet")]
        [Tooltip("Vitesse du tir droit (au-dessus de 18 le palet met KO). Un palet qui arrive plus vite garde sa vitesse : parer un ultra renvoie un ultra")]
        [Tuning("Vitesse du palet", 10f, 90f)] public float puckSpeed = 35f;
        [Tooltip("Sous chocolat, le coup part à cette vitesse : au-delà de la vitesse d'un tir ultra (60), c'est un tir ultra")]
        [Tuning("Vitesse sous chocolat", 10f, 120f)] public float chocolatePuckSpeed = 65f;

        [Header("Objets")]
        [Tooltip("Vitesse d'un pétard frappé : il file au ras du sol et explose au premier contact (joueur, mur, caddie)")]
        [Tuning("Vitesse du pétard", 3f, 30f)] public float firecrackerSpeed = 14f;
        [Tooltip("Un pétard frappé explose au plus tard après ce temps (sa mèche)")]
        [Tuning("Mèche du pétard frappé (s)", 0.2f, 3f)] public float firecrackerFuse = 1f;
        [Tooltip("Vitesse d'un caddie frappé (× la puissance du chocolat), comme envoyé par son pilote")]
        [Tuning("Vitesse du caddie", 2f, 20f)] public float cartSpeed = 10.5f;

        [Header("Adversaire touché")]
        [Tuning("KO (s)", 0f, 5f)] public float koTime = 1f;
        [Tooltip("Vitesse à laquelle l'adversaire touché est repoussé")]
        [Tuning("Recul", 0f, 20f)] public float knockbackSpeed = 9f;
        [Tuning("Durée du recul (s)", 0f, 1f)] public float knockbackTime = 0.25f;

        public Color color = new(0.62f, 0.4f, 0.2f);
        [Tooltip("Couleur de la poignée (ruban), du cercle au sol et de l'arc du coup")]
        public Color accentColor = new(0.95f, 0.95f, 0.92f);
    }

    /// <summary>
    /// Palet leurre : X pose un palet en carton devant le joueur. Il se comporte comme le vrai (on le tire, il rebondit,
    /// il courbe) mais en low poly ; il ne marque pas, ne met pas KO, et se casse au bout de quelques coups de queue.
    /// </summary>
    [Serializable]
    public class DecoySettings
    {
        [Label("Tirage")] public ItemDrawSettings draw = new() { weight = 0.6f, power = 0.6f };
        [Tooltip("Nombre de coups de queue (tirs, dash-tirs) avant qu'il se casse ; il tremble à chaque coup")]
        [Tuning("Coups avant de casser", 1f, 6f)] public float hitsToBreak = 3f;
        [Tooltip("Distance devant le joueur où il est posé")]
        [Tuning("Distance de pose", 0.2f, 2f)] public float spawnDistance = 0.6f;
        [Tooltip("Vitesse de départ (× vitesse minimale du palet) : il part tout droit devant le joueur")]
        [Tuning("Vitesse de départ (× min)", 0f, 3f)] public float launchSpeedFactor = 1f;
        [Tooltip("Sécurité : disparaît au bout de ce temps s'il n'a pas été cassé (0 = jamais)")]
        [Tuning("Durée de vie max (s)", 0f, 60f)] public float maxLifetime = 20f;
        [Tooltip("Couleur de l'objet au sol et de son cercle")]
        public Color color = new(0.6f, 0.35f, 0.95f);
    }

    /// <summary>
    /// Caddie : une monture. X le sort et on le pilote ; X le lâche, tir ou dash l'envoie. N'importe qui peut monter sur un caddie
    /// libre (X près de la poignée) ou le frapper (tir, dash). Envoyé, il enferme le premier adversaire touché et continue avec lui.
    /// Il casse au bout de 3 coups de raton ou 3 coups de palet (un tir ultra le casse d'un coup).
    /// </summary>
    [Serializable]
    public class CartSettings
    {
        [Label("Tirage")] public ItemDrawSettings draw = new() { weight = 0.6f, power = 0.2f };
        [Tooltip("Au-delà, les plus vieux caddies du terrain cassent quand un nouveau sort")]
        [Tuning("Caddies max sur le terrain", 1f, 8f)] public float maxCarts = 3f;

        [Header("Monture (piloter)")]
        [Tooltip("Distance à la poignée (barre rouge) pour pouvoir monter dessus avec X")]
        [Tuning("Portée pour monter", 0.2f, 1.5f)] public float mountReach = 0.6f;
        [Tooltip("On ne monte pas sur un caddie qui roule plus vite que ça")]
        [Tuning("Vitesse max pour monter", 0f, 10f)] public float mountMaxSpeed = 2f;
        [Tooltip("Durée d'affichage des touches après être monté (s)")]
        [Tuning("Aide des touches (s)", 0f, 10f)] public float hintTime = 4f;

        [Header("Conduite (joueur qui pousse)")]
        [Tooltip("Vitesse de déplacement en le poussant (× vitesse normale)")]
        [Tuning("Vitesse en poussant (×)", 0.3f, 1.5f)] public float pushSpeedFactor = 1f;
        [Tooltip("Vitesse de virage max en poussant (degrés par seconde)")]
        [Tuning("Virage max (°/s)", 30f, 720f)] public float turnRate = 400f;
        [Tooltip("Le joueur pilote le caddie : en virage il tourne autour d'un point devant lui (0 = sur lui-même, 0.75 = centre du caddie, qui pivote alors sur place)")]
        [Tuning("Pivot du virage (devant le joueur)", 0f, 1.5f)] public float pivotDistance = 0.3f;
        [Tooltip("Mise en vitesse (m/s²), modulée par les poussées de pied")]
        [Tuning("Accélération", 0.5f, 30f)] public float acceleration = 22f;
        [Tooltip("Perte de vitesse quand on ne pousse plus (m/s²) : petit = on glisse longtemps")]
        [Tuning("Glisse (freinage)", 0f, 15f)] public float deceleration = 10f;
        [Tooltip("Freinage quand on tire le stick vers l'arrière")]
        [Tuning("Freinage volontaire", 0f, 30f)] public float braking = 18f;
        [Tooltip("Le raccoon pousse le sol avec son pied : une poussée toutes les N secondes")]
        [Tuning("Rythme des poussées de pied (s)", 0.15f, 1.5f)] public float kickPeriod = 0.45f;
        [Tooltip("Rapidité à laquelle la dérive sur le côté disparaît en virage (m/s²) : petit = ça dérape")]
        [Tuning("Adhérence latérale", 0f, 30f)] public float lateralGrip = 14f;
        [Tooltip("En virage, part de l'élan qui ne suit pas le caddie et part en dérapage (0 = sur des rails, 1 = savonnette)")]
        [Tuning("Dérapage en virage", 0f, 1f)] public float driftInTurns = 0.1f;

        [Header("Envoyer et frapper")]
        [Tooltip("Le pilote tire (ou dashe) : le caddie part droit devant à cette vitesse. Avec le freinage des roulettes, envoyé depuis ses cages il s'arrête vers le milieu du camp adverse")]
        [Tuning("Vitesse envoyé par le pilote", 2f, 25f)] public float launchSpeed = 10.5f;
        [Tooltip("Un tir dans le caddie (tap → charge max) l'envoie à cette vitesse, dans la direction où regarde le joueur")]
        [Tuning("Tir dedans : vitesse min", 0f, 20f)] public float kickSpeedMin = 6f;
        [Tuning("Tir dedans : vitesse max", 0f, 25f)] public float kickSpeedMax = 10f;
        [Tooltip("Un dash dans le caddie l'envoie à cette vitesse")]
        [Tuning("Dash dedans : vitesse", 0f, 20f)] public float dashKickSpeed = 8f;
        [Tooltip("Distance (au bord du caddie) à laquelle un tir le touche")]
        [Tuning("Portée d'un tir dedans", 0.2f, 2f)] public float kickReach = 0.9f;
        [Tooltip("Rotation donnée par un coup excentré (le caddie garde son orientation, il tourne un peu selon où on le frappe)")]
        [Tuning("Rotation d'un coup", 0f, 400f)] public float kickSpin = 90f;

        [Header("Prison")]
        [Tooltip("Envoyé au moins à cette vitesse, il enferme le premier adversaire touché et continue sa route avec lui")]
        [Tuning("Vitesse pour enfermer", 0.5f, 15f)] public float trapMinSpeed = 3f;
        [Tooltip("Vitesse gardée quand il ramasse quelqu'un")]
        [Tuning("Élan gardé en enfermant (×)", 0.2f, 1f)] public float trapSlowFactor = 0.95f;
        [Tooltip("Temps enfermé dans le caddie (sans marteler)")]
        [Tuning("Prison (s)", 0.5f, 6f)] public float trapTime = 2f;
        [Tooltip("Temps gagné à chaque bouton pressé par le prisonnier")]
        [Tuning("Marteler : gain par appui (s)", 0f, 0.5f)] public float mashReduce = 0.12f;
        [Tooltip("Le caddie tape un mur au moins à cette vitesse avec quelqu'un dedans : il est éjecté (comme par la conserve)")]
        [Tuning("Mur : éjecte le prisonnier dès (m/s)", 0f, 10f)] public float crashEjectSpeed = 1.5f;

        [Header("Usure")]
        [Tooltip("Coups de raton (tir, dash, envoi par le pilote) avant qu'il casse")]
        [Tuning("Coups de raton avant de casser", 1f, 10f)] public float hitsToBreak = 3f;
        [Tooltip("Un palet plus lent que ça ne l'abîme pas (pinch, palet qui traîne contre lui)")]
        [Tuning("Palet : vitesse pour l'abîmer", 0f, 60f)] public float puckHitMinSpeed = 15f;
        [Tooltip("Coups de palet avant qu'il casse (un tir ultra le casse d'un coup)")]
        [Tuning("Coups de palet avant de casser", 1f, 10f)] public float puckHitsToBreak = 3f;

        [Header("Roulettes")]
        [Tooltip("Part de la vitesse du palet transmise au caddie quand il le percute")]
        [Tuning("Élan donné par le palet", 0f, 1f)] public float puckImpulse = 0.25f;
        [Tooltip("Vitesse max que le palet peut donner au caddie")]
        [Tuning("Vitesse max donnée par le palet", 0.5f, 20f)] public float maxRollSpeed = 6f;
        [Tooltip("Rotation donnée par un palet excentré")]
        [Tuning("Rotation donnée par le palet", 0f, 400f)] public float spinFactor = 120f;
        [Tooltip("Ralentissement du caddie qui roule tout seul (m/s²) : la résistance des roulettes")]
        [Tuning("Freinage des roulettes", 0.2f, 20f)] public float rollDeceleration = 5.2f;
        [Tooltip("Vitesse gardée quand il tape un mur (petit = il s'arrête contre)")]
        [Tuning("Rebond sur les murs (×)", 0f, 1f)] public float wallBounce = 0.2f;
        [Tooltip("Un joueur qui marche dedans le pousse (part de sa vitesse)")]
        [Tuning("Poussé par les joueurs", 0f, 1.5f)] public float playerPush = 0.6f;
        [Tooltip("Vitesse gardée par le palet après avoir rebondi sur le caddie")]
        [Tuning("Palet ralenti (×)", 0.3f, 1f)] public float puckSlowFactor = 0.8f;
        [Tooltip("Un tir ultra casse le caddie et rebondit dessus, plus amorti qu'un mur")]
        [Tuning("Tir ultra amorti (×)", 0.2f, 1f)] public float ultraPuckSlowFactor = 0.7f;

        [Header("Éjection par une conserve")]
        [Tuning("Éjection : distance", 0f, 12f)] public float ejectDistance = 5f;
        [Tuning("Éjection : hauteur", 0f, 5f)] public float ejectHeight = 1.6f;
        [Tuning("Éjection : durée (s)", 0.1f, 2f)] public float ejectTime = 0.6f;

        [Header("Taille et couleurs")]
        [Tuning("Largeur", 0.3f, 1.5f)] public float width = 0.6f;
        [Tuning("Longueur", 0.3f, 2f)] public float length = 0.9f;
        [Tuning("Hauteur", 0.2f, 1.5f)] public float height = 0.55f;
        public Color color = new(0.75f, 0.78f, 0.82f);
        [Tooltip("Couleur de la poignée et du cercle au sol de l'objet")]
        public Color handleColor = new(0.9f, 0.2f, 0.25f);
        [Tooltip("Flèche au-dessus de la poignée quand on peut monter")]
        public Color mountArrowColor = new(1f, 0.85f, 0.2f);
    }

    /// <summary>
    /// Config des objets (bouton X) : apparition, ramassage et réglages de chaque objet.
    /// Chargée depuis Resources (« Objets »), modifiable en jeu (F5) et sauvegardée en JSON comme la physique et la caméra.
    /// </summary>
    [CreateAssetMenu(fileName = "Objets", menuName = "Raccoon Strikers/Réglages des objets")]
    public class ItemsConfig : ScriptableObject
    {
        public const string ResourceName = "Objets";

        [Header("Apparition")]
        [Tooltip("Les objets apparaissent pendant les matchs")]
        [Label("Objets activés")] public bool itemsEnabled = true;
        [Tooltip("Temps cumulé que le palet doit passer dans le camp adverse pour qu'un objet apparaisse dans le sien")]
        [Tuning("Temps pour remplir la jauge (s)", 1f, 40f)] public float gaugeFillTime = 5f;
        [Tooltip("Un objet n'apparaît qu'après ce temps sans action marquante (but, KO, objet utilisé) : il relance une partie qui tourne en rond")]
        [Tuning("Calme avant apparition (s)", 0f, 30f)] public float calmBeforeSpawn = 2.5f;
        [Tooltip("Délai minimum entre deux apparitions, toutes équipes confondues")]
        [Tuning("Délai entre deux objets (s)", 0f, 40f)] public float minTimeBetweenSpawns = 4.5f;
        [Tooltip("Objets au sol en même temps par équipe : tant qu'il est atteint, la jauge reste pleine")]
        [Tuning("Objets au sol max par équipe", 1f, 3f)] public float maxItemsPerTeam = 1f;
        [Tooltip("Distance minimale entre l'objet et le point d'apparition des joueurs de l'équipe")]
        [Tuning("Distance min au point d'apparition", 0f, 3f)] public float spawnMinDistance = 0.8f;
        [Tooltip("Distance maximale entre l'objet et le point d'apparition des joueurs de l'équipe")]
        [Tuning("Distance max au point d'apparition", 1f, 6f)] public float spawnMaxDistance = 3.5f;
        [Tooltip("Les emplacements les plus loin du palet sont préférés")]
        [Tuning("Distance min au palet", 0f, 5f)] public float minDistanceToPuck = 2f;
        [Tooltip("Rattrapage : à l'écart max, le poids de l'objet le plus fort est multiplié par ce nombre pour l'équipe menée et celui du plus faible divisé par ce nombre (1 = pas de rattrapage)")]
        [Tuning("Force du rattrapage (×)", 1f, 10f)] public float catchUpStrength = 4f;
        [Tooltip("Écart de buts avec la meilleure équipe adverse à partir duquel le rattrapage est au maximum")]
        [Tuning("Écart pour le rattrapage max (buts)", 1f, 5f)] public float catchUpGoals = 2f;
        [Tooltip("L'équipe qui mène tire plus souvent les objets faibles (comme l'équipe menée tire les forts)")]
        [Label("Le meneur tire des objets faibles")] public bool catchUpLeader = true;

        [Header("Ramassage")]
        [Tooltip("Distance au centre de l'objet à partir de laquelle un joueur le ramasse en passant dessus")]
        [Tuning("Rayon de ramassage", 0.2f, 1.5f)] public float pickupRadius = 0.5f;

        [Header("Visuel au sol")]
        [Tooltip("Taille de l'objet au sol et au-dessus de la tête")]
        [Tuning("Échelle", 0.3f, 3f)] public float visualScale = 1f;
        [Tuning("Rayon du cercle au sol", 0.1f, 1.5f)] public float ringRadius = 0.42f;

        [Header("Boisson énergisante")]
        public EnergyDrinkSettings energyDrink = new();

        [Header("Barre de chocolat")]
        public ChocolateSettings chocolate = new();

        [Header("Lance-conserve")]
        public CanThrowerSettings canThrower = new();

        [Header("Pétard")]
        public FirecrackerSettings firecracker = new();

        [Header("Palet leurre")]
        public DecoySettings decoy = new();

        [Header("Caddie")]
        public CartSettings cart = new();

        [Header("Batte de baseball")]
        public BatSettings bat = new();

        /// <summary>Réglages de tirage d'un objet</summary>
        public ItemDrawSettings DrawSettings(ItemKind kind) => kind switch
        {
            ItemKind.EnergyDrink => energyDrink.draw,
            ItemKind.Chocolate => chocolate.draw,
            ItemKind.CanThrower => canThrower.draw,
            ItemKind.Firecracker => firecracker.draw,
            ItemKind.Decoy => decoy.draw,
            ItemKind.Cart => cart.draw,
            ItemKind.Bat => bat.draw,
            _ => null,
        };

        /// <summary>Couleur d'un objet (modèle, cercle, effets)</summary>
        public Color ColorOf(ItemKind kind) => kind switch
        {
            ItemKind.EnergyDrink => energyDrink.color,
            ItemKind.Chocolate => chocolate.color,
            ItemKind.CanThrower => canThrower.color,
            ItemKind.Firecracker => firecracker.color,
            ItemKind.Decoy => decoy.color,
            ItemKind.Cart => cart.color,
            ItemKind.Bat => bat.color,
            _ => Color.white,
        };

        /// <summary>Couleur du cercle au sol (le chocolat se verrait mal sur le sol : son papier doré)</summary>
        public Color RingColorOf(ItemKind kind) => kind switch
        {
            ItemKind.Chocolate => chocolate.wrapperColor,
            ItemKind.CanThrower => canThrower.labelColor,
            ItemKind.Firecracker => firecracker.accentColor,
            ItemKind.Cart => cart.handleColor,
            ItemKind.Bat => bat.accentColor,
            _ => ColorOf(kind),
        };

        public static string DisplayName(ItemKind kind) => kind switch
        {
            ItemKind.EnergyDrink => "Boisson énergisante",
            ItemKind.Chocolate => "Barre de chocolat",
            ItemKind.CanThrower => "Lance-conserve",
            ItemKind.Firecracker => "Pétard",
            ItemKind.Decoy => "Palet leurre",
            ItemKind.Cart => "Caddie",
            ItemKind.Bat => "Batte de baseball",
            _ => "Aucun",
        };

        /// <summary>Config par défaut (valeurs du code), si l'asset n'existe pas encore</summary>
        public static ItemsConfig CreateDefault()
        {
            var config = CreateInstance<ItemsConfig>();
            config.name = ResourceName;
            return config;
        }
    }
}

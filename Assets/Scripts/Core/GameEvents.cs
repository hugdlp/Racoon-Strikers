using System;
using Assets.Scripts.Items;
using Assets.Scripts.Match;
using Assets.Scripts.Player;
using Assets.Scripts.Puck;
using UnityEngine;

namespace Assets.Scripts.Core
{
    public enum PuckHitKind { Shoot, DashShoot, Pinch, Stop }

    public struct PuckHitInfo
    {
        public PuckController Puck;
        /// <summary>Joueur à l'origine du contact (peut être null)</summary>
        public PlayerController Player;
        public PuckHitKind Kind;
        public Vector3 Point;
        public Vector3 Direction;
        public float Speed;
        /// <summary>Intensité normalisée 0..1 (charge du tir, vitesse transmise...)</summary>
        public float Intensity;
    }

    public struct PuckBounceInfo
    {
        public PuckController Puck;
        public Collider Other;
        public Vector3 Point;
        public Vector3 Normal;
        public float Speed;
        /// <summary>Intensité normalisée 0..1 d'après la vitesse d'impact</summary>
        public float Intensity;
    }

    /// <summary>Joueur sonné : tir reçu (Attacker = le tireur, ou null) ou tacle en dash / glissade (Attacker = le tacleur)</summary>
    public struct PlayerHitInfo
    {
        public PlayerController Player;
        public PlayerController Attacker;
        /// <summary>Direction du recul</summary>
        public Vector3 Direction;
    }

    public struct GoalInfo
    {
        public PuckController Puck;
        /// <summary>Équipe qui marque le point (null si but contre son camp sans bénéficiaire)</summary>
        public TeamState ScoringTeam;
        public TeamState ConcedingTeam;
        /// <summary>Dernier joueur à avoir frappé le palet (peut être null)</summary>
        public PlayerController Scorer;
        public Collider Goal;
        public Vector3 Point;
    }

    /// <summary>
    /// Événements de gameplay auxquels la juiciness (FX, caméra, sons, Feel...) s'abonne.
    /// Le gameplay lève les événements, il ne connaît pas les effets.
    /// </summary>
    public static class GameEvents
    {
        public static event Action<PuckHitInfo> PuckHit;
        public static event Action<PuckBounceInfo> PuckBounced;
        public static event Action<PlayerController> PlayerDashed;
        public static event Action<PlayerController> PlayerKnockedOut;
        public static event Action<PlayerHitInfo> PlayerHit;
        public static event Action<GoalInfo> GoalScored;
        /// <summary>Fin de match. Équipe gagnante, null en cas d'égalité</summary>
        public static event Action<TeamState> MatchEnded;

        /// <summary>Un objet apparaît au sol (objet, position)</summary>
        public static event Action<ItemKind, Vector3> ItemSpawned;
        /// <summary>Un joueur ramasse un objet</summary>
        public static event Action<PlayerController, ItemKind> ItemPickedUp;
        /// <summary>Un joueur utilise son objet (bouton X)</summary>
        public static event Action<PlayerController, ItemKind> ItemUsed;

        /// <summary>Un objet lancé touche un joueur (lanceur, joueur touché, objet)</summary>
        public static event Action<PlayerController, PlayerController, ItemKind> ItemHit;

        public static void RaiseItemHit(PlayerController thrower, PlayerController target, ItemKind kind) => ItemHit?.Invoke(thrower, target, kind);

        /// <summary>Un objet posé disparaît (caddie) : objet, position</summary>
        public static event Action<ItemKind, Vector3> ItemDespawned;

        public static void RaiseItemDespawned(ItemKind kind, Vector3 position) => ItemDespawned?.Invoke(kind, position);

        /// <summary>Tir ultra (palet relancé à pleine vitesse) : palet, tireur</summary>
        public static event Action<PuckController, PlayerController> UltraShot;
        /// <summary>Un tir ultra éjecte un joueur : palet, joueur éjecté</summary>
        public static event Action<PuckController, PlayerController> UltraHit;

        public static void RaiseUltraShot(PuckController puck, PlayerController shooter) => UltraShot?.Invoke(puck, shooter);
        public static void RaiseUltraHit(PuckController puck, PlayerController victim) => UltraHit?.Invoke(puck, victim);

        /// <summary>Un objet lancé touche le sol / rebondit (pétard) : objet, position au sol</summary>
        public static event Action<ItemKind, Vector3> ItemBounced;

        public static void RaiseItemBounced(ItemKind kind, Vector3 position) => ItemBounced?.Invoke(kind, position);

        /// <summary>Un palet leurre disparaît (touché, but, fin de vie) : position</summary>
        public static event Action<Vector3> DecoyVanished;

        public static void RaiseDecoyVanished(Vector3 position) => DecoyVanished?.Invoke(position);

        /// <summary>Un joueur est éjecté (conserve, pétard) ; vrai s'il va sortir du jeu</summary>
        public static event Action<PlayerController, bool> PlayerEjected;
        /// <summary>Un joueur éjecté disparaît (sort du jeu)</summary>
        public static event Action<PlayerController> PlayerVanished;
        /// <summary>Un joueur éjecté revient en jeu à son point d'apparition</summary>
        public static event Action<PlayerController> PlayerRespawned;

        public static void RaisePlayerEjected(PlayerController player, bool leavesPlay) => PlayerEjected?.Invoke(player, leavesPlay);
        public static void RaisePlayerVanished(PlayerController player) => PlayerVanished?.Invoke(player);
        public static void RaisePlayerRespawned(PlayerController player) => PlayerRespawned?.Invoke(player);

        /// <summary>Un objet lancé s'écrase sur un mur (conserve) : objet, point d'impact</summary>
        public static event Action<ItemKind, Vector3> ItemWallHit;
        /// <summary>Un objet est sur le point d'exploser (pétard, mèche finie) : l'explosion suit dès que le temps repart (hitstop)</summary>
        public static event Action<ItemKind, Vector3> ItemExploding;

        public static void RaiseItemWallHit(ItemKind kind, Vector3 point) => ItemWallHit?.Invoke(kind, point);
        public static void RaiseItemExploding(ItemKind kind, Vector3 position) => ItemExploding?.Invoke(kind, position);

        /// <summary>Un objet explose (pétard) : objet, position, rayon</summary>
        public static event Action<ItemKind, Vector3, float> ItemExploded;

        public static void RaiseItemExploded(ItemKind kind, Vector3 position, float radius) => ItemExploded?.Invoke(kind, position, radius);

        /// <summary>L'effet d'un objet se termine (fin de la boisson : à brancher sur un son)</summary>
        public static event Action<PlayerController, ItemKind> ItemEffectEnded;

        public static void RaiseItemEffectEnded(PlayerController player, ItemKind kind) => ItemEffectEnded?.Invoke(player, kind);
        public static void RaiseItemSpawned(ItemKind kind, Vector3 position) => ItemSpawned?.Invoke(kind, position);
        public static void RaiseItemPickedUp(PlayerController player, ItemKind kind) => ItemPickedUp?.Invoke(player, kind);
        public static void RaiseItemUsed(PlayerController player, ItemKind kind) => ItemUsed?.Invoke(player, kind);

        public static void RaisePuckHit(PuckHitInfo info) => PuckHit?.Invoke(info);
        public static void RaisePuckBounced(PuckBounceInfo info) => PuckBounced?.Invoke(info);
        public static void RaisePlayerDashed(PlayerController player) => PlayerDashed?.Invoke(player);

        /// <summary>
        /// Coup de batte qui touche quelque chose (une fois par coup, au premier contact) : pour le hitstop et le « bonk ».
        /// Un coup dans le vide ne lève rien (ItemUsed suffit).
        /// </summary>
        public static event Action<PlayerController, Vector3> BatHit;
        public static void RaiseBatHit(PlayerController batter, Vector3 point) => BatHit?.Invoke(batter, point);

        /// <summary>Un joueur donne un coup de queue (tir relâché), palet ou pas. Puissance de 0 (tap) à 1 (charge max), sans le bonus du chocolat</summary>
        public static event Action<PlayerController, float> PlayerSwung;
        public static void RaisePlayerSwung(PlayerController player, float power01) => PlayerSwung?.Invoke(player, power01);
        public static void RaisePlayerKnockedOut(PlayerController player) => PlayerKnockedOut?.Invoke(player);
        public static void RaisePlayerHit(PlayerHitInfo info) => PlayerHit?.Invoke(info);
        public static void RaiseGoalScored(GoalInfo info) => GoalScored?.Invoke(info);
        public static void RaiseMatchEnded(TeamState winner) => MatchEnded?.Invoke(winner);

        // Nettoie les abonnements si le "domain reload" est désactivé dans les options de Play Mode
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            PuckHit = null;
            PuckBounced = null;
            PlayerDashed = null;
            PlayerSwung = null;
            BatHit = null;
            PlayerKnockedOut = null;
            PlayerHit = null;
            GoalScored = null;
            MatchEnded = null;
            ItemSpawned = null;
            ItemPickedUp = null;
            ItemUsed = null;
            ItemEffectEnded = null;
            ItemHit = null;
            ItemExploded = null;
            ItemWallHit = null;
            PlayerEjected = null;
            DecoyVanished = null;
            ItemBounced = null;
            UltraShot = null;
            ItemDespawned = null;
            UltraHit = null;
            PlayerVanished = null;
            PlayerRespawned = null;
            ItemExploding = null;
        }
    }
}

using System;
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
        public static event Action<GoalInfo> GoalScored;
        /// <summary>Fin de match. Équipe gagnante, null en cas d'égalité</summary>
        public static event Action<TeamState> MatchEnded;

        public static void RaisePuckHit(PuckHitInfo info) => PuckHit?.Invoke(info);
        public static void RaisePuckBounced(PuckBounceInfo info) => PuckBounced?.Invoke(info);
        public static void RaisePlayerDashed(PlayerController player) => PlayerDashed?.Invoke(player);
        public static void RaisePlayerKnockedOut(PlayerController player) => PlayerKnockedOut?.Invoke(player);
        public static void RaiseGoalScored(GoalInfo info) => GoalScored?.Invoke(info);
        public static void RaiseMatchEnded(TeamState winner) => MatchEnded?.Invoke(winner);

        // Nettoie les abonnements si le "domain reload" est désactivé dans les options de Play Mode
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            PuckHit = null;
            PuckBounced = null;
            PlayerDashed = null;
            PlayerKnockedOut = null;
            GoalScored = null;
            MatchEnded = null;
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Assets.Scripts.Match
{
    /// <summary>Un emplacement d'équipe dans une arène : son but et ses points d'apparition</summary>
    [Serializable]
    public class ArenaGoal
    {
        [Tooltip("Collider trigger (GoalTriggerNotifier) du but défendu par cette équipe")]
        public Collider goal;
        [Tooltip("Points d'apparition des joueurs de l'équipe. Vide = placés automatiquement devant le but")]
        public List<Transform> spawnPoints = new();
    }

    /// <summary>
    /// Arène jouable, sur la racine d'un prefab de map : buts et points d'apparition par équipe, point d'engagement,
    /// limites pour la caméra. Le prefab contient aussi son MatchController (le mode, donc le nombre de joueurs et de bots)
    /// et son palet : la scène de jeu n'a qu'à l'instancier (liste de l'ArenaLoader).
    /// </summary>
    public class ArenaDefinition : MonoBehaviour
    {
        public string displayName;
        [Tooltip("Image de la map dans le menu (refaite par Raccoon Strikers > Interface > Photographier les maps)")]
        public Texture2D preview;

        [Tooltip("Un emplacement par équipe, dans l'ordre des équipes du mode de jeu")]
        public List<ArenaGoal> goals = new();

        [Tooltip("Point d'engagement du palet (objet vide au centre). Vide = position de l'arène")]
        public Transform puckSpawn;

        [Header("Placement auto (équipes sans points d'apparition)")]
        [Tooltip("Distance entre le but et les joueurs")]
        public float autoSpawnDistance = 4f;
        [Tooltip("Écart latéral entre coéquipiers")]
        public float autoSpawnSpacing = 1.5f;

        [Header("Caméra")]
        [Tooltip("Zone (XZ, centrée sur l'arène) que l'image ne doit pas dépasser. 0 = réglage de la caméra")]
        public Vector2 cameraBoundsSize;

        private bool _puckSpawnCached;
        private Vector3 _cachedPuckSpawn;

        /// <summary>Nom affiché (menus, listes)</summary>
        public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? name : displayName;

        /// <summary>Ni but ni point d'engagement : composant pas encore rempli, ce n'est pas une arène jouable</summary>
        public bool IsEmpty => goals.Count == 0 && puckSpawn == null;

        /// <summary>Point d'engagement (figé par <see cref="CachePuckSpawn"/> au début du match)</summary>
        public Vector3 PuckSpawnPosition => _puckSpawnCached ? _cachedPuckSpawn : puckSpawn != null ? puckSpawn.position : transform.position;

        /// <summary>
        /// Mémorise le point d'engagement : un Transform qui bouge pendant le match (le palet lui-même, par exemple)
        /// ne doit pas déplacer l'engagement ni les points d'apparition calculés depuis le centre.
        /// </summary>
        public void CachePuckSpawn()
        {
            _puckSpawnCached = false;
            _cachedPuckSpawn = PuckSpawnPosition;
            _puckSpawnCached = true;
        }

        public ArenaGoal GetGoal(int teamIndex) => teamIndex >= 0 && teamIndex < goals.Count ? goals[teamIndex] : null;

        /// <summary>Position et orientation de mise en jeu du n-ième joueur d'une équipe</summary>
        public (Vector3 position, Vector3 facing) GetSpawn(int teamIndex, int indexInTeam, int teamSize, float height)
        {
            var slot = GetGoal(teamIndex);
            Vector3 center = PuckSpawnPosition;

            if (slot != null && indexInTeam < slot.spawnPoints.Count && slot.spawnPoints[indexInTeam] != null)
            {
                var point = slot.spawnPoints[indexInTeam];
                var pos = point.position;
                pos.y = height;
                var facing = Flat(center - pos);
                return (pos, facing == Vector3.zero ? point.right : facing);
            }

            if (slot == null || slot.goal == null)
            {
                // Pas de but connu : on répartit en cercle autour du centre
                float angle = teamIndex * 137.5f + indexInTeam * 25f;
                var dir = Quaternion.Euler(0, angle, 0) * Vector3.right;
                var fallback = center + dir * autoSpawnDistance;
                fallback.y = height;
                return (fallback, -dir);
            }

            Vector3 goalPos = slot.goal.bounds.center;
            Vector3 toCenter = Flat(center - goalPos);
            if (toCenter == Vector3.zero) toCenter = Vector3.right;

            Vector3 lateral = Vector3.Cross(Vector3.up, toCenter);
            float offset = (indexInTeam - (teamSize - 1) * 0.5f) * autoSpawnSpacing;
            Vector3 spawn = goalPos + toCenter * autoSpawnDistance + lateral * offset;
            spawn.y = height;
            return (spawn, toCenter);
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0;
            return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.zero;
        }

        private void OnDrawGizmos()
        {
            for (int i = 0; i < goals.Count; i++)
            {
                var goal = goals[i];
                if (goal.goal == null) continue;
                Gizmos.color = Color.HSVToRGB(i / Mathf.Max(1f, goals.Count), 0.8f, 1f);
                Vector3 goalCenter = goal.goal.bounds.center;
                foreach (var spawn in goal.spawnPoints)
                {
                    if (spawn == null) continue;
                    Gizmos.DrawWireSphere(spawn.position, 0.3f);
                    Gizmos.DrawLine(spawn.position, goalCenter);
                }
            }

            Gizmos.color = Color.white;
            Gizmos.DrawWireSphere(puckSpawn != null ? puckSpawn.position : transform.position, 0.4f);

            if (cameraBoundsSize.x > 0 && cameraBoundsSize.y > 0)
            {
                Gizmos.color = Color.cyan;
                Gizmos.DrawWireCube(transform.position, new Vector3(cameraBoundsSize.x, 0.1f, cameraBoundsSize.y));
            }
        }
    }
}

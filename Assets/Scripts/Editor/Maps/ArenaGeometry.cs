using System;
using UnityEngine;

namespace Assets.Scripts.EditorTools
{
    /// <summary>Paramètres d'une arène générée (unités monde, joueur ≈ 0.3 de large)</summary>
    [Serializable]
    public class ArenaSettings
    {
        public string name = "Arene_1v1";
        [Range(2, 6)] public int teams = 2;
        [Range(1, 3)] public int playersPerTeam = 1;

        [Tooltip("Distance du centre à la face intérieure des murs de but")]
        public float goalDistance = 8.3f;
        [Tooltip("Distance du centre à la face intérieure des murs entre les buts (côtés / coins coupés)")]
        public float sideDistance = 5.5f;
        [Tooltip("Rotation de toute l'arène (degrés)")]
        public float rotation;

        public float goalWidth = 3.3f;
        public float wallThickness = 1f;
        public float wallHeight = 1f;
        [Tooltip("Fond et côtés derrière chaque but : le palet ne peut pas sortir par le but")]
        public bool goalPockets = true;

        [Tooltip("Ligne médiane (2 équipes) ou séparations entre les secteurs (3+) : chaque équipe reste dans sa zone")]
        public bool zoneDelimiters = true;
        public float delimiterThickness = 1.1f;
        [Tooltip("Zone interdite aux joueurs dans chaque but, sur la largeur du but, à partir de la face des murs (rien ne dépasse dans le terrain) : elle s'enfonce de 2 × cette valeur dans le but. 0 = pas de zone")]
        public float goalZoneDepth = 0.6f;

        [Tooltip("Distance entre le centre du but et les points d'apparition")]
        public float spawnDistance = 4f;
        [Tooltip("Écart entre coéquipiers sur la ligne d'apparition")]
        public float spawnSpacing = 1.5f;

        public ArenaSettings Clone() => (ArenaSettings)MemberwiseClone();

        /// <summary>Réglages de départ conseillés par format</summary>
        public static ArenaSettings Preset(int teams, int playersPerTeam)
        {
            var s = new ArenaSettings { teams = teams, playersPerTeam = playersPerTeam };
            string format = string.Join("v", System.Linq.Enumerable.Repeat(playersPerTeam.ToString(), teams));
            s.name = $"Arene_{format}";
            s.rotation = 180f; // l'équipe 0 à gauche, comme le 1v1 d'origine (son score est affiché à gauche)
            switch (teams)
            {
                case 2 when playersPerTeam == 1:
                    s.goalDistance = 8.3f; s.sideDistance = 5.5f; // le terrain 1v1 actuel
                    break;
                case 2:
                    s.goalDistance = 9.5f; s.sideDistance = 6.3f; // ~30 % de surface en plus pour 4 joueurs
                    s.spawnSpacing = 2f;
                    break;
                case 3:
                    s.goalDistance = 7.5f; s.sideDistance = 7.5f; // hexagone régulier
                    s.rotation = 90f; // un but en haut, deux en bas : plus large que haut, comme l'écran
                    break;
                case 4:
                    s.goalDistance = 8f; s.sideDistance = 8f; // octogone régulier
                    break;
                default:
                    s.goalDistance = 9f; s.sideDistance = 9f;
                    break;
            }
            return s;
        }
    }

    /// <summary>
    /// Géométrie d'une arène : polygone à 2N côtés qui alternent "côté de but" (pairs) et "côté de coin" (impairs),
    /// tous les angles égaux (180 - 180/N degrés) : rectangle à 2 équipes, hexagone à 3, octogone à 4.
    /// La symétrie par rotation garantit que chaque équipe a exactement la même zone.
    /// </summary>
    public sealed class ArenaGeometry
    {
        /// <summary>Profondeur du but (échelle X du prefab Goal) et recul derrière la ligne de but (comme le 1v1 d'origine)</summary>
        public const float GoalDepth = 1.1488f;
        public const float GoalSetbackRatio = 0.46f;

        public readonly ArenaSettings Settings;
        public readonly int SideCount;
        public readonly Vector3[] Normals;
        public readonly float[] Distances;
        public readonly Vector3[] Vertices;
        public string Error { get; private set; }

        public ArenaGeometry(ArenaSettings settings)
        {
            Settings = settings;
            int n = Mathf.Clamp(settings.teams, 2, 6);
            SideCount = 2 * n;
            Normals = new Vector3[SideCount];
            Distances = new float[SideCount];
            Vertices = new Vector3[SideCount];

            float step = 180f / n;
            for (int s = 0; s < SideCount; s++)
            {
                float angle = (settings.rotation + s * step) * Mathf.Deg2Rad;
                Normals[s] = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Distances[s] = IsGoalSide(s) ? settings.goalDistance : settings.sideDistance;
            }

            // Sommet s = intersection du côté s et du côté s+1
            for (int s = 0; s < SideCount; s++)
            {
                Vector3 a = Normals[s], b = Normals[(s + 1) % SideCount];
                float da = Distances[s], db = Distances[(s + 1) % SideCount];
                float det = a.x * b.z - b.x * a.z;
                Vertices[s] = new Vector3((da * b.z - db * a.z) / det, 0f, (a.x * db - b.x * da) / det);
            }

            Validate();
        }

        public int TeamCount => SideCount / 2;
        public static bool IsGoalSide(int side) => side % 2 == 0;
        public int Prev(int side) => (side - 1 + SideCount) % SideCount;
        public Vector3 Tangent(int side) => new(-Normals[side].z, 0f, Normals[side].x);
        public Vector3 SideMiddle(int side) => (Vertices[Prev(side)] + Vertices[side]) * 0.5f;
        public float SideLength(int side) => Vector3.Distance(Vertices[Prev(side)], Vertices[side]);
        public Vector3 GoalNormal(int team) => Normals[2 * team];

        /// <summary>Centre de la boîte du but de l'équipe (derrière la ligne, comme dans le 1v1 d'origine)</summary>
        public Vector3 GoalCenter(int team) => SideMiddle(2 * team) + GoalNormal(team) * (GoalSetbackRatio * Settings.wallThickness + GoalDepth * 0.5f);

        /// <summary>Profondeur de la poche du but, depuis la ligne de but jusqu'à la face intérieure du fond</summary>
        public float PocketDepth => GoalSetbackRatio * Settings.wallThickness + GoalDepth + 0.05f;

        public Vector3 SpawnPoint(int team, int index)
        {
            Vector3 n = GoalNormal(team);
            float offset = (index - (Settings.playersPerTeam - 1) * 0.5f) * Settings.spawnSpacing;
            return GoalCenter(team) - n * Settings.spawnDistance + Tangent(2 * team) * offset;
        }

        /// <summary>Demi-étendues (X, Z) de tout ce qui est construit : murs, poches de but</summary>
        public Vector2 HalfExtents()
        {
            float t = Settings.wallThickness;
            float maxX = 0f, maxZ = 0f;
            for (int s = 0; s < SideCount; s++)
            {
                // Polygone extérieur : murs + poches des buts
                Vector3 a = Normals[s], b = Normals[(s + 1) % SideCount];
                float da = Distances[s] + t + (IsGoalSide(s) && Settings.goalPockets ? PocketDepth : 0f);
                float db = Distances[(s + 1) % SideCount] + t + (IsGoalSide((s + 1) % SideCount) && Settings.goalPockets ? PocketDepth : 0f);
                float det = a.x * b.z - b.x * a.z;
                var v = new Vector3((da * b.z - db * a.z) / det, 0f, (a.x * db - b.x * da) / det);
                maxX = Mathf.Max(maxX, Mathf.Abs(v.x));
                maxZ = Mathf.Max(maxZ, Mathf.Abs(v.z));
            }
            return new Vector2(maxX, maxZ);
        }

        private void Validate()
        {
            var s = Settings;
            if (s.goalDistance <= 1f || s.sideDistance <= 1f) { Error = "Distances trop petites."; return; }

            for (int side = 0; side < SideCount; side++)
            {
                // Le côté doit aller dans le sens de sa tangente : sinon il est "avalé" par ses voisins
                Vector3 edge = Vertices[side] - Vertices[Prev(side)];
                if (Vector3.Dot(edge, Tangent(side)) <= 0.05f)
                {
                    Error = IsGoalSide(side)
                        ? "Les côtés de but disparaissent : augmente la distance aux côtés ou diminue la distance au but."
                        : "Les coins disparaissent : diminue la distance aux côtés ou augmente la distance au but.";
                    return;
                }
            }

            float goalSide = SideLength(0);
            if (goalSide < s.goalWidth + 0.6f)
            {
                Error = $"Le but ({s.goalWidth:0.#}) est trop large pour son côté ({goalSide:0.#}).";
                return;
            }
            if (s.spawnDistance >= s.goalDistance + GoalSetbackRatio * s.wallThickness + GoalDepth * 0.5f)
                Error = "Les points d'apparition dépassent le centre : diminue la distance d'apparition.";
        }
    }
}

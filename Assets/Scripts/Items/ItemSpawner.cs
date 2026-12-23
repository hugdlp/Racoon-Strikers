using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Core;
using Assets.Scripts.Match;
using Assets.Scripts.Player;
using Assets.Scripts.Puck;
using UnityEngine;

namespace Assets.Scripts.Items
{
    /// <summary>
    /// Apparition et ramassage des objets pendant un match (ajouté par le MatchController sur la racine de l'arène).
    /// Le temps que le palet passe dans le camp d'une équipe remplit la jauge des autres équipes ; jauge pleine =
    /// un objet tiré au sort apparaît dans le camp de l'équipe, loin du palet. On le ramasse en passant dessus.
    /// Camp d'une position = équipe dont le but est le plus proche.
    /// </summary>
    public class ItemSpawner : MonoBehaviour
    {
        private const int SpawnCandidates = 32;
        private const float RetryDelay = 0.5f;
        private const float ProbeHeight = 0.45f;
        private const float ProbeRadius = 0.28f;

        public static ItemSpawner Active { get; private set; }

        private MatchController _match;
        private ArenaDefinition _arena;
        private float[] _gauges = new float[0];
        private float _nextRetryTime;
        private float _lastNotableTime;
        private float _lastSpawnTime = float.NegativeInfinity;
        private bool _forceSpawn;
        private int _solidMask;
        private readonly List<ItemPickup> _pickups = new();

        public IReadOnlyList<ItemPickup> Pickups => _pickups;
        /// <summary>Temps depuis la dernière action marquante (but, KO, objet utilisé)</summary>
        public float CalmTime => Time.time - _lastNotableTime;

        public void Initialize(MatchController match, ArenaDefinition arena)
        {
            _match = match;
            _arena = arena;
        }

        void Awake()
        {
            // Murs, barrières des joueurs, décor : tout ce qui n'est ni joueur ni palet
            _solidMask = Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Player", "Puck", "Ignore Puck");
        }

        void OnEnable()
        {
            Active = this;
            _lastNotableTime = Time.time;
            GameEvents.GoalScored += OnGoal;
            GameEvents.PlayerKnockedOut += OnKnockedOut;
            GameEvents.ItemUsed += OnItemUsed;
        }

        void OnDisable()
        {
            if (Active == this) Active = null;
            GameEvents.GoalScored -= OnGoal;
            GameEvents.PlayerKnockedOut -= OnKnockedOut;
            GameEvents.ItemUsed -= OnItemUsed;
        }

        // Actions marquantes : la partie ne tourne pas en rond, pas besoin d'objet pour la relancer
        private void OnGoal(GoalInfo goal)
        {
            MarkNotable();
            // Nouvelle manche : les caddies et les palets en carton ne doivent pas gêner l'engagement
            foreach (var cart in CartObject.All.ToArray())
                if (cart != null) cart.Despawn();
            foreach (var decoy in CardboardPuck.All.ToArray())
                if (decoy != null) decoy.Vanish();
            // Une conserve ou un pétard lancé juste avant le but ne doit pas toucher les joueurs replacés
            CanProjectile.ClearAll();
            FirecrackerProjectile.ClearAll();
        }
        private void OnKnockedOut(PlayerController player) => MarkNotable();
        private void OnItemUsed(PlayerController player, ItemKind kind) => MarkNotable();
        private void MarkNotable() => _lastNotableTime = Time.time;

        /// <summary>Remplissage de la jauge d'une équipe (0..1)</summary>
        public float GaugeRatio(int teamIndex)
        {
            var config = ItemsTuningController.Config;
            return teamIndex >= 0 && teamIndex < _gauges.Length ? Mathf.Clamp01(_gauges[teamIndex] / Mathf.Max(0.01f, config.gaugeFillTime)) : 0f;
        }

        /// <summary>Nouveau match : plus d'objet au sol ni en main, jauges vides</summary>
        public void ResetForNewMatch()
        {
            foreach (var pickup in _pickups)
                if (pickup != null) Destroy(pickup.gameObject);
            _pickups.Clear();
            CardboardPuck.ClearAll();
            CartObject.ClearAll();
            // Projectiles en vol : un pétard exploserait sur les joueurs qu'on vient de replacer
            CanProjectile.ClearAll();
            FirecrackerProjectile.ClearAll();
            _gauges = new float[_match != null ? _match.Teams.Count : 0];
            _forceSpawn = false;
            _lastNotableTime = Time.time;
            _lastSpawnTime = float.NegativeInfinity;
            foreach (var player in PlayerController.All)
                if (player.Items != null) player.Items.ClearAll();
        }

        /// <summary>Test : remplit toutes les jauges (un objet apparaît dans chaque camp qui a de la place)</summary>
        public void FillAllGauges()
        {
            EnsureGauges();
            var config = ItemsTuningController.Config;
            for (int i = 0; i < _gauges.Length; i++) _gauges[i] = config.gaugeFillTime;
            _nextRetryTime = 0f;
            _forceSpawn = true;
        }

        /// <summary>Apparition normale des objets (coupée par défaut en mode test des objets)</summary>
        public bool NaturalSpawns { get; set; } = true;

        void Update()
        {
            if (_match == null) return;
            var config = ItemsTuningController.Config;
            _pickups.RemoveAll(p => p == null);
            EnsureGauges();

            // F6 (_forceSpawn) fait apparaître ses objets même quand l'apparition normale est coupée (N du mode test) ;
            // le mode test garde ses objets même si le menu les a désactivés
            if (config.itemsEnabled && (_match.ItemsEnabled || _match.IsItemTest) && (NaturalSpawns || _forceSpawn) && _match.Phase == MatchPhase.Playing) FillGauges(config);
            CollectPickups(config);
        }

        private void EnsureGauges()
        {
            if (_match != null && _gauges.Length != _match.Teams.Count) _gauges = new float[_match.Teams.Count];
        }

        #region Jauges et apparition
        private void FillGauges(ItemsConfig config)
        {
            var puck = PuckController.Main;
            if (puck == null || puck.Rb.isKinematic) return;

            var owner = ZoneOwner(puck.transform.position);
            int max = Mathf.Max(1, Mathf.RoundToInt(config.maxItemsPerTeam));
            // Les jauges se remplissent toujours, mais un objet n'apparaît que si la partie tourne en rond depuis un moment
            bool canSpawn = _forceSpawn || (CalmTime >= config.calmBeforeSpawn && Time.time - _lastSpawnTime >= config.minTimeBetweenSpawns);
            var teams = _match.Teams;
            for (int i = 0; i < teams.Count; i++)
            {
                if (teams[i] != owner && owner != null) _gauges[i] = Mathf.Min(_gauges[i] + Time.deltaTime, config.gaugeFillTime);
                if (!canSpawn || _gauges[i] < config.gaugeFillTime || CountOnGround(i) >= max || Time.time < _nextRetryTime) continue;

                if (TrySpawn(teams[i], puck, config))
                {
                    _gauges[i] = 0f;
                    _lastSpawnTime = Time.time;
                    canSpawn = _forceSpawn || config.minTimeBetweenSpawns <= 0f;
                }
                else _nextRetryTime = Time.time + RetryDelay;
            }
            if (_forceSpawn && teams.Count > 0 && System.Linq.Enumerable.All(System.Linq.Enumerable.Range(0, teams.Count), i => _gauges[i] < config.gaugeFillTime || CountOnGround(i) >= max))
                _forceSpawn = false;
        }

        private int CountOnGround(int teamIndex) => _pickups.Count(p => p != null && p.TeamIndex == teamIndex);

        /// <summary>Équipe dont le but est le plus proche (null si aucun but)</summary>
        public TeamState ZoneOwner(Vector3 position)
        {
            TeamState best = null;
            float bestDistance = float.MaxValue;
            foreach (var team in _match.Teams)
            {
                if (team.Goal == null) continue;
                float d = FlatDistance(position, team.GoalPosition);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = team;
                }
            }
            return best;
        }

        private bool TrySpawn(TeamState team, PuckController puck, ItemsConfig config)
        {
            var kind = Draw(team, config);
            if (kind == ItemKind.None) return false;
            if (!FindSpawnPosition(team, puck.transform.position, config, out var position)) return false;

            var go = new GameObject($"Objet {ItemsConfig.DisplayName(kind)} ({team.Name})");
            // Enfant de l'arène : il disparaît avec elle (retour au menu)
            go.transform.SetParent(transform, true);
            go.transform.position = position;
            var pickup = go.AddComponent<ItemPickup>();
            pickup.Initialize(kind, team.Index, config);
            _pickups.Add(pickup);
            GameEvents.RaiseItemSpawned(kind, position);
            return true;
        }

        /// <summary>
        /// Tirage pondéré avec rattrapage : l'équipe menée tire plus souvent les objets puissants et moins les faibles,
        /// l'équipe qui mène l'inverse (si catchUpLeader). Multiplicateur = force ^ (retard × (2 × puissance − 1)) :
        /// à égalité les poids de base s'appliquent tels quels.
        /// </summary>
        private ItemKind Draw(TeamState team, ItemsConfig config)
        {
            var chances = DrawChances(team, config);
            if (chances.Count == 0) return ItemKind.None;
            float roll = Random.value;
            ItemKind last = ItemKind.None;
            foreach (var (kind, chance) in chances)
            {
                last = kind;
                roll -= chance;
                if (roll <= 0f) return kind;
            }
            return last;
        }

        /// <summary>
        /// Retard de l'équipe sur la meilleure équipe adverse, de -1 (elle mène largement) à 1 (largement menée),
        /// atteint à catchUpGoals buts d'écart (score courant, chrono compris). Pas de rattrapage en mode test.
        /// </summary>
        private float CatchUpFactor(TeamState team, ItemsConfig config)
        {
            if (_match.IsItemTest || _match.Teams.Count < 2) return 0f;
            int bestOther = _match.Teams.Where(t => t != team).Max(t => t.Score);
            float behind = Mathf.Clamp((bestOther - team.Score) / Mathf.Max(1f, config.catchUpGoals), -1f, 1f);
            return config.catchUpLeader ? behind : Mathf.Max(0f, behind);
        }

        /// <summary>Probabilité de chaque objet pour cette équipe avec le score actuel (somme = 1)</summary>
        public List<(ItemKind kind, float chance)> DrawChances(TeamState team, ItemsConfig config)
        {
            float behind = CatchUpFactor(team, config);
            float strength = Mathf.Max(1f, config.catchUpStrength);
            // Ordre de l'enum garanti (List) : le tirage parcourt les chances dans cet ordre
            var chances = new List<(ItemKind kind, float chance)>();
            foreach (ItemKind kind in System.Enum.GetValues(typeof(ItemKind)))
            {
                var draw = config.DrawSettings(kind);
                if (draw == null || !draw.enabled || draw.weight <= 0f) continue;
                chances.Add((kind, draw.weight * Mathf.Pow(strength, behind * (2f * Mathf.Clamp01(draw.power) - 1f))));
            }
            float total = chances.Sum(c => c.chance);
            if (total <= 0f) return new List<(ItemKind kind, float chance)>();
            for (int i = 0; i < chances.Count; i++) chances[i] = (chances[i].kind, chances[i].chance / total);
            return chances;
        }

        /// <summary>
        /// Point libre dans le camp de l'équipe, autour de son point d'apparition, atteignable à pied
        /// (aucun mur ni barrière entre les deux) et le plus loin possible du palet.
        /// </summary>
        private bool FindSpawnPosition(TeamState team, Vector3 puckPosition, ItemsConfig config, out Vector3 position)
        {
            position = default;
            var (origin, _) = _arena.GetSpawn(team.Index, 0, Mathf.Max(1, team.Capacity), 0f);
            origin.y = 0f;

            float bestScore = float.MinValue;
            bool found = false;
            float minDistance = Mathf.Min(config.spawnMinDistance, config.spawnMaxDistance);
            for (int i = 0; i < SpawnCandidates; i++)
            {
                float angle = Random.value * Mathf.PI * 2f;
                float distance = Mathf.Lerp(minDistance, config.spawnMaxDistance, Mathf.Sqrt(Random.value));
                var candidate = origin + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * distance;

                if (ZoneOwner(candidate) != team) continue;
                Vector3 probe = candidate + Vector3.up * ProbeHeight;
                if (Physics.CheckSphere(probe, ProbeRadius, _solidMask, QueryTriggerInteraction.Ignore)) continue;
                if (Physics.Linecast(origin + Vector3.up * ProbeHeight, probe, _solidMask, QueryTriggerInteraction.Ignore)) continue;
                if (_pickups.Any(p => p != null && FlatDistance(p.Position, candidate) < 1f)) continue;

                // Loin du palet, sans être collé aux joueurs ; un peu de hasard pour varier les emplacements
                float toPuck = FlatDistance(candidate, puckPosition);
                float score = Mathf.Min(toPuck, config.minDistanceToPuck * 2f) + Random.value * 0.5f;
                if (toPuck < config.minDistanceToPuck) score -= 10f;
                foreach (var player in PlayerController.All)
                    if (FlatDistance(player.transform.position, candidate) < 0.6f) score -= 5f;

                if (score > bestScore)
                {
                    bestScore = score;
                    position = candidate;
                    found = true;
                }
            }
            return found;
        }
        #endregion

        #region Ramassage
        private void CollectPickups(ItemsConfig config)
        {
            for (int i = _pickups.Count - 1; i >= 0; i--)
            {
                var pickup = _pickups[i];
                foreach (var player in PlayerController.All)
                {
                    if (player.State == PlayerState.KO || player.Items == null || player.Items.HasItem) continue;
                    if (FlatDistance(player.transform.position, pickup.Position) > config.pickupRadius) continue;
                    if (!player.Items.Give(pickup.Kind)) continue;

                    _pickups.RemoveAt(i);
                    Destroy(pickup.gameObject);
                    break;
                }
            }
        }
        #endregion

        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }
    }
}

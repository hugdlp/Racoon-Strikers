using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.CameraRig;
using Assets.Scripts.Match;
using Assets.Scripts.Player;
using Assets.Scripts.Puck;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Assets.Scripts.EditorTools
{
    /// <summary>
    /// Vérifie qu'une arène est jouable et équitable : MatchController et palet, un but par équipe, points d'apparition,
    /// symétrie (distances, largeurs, angles), confinement des équipes, murs sans trou, coins aigus, cadrage caméra.
    /// Un prefab est vérifié dans une scène de prévisualisation : la scène ouverte n'est pas modifiée.
    /// Vérifie aussi la scène de jeu (liste des arènes, affichage, caméra). Résultats dans la Console (clic = objet concerné).
    /// </summary>
    public static class MapValidator
    {
        public enum Severity { Erreur, Attention, Info }

        public sealed class Issue
        {
            public Severity Severity;
            public string Message;
            public Object Context;
        }

        private const float SymmetryTolerance = 0.03f;   // 3 %
        private const float AngleTolerance = 3f;         // degrés
        private const int RayCount = 72;
        /// <summary>Hauteur des tests : au-dessus du sol (y = 0), sous le haut des murs (y = 0.5)</summary>
        private const float ProbeHeight = 0.25f;

        // Requêtes physiques dans la scène de l'arène vérifiée (scène de prévisualisation pour un prefab)
        private static PhysicsScene _physics;
        private static readonly RaycastHit[] Hits = new RaycastHit[64];
        private static readonly Collider[] Overlaps = new Collider[64];

        private sealed class Slot
        {
            public int Team;
            public string Name;
            public Collider Goal;
            public List<Transform> Spawns = new();
        }

        [MenuItem("Raccoon Strikers/Vérifier les arènes", priority = 40)]
        public static void ValidateMenu()
        {
            var scene = SceneManager.GetActiveScene();
            int errors = 0, warnings = 0;
            void Count(List<Issue> issues)
            {
                errors += issues.Count(i => i.Severity == Severity.Erreur);
                warnings += issues.Count(i => i.Severity == Severity.Attention);
            }

            var sceneIssues = ValidateScene(scene);
            Log(sceneIssues, $"Scène {scene.name}");
            Count(sceneIssues);

            var arenas = Targets();
            foreach (var arena in arenas)
            {
                var issues = Validate(arena);
                Log(issues, arena.name);
                Count(issues);
            }

            string checkedArenas = arenas.Count == 0 ? "aucune arène trouvée" : string.Join(", ", arenas.Select(a => a.name));
            string summary = $"Scène {scene.name} + {checkedArenas} : " +
                             (errors + warnings == 0 ? "aucun problème." : $"{errors} erreur(s), {warnings} avertissement(s). Détails dans la Console.");
            Debug.Log($"[Arènes] {summary}");
            if (!Application.isBatchMode) EditorUtility.DisplayDialog("Vérification des arènes", summary, "OK");
        }

        /// <summary>Prefabs d'arène sélectionnés dans le Project, sinon l'arène posée dans la scène et celles de la liste de l'ArenaLoader</summary>
        private static List<ArenaDefinition> Targets()
        {
            var selected = Selection.GetFiltered<GameObject>(SelectionMode.Assets)
                .Select(go => go.GetComponent<ArenaDefinition>())
                .Where(a => a != null)
                .ToList();
            if (selected.Count > 0) return selected;

            var targets = new List<ArenaDefinition>();
            var placed = ArenaTools.PlacedArena();
            if (placed != null) targets.Add(placed);
            var loader = ArenaTools.FindLoader();
            if (loader != null) targets.AddRange(loader.Arenas.Where(a => a != null).Distinct());
            return targets.Count > 0 ? targets : ArenaTools.ProjectArenas();
        }

        /// <summary>Résultats dans la Console + boîte de dialogue de synthèse</summary>
        public static void Report(List<Issue> issues, string title)
        {
            Log(issues, title);
            int errors = issues.Count(i => i.Severity == Severity.Erreur);
            int warnings = issues.Count(i => i.Severity == Severity.Attention);
            string summary = errors + warnings == 0 ? $"{title} : aucun problème." : $"{title} : {errors} erreur(s), {warnings} avertissement(s). Détails dans la Console.";
            if (!Application.isBatchMode) EditorUtility.DisplayDialog("Vérification de l'arène", summary, "OK");
        }

        private static void Log(List<Issue> issues, string title)
        {
            foreach (var issue in issues)
            {
                string line = $"[{title}] {issue.Severity} : {issue.Message}";
                if (issue.Severity == Severity.Erreur) Debug.LogError(line, issue.Context);
                else if (issue.Severity == Severity.Attention) Debug.LogWarning(line, issue.Context);
                else Debug.Log(line, issue.Context);
            }
            int errors = issues.Count(i => i.Severity == Severity.Erreur);
            int warnings = issues.Count(i => i.Severity == Severity.Attention);
            Debug.Log($"[{title}] {(errors + warnings == 0 ? "aucun problème." : $"{errors} erreur(s), {warnings} avertissement(s).")}");
        }

        #region Scène de jeu
        /// <summary>Systèmes de la scène de jeu : liste des arènes, joueurs, caméra, affichage</summary>
        public static List<Issue> ValidateScene(Scene scene)
        {
            var issues = new List<Issue>();
            void Add(Severity severity, string message, Object context = null) => issues.Add(new Issue { Severity = severity, Message = message, Context = context });

            var roots = scene.GetRootGameObjects();
            T Find<T>() where T : Component => roots.Select(r => r.GetComponentInChildren<T>(true)).FirstOrDefault(c => c != null);
            IEnumerable<T> All<T>() where T : Component => roots.SelectMany(r => r.GetComponentsInChildren<T>(true));

            foreach (var legacy in All<MatchController>().Where(ArenaMigration.IsLegacy))
                Add(Severity.Erreur, $"{legacy.name} : MatchController posé dans la scène (ancien câblage, le match est maintenant dans l'arène) : Raccoon Strikers > Migrer vers les arènes.", legacy);
            foreach (var empty in All<ArenaDefinition>().Where(a => a.IsEmpty && a.GetComponent<MatchController>() == null))
                Add(Severity.Attention, $"{empty.name} : ArenaDefinition vide (ni but ni engagement), ignorée : à retirer.", empty);

            var loaders = All<ArenaLoader>().ToList();
            var loader = loaders.FirstOrDefault();
            if (loaders.Count > 1) Add(Severity.Erreur, $"{loaders.Count} ArenaLoader dans la scène ({string.Join(", ", loaders.Select(l => l.name))}) : un seul doit rester.", loaders[1]);
            var placed = All<ArenaDefinition>().Where(a => !a.IsEmpty && a.GetComponent<MatchController>() != null).ToList();
            if (loader == null && placed.Count == 0) Add(Severity.Erreur, "Ni ArenaLoader ni arène dans la scène : aucun match ne se lancera.");
            if (loader != null)
            {
                if (loader.Arenas.Count == 0) Add(Severity.Erreur, "La liste de l'ArenaLoader est vide.", loader);
                else if (loader.SelectedPrefab == null) Add(Severity.Erreur, "L'arène choisie dans l'ArenaLoader est vide.", loader);
                foreach (var arena in loader.Arenas.Where(a => a != null && a.GetComponent<MatchController>() == null))
                    Add(Severity.Erreur, $"{arena.name} (liste de l'ArenaLoader) n'a pas de MatchController.", arena);
            }
            if (placed.Count > 1) Add(Severity.Erreur, $"{placed.Count} arènes posées dans la scène : elles se superposent.", placed[1]);
            else if (placed.Count == 1 && loader != null) Add(Severity.Info, $"{placed[0].name} est posée dans la scène : elle est jouée à la place de l'arène choisie dans la liste.", placed[0]);

            foreach (var puck in All<PuckController>().Where(p => p.GetComponentInParent<ArenaDefinition>() == null))
                Add(Severity.Attention, $"Palet {puck.name} hors d'une arène : il s'ajoute au palet de l'arène jouée.", puck);
            foreach (var goal in All<GoalTriggerNotifier>().Where(g => g.GetComponentInParent<ArenaDefinition>() == null))
                Add(Severity.Attention, $"But {goal.name} hors d'une arène : il ne compte pour aucune équipe.", goal);

            var inputManager = Find<PlayerInputManager>();
            if (inputManager == null || inputManager.playerPrefab == null) Add(Severity.Attention, "Pas de PlayerInputManager avec un prefab joueur : ni humains ni bots ne pourront apparaître.", inputManager);
            if (Find<MatchCamera>() == null) Add(Severity.Info, "Pas de MatchCamera sur la caméra : le cadrage ne suivra pas le jeu.");
            if (Find<MatchHud>() == null) Add(Severity.Info, "Pas de MatchHud : ni score ni messages à l'écran.");
            return issues;
        }
        #endregion

        #region Arène
        /// <summary>Vérifie une arène : prefab (instancié à part le temps de la vérification) ou instance posée dans une scène</summary>
        public static List<Issue> Validate(ArenaDefinition arena)
        {
            if (!EditorUtility.IsPersistent(arena)) return Check(arena);

            var preview = EditorSceneManager.NewPreviewScene();
            try
            {
                var instance = ((GameObject)PrefabUtility.InstantiatePrefab(arena.gameObject, preview)).GetComponent<ArenaDefinition>();
                var issues = Check(instance);
                // Les objets de la prévisualisation disparaissent : on pointe vers ceux du prefab
                foreach (var issue in issues)
                    if (issue.Context != null) issue.Context = PrefabUtility.GetCorrespondingObjectFromSource(issue.Context) ?? (Object)arena;
                return issues;
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
            }
        }

        private static List<Issue> Check(ArenaDefinition arena)
        {
            var issues = new List<Issue>();
            void Add(Severity severity, string message, Object context = null) => issues.Add(new Issue { Severity = severity, Message = message, Context = context });

            Physics.SyncTransforms();
            _physics = arena.gameObject.scene.GetPhysicsScene();

            // Match et palet de l'arène
            var match = arena.GetComponent<MatchController>();
            GameModeConfig mode = null;
            if (match == null) Add(Severity.Erreur, "Pas de MatchController sur la racine de l'arène : aucun match ne s'y jouera.", arena);
            else
            {
                mode = new SerializedObject(match).FindProperty("mode").objectReferenceValue as GameModeConfig;
                if (mode == null) Add(Severity.Info, "Pas de mode sur le MatchController : 1v1 par défaut.", match);
            }
            int teamCount = mode != null ? mode.teams.Count : 2;
            int playersPerTeam = mode != null && mode.teams.Count > 0 ? mode.teams.Max(t => t.playerCount) : 1;

            var puck = arena.GetComponentInChildren<PuckController>(true);
            if (puck == null) Add(Severity.Erreur, "Pas de palet (PuckController) dans l'arène.", arena);

            // Buts
            var slots = new List<Slot>();
            for (int i = 0; i < arena.goals.Count; i++)
                slots.Add(new Slot
                {
                    Team = i,
                    Name = mode != null && i < mode.teams.Count ? $"équipe {i + 1} ({mode.teams[i].name})" : $"emplacement {i + 1}",
                    Goal = arena.goals[i].goal,
                    Spawns = arena.goals[i].spawnPoints.Where(s => s != null).ToList(),
                });

            if (slots.Count < teamCount) Add(Severity.Erreur, $"Le mode a {teamCount} équipes mais l'arène n'a que {slots.Count} but(s).", arena);
            else if (slots.Count > teamCount) Add(Severity.Attention, $"L'arène a {slots.Count} buts pour {teamCount} équipes : les buts en trop ne comptent pas.", arena);

            var used = slots.Take(teamCount).ToList();
            foreach (var slot in used)
            {
                if (slot.Goal == null) { Add(Severity.Erreur, $"{slot.Name} : pas de but.", arena); continue; }
                if (!slot.Goal.transform.IsChildOf(arena.transform)) Add(Severity.Erreur, $"{slot.Name} : le but n'est pas dans l'arène.", arena);
                if (!slot.Goal.isTrigger) Add(Severity.Erreur, $"{slot.Name} : le collider du but n'est pas un trigger.", slot.Goal);
                if (slot.Goal.GetComponent<GoalTriggerNotifier>() == null) Add(Severity.Erreur, $"{slot.Name} : le but n'a pas de GoalTriggerNotifier.", slot.Goal);
            }
            var goals = used.Where(s => s.Goal != null).ToList();

            // Point d'engagement
            Vector3 center = arena.puckSpawn != null ? arena.puckSpawn.position : arena.transform.position;
            if (arena.puckSpawn == null) Add(Severity.Info, "Pas de Puck Spawn : engagement à la position de l'arène.", arena);
            else if (arena.puckSpawn.GetComponentInParent<PuckController>() != null)
                Add(Severity.Attention, "Puck Spawn pointe vers le palet lui-même : mettre un objet vide au centre.", arena.puckSpawn);
            center.y = ProbeHeight;
            // Le palet traverse les délimiteurs des joueurs : seuls comptent les obstacles qu'il heurte vraiment
            if (InsideSolid(center, 0.2f, PuckMask(puck))) Add(Severity.Erreur, "Le point d'engagement est dans un mur.", arena.puckSpawn);

            // Points d'apparition
            foreach (var slot in goals)
            {
                if (slot.Spawns.Count < playersPerTeam)
                    Add(Severity.Info, $"{slot.Name} : {slot.Spawns.Count} point(s) d'apparition pour {playersPerTeam} joueur(s), le reste est placé automatiquement devant le but.", slot.Goal);
                foreach (var spawn in slot.Spawns)
                {
                    Vector3 p = spawn.position;
                    p.y = ProbeHeight;
                    if (InsideSolid(p, 0.2f, Physics.AllLayers)) Add(Severity.Erreur, $"{slot.Name} : le point d'apparition {spawn.name} est dans un mur ou un délimiteur.", spawn);
                    var nearest = goals.OrderBy(g => Flat(g.Goal.bounds.center - spawn.position).sqrMagnitude).First();
                    if (nearest != slot) Add(Severity.Attention, $"{slot.Name} : le point d'apparition {spawn.name} est plus près du but de {nearest.Name}.", spawn);
                }
            }

            // Symétrie
            if (goals.Count >= 2)
            {
                var distances = goals.Select(g => Flat(g.Goal.bounds.center - center).magnitude).ToList();
                if (Spread(distances) > SymmetryTolerance)
                    Add(Severity.Attention, $"Distances centre-but différentes : {string.Join(" / ", distances.Select(d => d.ToString("0.00")))}. Une équipe a plus de terrain à défendre.");

                var widths = goals.Select(g => GoalWidth(g.Goal, center)).ToList();
                if (Spread(widths) > SymmetryTolerance)
                    Add(Severity.Attention, $"Largeurs de but différentes : {string.Join(" / ", widths.Select(w => w.ToString("0.00")))}. Un but est plus facile à marquer.");

                var angles = goals.Select(g => Vector3.SignedAngle(Vector3.right, Flat(g.Goal.bounds.center - center), Vector3.up)).Select(a => (a + 360f) % 360f).OrderBy(a => a).ToList();
                float expected = 360f / goals.Count;
                for (int i = 0; i < angles.Count; i++)
                {
                    float gap = (angles[(i + 1) % angles.Count] - angles[i] + 360f) % 360f;
                    if (Mathf.Abs(gap - expected) > AngleTolerance)
                    {
                        Add(Severity.Attention, $"Buts mal répartis autour du centre : écart de {gap:0}° au lieu de {expected:0}°.");
                        break;
                    }
                }

                var spawnDistances = goals.SelectMany(g => g.Spawns.Select(s => Flat(s.position - g.Goal.bounds.center).magnitude)).ToList();
                if (spawnDistances.Count >= 2 && Spread(spawnDistances) > 0.05f)
                    Add(Severity.Attention, $"Points d'apparition à des distances différentes de leur but : {string.Join(" / ", spawnDistances.Select(d => d.ToString("0.0")))}.");
            }

            // Confinement : une équipe ne doit pas pouvoir aller devant le but d'une autre
            int delimiterLayer = LayerMask.NameToLayer("PlayerDelimiter");
            int delimiterMask = delimiterLayer >= 0 ? 1 << delimiterLayer : 0;
            bool anyDelimiter = delimiterMask != 0 && arena.GetComponentsInChildren<Collider>(true).Any(c => c.gameObject.layer == delimiterLayer && !c.isTrigger);
            if (!anyDelimiter && goals.Count >= 2) Add(Severity.Attention, "Aucun délimiteur (calque PlayerDelimiter) : les joueurs peuvent aller partout, y compris devant les autres buts.");
            else if (goals.Count >= 2)
            {
                foreach (var slot in goals)
                {
                    Vector3 from = slot.Spawns.Count > 0 ? slot.Spawns[0].position : slot.Goal.bounds.center + Flat(center - slot.Goal.bounds.center).normalized * 4f;
                    from.y = ProbeHeight;
                    foreach (var other in goals.Where(o => o != slot))
                    {
                        Vector3 otherGoal = other.Goal.bounds.center;
                        Vector3 target = otherGoal + Flat(center - otherGoal).normalized * 3f;
                        target.y = ProbeHeight;
                        if (!Linecast(from, target, delimiterMask))
                            Add(Severity.Attention, $"{slot.Name} peut aller jusque devant le but de {other.Name} (pas de délimiteur entre les deux).", slot.Goal);
                    }
                }
            }

            // Murs : rayons depuis le centre, avec les collisions du palet
            if (puck != null) CheckWalls(center, puck, goals, issues);

            // Caméra de la scène de jeu
            var camera = Object.FindAnyObjectByType<MatchCamera>();
            if (camera != null)
            {
                var serializedCamera = new SerializedObject(camera);
                Vector2 bounds = serializedCamera.FindProperty("boundsSize").vector2Value;
                bool useArena = serializedCamera.FindProperty("useArenaBounds").boolValue;
                if (useArena && arena.cameraBoundsSize.x > 0 && arena.cameraBoundsSize.y > 0) bounds = arena.cameraBoundsSize;
                Vector2 extent = WallExtent(center, puck);
                if (extent.x > bounds.x * 0.5f + 0.5f || extent.y > bounds.y * 0.5f + 0.5f)
                    Add(Severity.Attention, $"La caméra est limitée à {bounds.x:0.#} x {bounds.y:0.#} mais le terrain fait environ {2 * extent.x:0.#} x {2 * extent.y:0.#} : les bords peuvent sortir de l'image (régler Camera Bounds Size de l'arène).", arena);
            }

            return issues;
        }
        #endregion

        #region Murs et coins
        private static void CheckWalls(Vector3 center, PuckController puck, List<Slot> goals, List<Issue> issues)
        {
            int mask = PuckMask(puck);
            var goalColliders = new HashSet<Collider>(goals.Select(g => g.Goal));
            var leakingGoals = new HashSet<Collider>();
            var openings = new List<float>();
            var corners = new List<Vector3>();
            Collider previousWall = null;
            Vector3 previousNormal = Vector3.zero;

            for (int i = 0; i < RayCount; i++)
            {
                float angle = i * 360f / RayCount;
                Vector3 dir = Quaternion.Euler(0f, -angle, 0f) * Vector3.right;
                var hits = RaycastAll(center, dir, mask, QueryTriggerInteraction.Collide);

                Collider throughGoal = null;
                RaycastHit? wall = null;
                foreach (var hit in hits)
                {
                    if (hit.collider.isTrigger)
                    {
                        if (goalColliders.Contains(hit.collider) && throughGoal == null) throughGoal = hit.collider;
                        continue;
                    }
                    wall = hit;
                    break;
                }

                if (wall == null)
                {
                    if (throughGoal != null) leakingGoals.Add(throughGoal);
                    else openings.Add(angle);
                    previousWall = null;
                    continue;
                }

                // Deux murs voisins dont les normales s'écartent de plus de 90° : coin aigu où le palet peut tourner en boucle
                if (throughGoal == null && previousWall != null && wall.Value.collider != previousWall)
                {
                    float interior = 180f - Vector3.Angle(previousNormal, wall.Value.normal);
                    if (interior < 89f && !corners.Any(c => (c - wall.Value.point).sqrMagnitude < 4f))
                    {
                        corners.Add(wall.Value.point);
                        issues.Add(new Issue
                        {
                            Severity = Severity.Attention,
                            Message = $"Coin aigu (~{interior:0}°) vers ({wall.Value.point.x:0.#}, {wall.Value.point.z:0.#}) : le palet, qui ne s'arrête jamais, risque d'y tourner en boucle. Couper le coin.",
                            Context = wall.Value.collider,
                        });
                    }
                }
                previousWall = throughGoal == null ? wall.Value.collider : null;
                previousNormal = wall.Value.normal;
            }

            if (openings.Count > 0)
                issues.Add(new Issue { Severity = Severity.Erreur, Message = $"Trou dans les murs : le palet peut sortir du terrain (directions {string.Join(", ", openings.Select(a => $"{a:0}°"))}, 0° = +X, 90° = +Z)." });
            foreach (var goal in leakingGoals)
                issues.Add(new Issue { Severity = Severity.Info, Message = $"Pas de fond derrière le but {goal.name} : le palet traverse le filet (il est figé dès qu'il entre dans le but, mais un fond évite toute fuite).", Context = goal });
        }

        private static Vector2 WallExtent(Vector3 center, PuckController puck)
        {
            int mask = PuckMask(puck);

            float maxX = 0f, maxZ = 0f;
            for (int i = 0; i < RayCount; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, -i * 360f / RayCount, 0f) * Vector3.right;
                foreach (var hit in RaycastAll(center, dir, mask, QueryTriggerInteraction.Ignore).Take(1))
                {
                    maxX = Mathf.Max(maxX, Mathf.Abs(hit.point.x - center.x));
                    maxZ = Mathf.Max(maxZ, Mathf.Abs(hit.point.z - center.z));
                }
            }
            return new Vector2(maxX, maxZ);
        }
        #endregion

        #region Requêtes physiques
        /// <summary>Impacts sur les éléments de la map (joueurs et palet exclus), du plus proche au plus lointain</summary>
        private static List<RaycastHit> RaycastAll(Vector3 origin, Vector3 direction, int mask, QueryTriggerInteraction triggers)
        {
            int count = _physics.Raycast(origin, direction, Hits, 200f, mask, triggers);
            return Hits.Take(count).Where(h => !IsDynamic(h.collider)).OrderBy(h => h.distance).ToList();
        }

        private static bool Linecast(Vector3 from, Vector3 to, int mask)
        {
            Vector3 delta = to - from;
            return _physics.Raycast(from, delta.normalized, out _, delta.magnitude, mask, QueryTriggerInteraction.Ignore);
        }

        private static bool InsideSolid(Vector3 position, float radius, int mask)
        {
            int count = _physics.OverlapSphere(position, radius, Overlaps, mask, QueryTriggerInteraction.Ignore);
            return Overlaps.Take(count).Any(c => !IsDynamic(c));
        }

        /// <summary>Joueurs et palet : pas des éléments de la map</summary>
        private static bool IsDynamic(Collider collider) =>
            collider.GetComponentInParent<PlayerController>() != null || collider.GetComponentInParent<PuckController>() != null;

        /// <summary>Calques avec lesquels le palet entre en collision</summary>
        private static int PuckMask(PuckController puck)
        {
            if (puck == null) return Physics.DefaultRaycastLayers;
            int mask = 0;
            for (int layer = 0; layer < 32; layer++)
                if (!Physics.GetIgnoreLayerCollision(puck.gameObject.layer, layer)) mask |= 1 << layer;
            return mask;
        }
        #endregion

        private static float GoalWidth(Collider goal, Vector3 center)
        {
            Vector3 radial = Flat(goal.bounds.center - center).normalized;
            Vector3 size = goal is BoxCollider box ? Vector3.Scale(box.size, goal.transform.lossyScale) : goal.bounds.size;
            // L'axe local le plus perpendiculaire à la direction du centre porte la largeur du but
            return Mathf.Abs(Vector3.Dot(goal.transform.forward, radial)) < Mathf.Abs(Vector3.Dot(goal.transform.right, radial)) ? Mathf.Abs(size.z) : Mathf.Abs(size.x);
        }

        private static float Spread(List<float> values)
        {
            float min = values.Min(), max = values.Max();
            return max <= 0.0001f ? 0f : (max - min) / max;
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v;
        }
    }
}

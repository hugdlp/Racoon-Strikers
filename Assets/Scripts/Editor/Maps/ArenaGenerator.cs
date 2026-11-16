using System.Collections.Generic;
using System.IO;
using System.Linq;
using Assets.Scripts.Match;
using Assets.Scripts.Puck;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Assets.Scripts.EditorTools
{
    /// <summary>
    /// Construit une arène "blockout" à partir d'<see cref="ArenaSettings"/> : sol, murs, buts (avec fond), zones interdites
    /// devant les buts, séparations entre les zones des équipes, points d'apparition, palet, <see cref="ArenaDefinition"/>
    /// et <see cref="MatchController"/> (mode d'après le nombre d'équipes et de joueurs). Enregistre un prefab complet
    /// dans Assets/Data/Arenas, que l'ArenaLoader de la scène de jeu peut charger.
    /// </summary>
    public static class ArenaGenerator
    {
        public const string ArenaFolder = ArenaTools.ArenaFolder;
        public const string MeshFolder = ArenaFolder + "/Meshes";

        private const string GoalPrefabPath = "Assets/3D/prefab/Goal.prefab";
        private const string PuckPrefabPath = "Assets/3D/prefab/Puck.prefab";
        private const string FloorMaterialPath = "Assets/3D/Mat/TerrainMat.mat";
        private const string BaseMaterialPath = "Assets/3D/Mat/TerrainMat 2.mat";
        private const string WallMaterialPath = "Assets/3D/Mat/TerrainMat 3.mat";

        public static string PrefabPath(ArenaSettings settings) => $"{ArenaFolder}/{settings.name}.prefab";

        /// <summary>
        /// Génère le prefab de l'arène et, si demandé, l'ajoute à la liste de l'ArenaLoader de la scène ouverte (et la choisit).
        /// Renvoie un message d'erreur, ou null.
        /// </summary>
        public static string Generate(ArenaSettings settings, bool addToLoader, out ArenaDefinition prefab)
        {
            prefab = null;
            var geometry = new ArenaGeometry(settings);
            if (geometry.Error != null) return geometry.Error;
            if (string.IsNullOrWhiteSpace(settings.name) || settings.name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                return "Nom d'arène invalide.";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(GoalPrefabPath) == null || AssetDatabase.LoadAssetAtPath<GameObject>(PuckPrefabPath) == null)
                return $"Prefabs introuvables : {GoalPrefabPath} / {PuckPrefabPath}";

            EnsureFolder(ArenaFolder);
            EnsureFolder(MeshFolder);

            // Le palet de l'arène jouée a souvent des réglages surchargés par rapport au prefab : le palet de la nouvelle arène les reprend
            var templatePuck = ArenaTools.TemplatePuck();
            string puckSettings = templatePuck != null ? EditorJsonUtility.ToJson(templatePuck) : null;

            // Construction dans une scène temporaire : la scène ouverte n'est pas touchée.
            // Arène existante : reconstruite dans la racine de son prefab, pour garder les références vers elle (liste de l'ArenaLoader)
            string path = PrefabPath(settings);
            bool replace = AssetDatabase.LoadAssetAtPath<GameObject>(path) != null;
            var previous = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            GameObject root;
            if (replace)
            {
                root = PrefabUtility.LoadPrefabContents(path);
                foreach (var child in root.transform.Cast<Transform>().ToList()) Object.DestroyImmediate(child.gameObject);
            }
            else root = new GameObject(settings.name);

            BuildArena(geometry, root, puckSettings);
            var saved = PrefabUtility.SaveAsPrefabAsset(root, path);
            if (replace) PrefabUtility.UnloadPrefabContents(root);
            SceneManager.SetActiveScene(previous);
            EditorSceneManager.CloseScene(scene, true);
            AssetDatabase.SaveAssets();
            if (saved == null) return $"Impossible d'enregistrer {path}.";

            prefab = saved.GetComponent<ArenaDefinition>();
            bool added = addToLoader && ArenaTools.AddToLoader(prefab, true);
            Debug.Log($"[Arène] {settings.name} générée : {PrefabPath(settings)}" +
                      (added ? " (ajoutée à la liste de l'ArenaLoader et choisie : sauvegarder la scène)" : addToLoader ? " (pas d'ArenaLoader dans la scène ouverte)" : ""));
            return null;
        }

        #region Construction
        /// <summary>Construit l'arène sous <paramref name="root"/> (vide, ou racine d'un prefab existant vidée de ses enfants)</summary>
        /// <param name="puckSettings">Réglages du PuckController à reprendre (JSON EditorJsonUtility), ou null pour ceux du prefab</param>
        public static void BuildArena(ArenaGeometry geometry, GameObject root, string puckSettings = null)
        {
            var s = geometry.Settings;
            var floorMaterial = AssetDatabase.LoadAssetAtPath<Material>(FloorMaterialPath);
            var baseMaterial = AssetDatabase.LoadAssetAtPath<Material>(BaseMaterialPath);
            var wallMaterial = AssetDatabase.LoadAssetAtPath<Material>(WallMaterialPath);
            int delimiterLayer = Mathf.Max(0, LayerMask.NameToLayer("PlayerDelimiter"));
            float t = s.wallThickness;
            float wallY = (s.wallHeight - 1f) * 0.5f; // bas des murs à -0.5 comme le 1v1 d'origine

            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var definition = root.GetComponent<ArenaDefinition>();
            if (definition == null) definition = root.AddComponent<ArenaDefinition>();
            definition.goals.Clear();
            definition.displayName = $"{s.name} ({string.Join("v", Enumerable.Repeat(s.playersPerTeam, s.teams))})";

            // Sol et socle
            var floor = SaveMesh(PolygonMesh(geometry.Vertices, 0f), $"{MeshFolder}/{s.name}_Sol.asset");
            MeshObject("Sol", root.transform, floor, floorMaterial);
            float baseMargin = t + (s.goalPockets ? geometry.PocketDepth + t : 0f) + 0.5f;
            var socle = SaveMesh(PolygonMesh(OffsetPolygon(geometry, baseMargin), -0.11f), $"{MeshFolder}/{s.name}_Socle.asset");
            MeshObject("Socle", root.transform, socle, baseMaterial);

            // Murs : un segment par côté, deux de part et d'autre de l'ouverture sur les côtés de but
            var walls = Child(root.transform, "Murs");
            float overlap = t * Mathf.Tan(Mathf.PI / (2f * geometry.TeamCount)) + 0.01f; // ferme les angles extérieurs
            for (int side = 0; side < geometry.SideCount; side++)
            {
                Vector3 n = geometry.Normals[side], tangent = geometry.Tangent(side), middle = geometry.SideMiddle(side);
                float uStart = Vector3.Dot(geometry.Vertices[geometry.Prev(side)] - middle, tangent) - overlap;
                float uEnd = Vector3.Dot(geometry.Vertices[side] - middle, tangent) + overlap;
                Vector3 lineCenter = middle + n * (t * 0.5f) + Vector3.up * wallY;

                if (ArenaGeometry.IsGoalSide(side))
                {
                    float halfGoal = s.goalWidth * 0.5f;
                    Segment(walls, $"Mur {side + 1}a", lineCenter, tangent, uStart, -halfGoal, s.wallHeight, t, wallMaterial);
                    Segment(walls, $"Mur {side + 1}b", lineCenter, tangent, halfGoal, uEnd, s.wallHeight, t, wallMaterial);
                }
                else Segment(walls, $"Mur {side + 1}", lineCenter, tangent, uStart, uEnd, s.wallHeight, t, wallMaterial);
            }

            // Buts (prefab Goal) et leurs poches
            var goalPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GoalPrefabPath);
            var goalsParent = Child(root.transform, "Buts");
            var delimiters = Child(root.transform, "Delimiteurs");
            var spawnsParent = Child(root.transform, "Apparitions");
            for (int team = 0; team < geometry.TeamCount; team++)
            {
                int side = 2 * team;
                Vector3 n = geometry.Normals[side], tangent = geometry.Tangent(side), middle = geometry.SideMiddle(side);
                var container = Child(goalsParent, $"But {team + 1}");

                var goal = (GameObject)PrefabUtility.InstantiatePrefab(goalPrefab, container);
                goal.name = $"Goal {team + 1}";
                goal.transform.SetPositionAndRotation(geometry.GoalCenter(team), AxisRotation(n));
                Vector3 prefabScale = goalPrefab.transform.localScale;
                goal.transform.localScale = new Vector3(prefabScale.x, prefabScale.y, s.goalWidth);

                if (s.goalPockets)
                {
                    float depth = geometry.PocketDepth;
                    Box(container, "Fond", middle + n * (depth + t * 0.5f) + Vector3.up * wallY, tangent, s.goalWidth + 2f * t, s.wallHeight, t, wallMaterial, 0);
                    float sideLength = depth - t + 0.02f;
                    if (sideLength > 0.05f)
                    {
                        Vector3 sideCenter = middle + n * ((t + depth) * 0.5f) + Vector3.up * wallY;
                        float lateral = s.goalWidth * 0.5f + t * 0.5f;
                        Box(container, "Cote a", sideCenter - tangent * lateral, n, sideLength, s.wallHeight, t, wallMaterial, 0);
                        Box(container, "Cote b", sideCenter + tangent * lateral, n, sideLength, s.wallHeight, t, wallMaterial, 0);
                    }
                }

                // Zone interdite aux joueurs dans l'embouchure du but (le palet la traverse). Elle affleure la face des murs :
                // rien ne dépasse dans le terrain, un joueur qui longe le mur ne s'y accroche pas
                if (s.goalZoneDepth > 0f)
                    Delimiter(delimiters, $"Zone but {team + 1}", middle + n * s.goalZoneDepth, tangent, s.goalWidth, 2f * s.goalZoneDepth, baseMaterial, delimiterLayer);

                // Points d'apparition
                var spawnList = new List<Transform>();
                var teamSpawns = Child(spawnsParent, $"Equipe {team + 1}");
                for (int i = 0; i < s.playersPerTeam; i++)
                {
                    var spawn = Child(teamSpawns, $"Joueur {i + 1}");
                    spawn.position = geometry.SpawnPoint(team, i);
                    spawnList.Add(spawn);
                }

                definition.goals.Add(new ArenaGoal { goal = goal.GetComponent<Collider>(), spawnPoints = spawnList });
            }

            // Séparation des zones : ligne médiane à 2 équipes, rayons du centre vers les coins au-delà
            if (s.zoneDelimiters)
            {
                if (geometry.TeamCount == 2)
                {
                    Delimiter(delimiters, "Ligne mediane", Vector3.zero, geometry.Tangent(0), 2f * s.sideDistance + t, s.delimiterThickness, baseMaterial, delimiterLayer);
                }
                else
                {
                    for (int side = 1; side < geometry.SideCount; side += 2)
                    {
                        Vector3 radial = geometry.Normals[side];
                        float length = s.sideDistance + t * 0.5f;
                        Delimiter(delimiters, $"Separation {side / 2 + 1}", radial * (length * 0.5f), radial, length, s.delimiterThickness, baseMaterial, delimiterLayer);
                    }
                }
            }

            // Palet et point d'engagement
            var puck = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PuckPrefabPath), root.transform);
            puck.name = "Puck";
            puck.transform.position = Vector3.zero;
            if (!string.IsNullOrEmpty(puckSettings))
            {
                var puckController = puck.GetComponent<PuckController>();
                EditorJsonUtility.FromJsonOverwrite(puckSettings, puckController);
                PrefabUtility.RecordPrefabInstancePropertyModifications(puckController);
            }
            var puckSpawn = Child(root.transform, "PuckSpawn");
            definition.puckSpawn = puckSpawn;

            // Le match de l'arène : le mode fixe le nombre de joueurs, les places libres sont prises par des bots
            if (!root.TryGetComponent<MatchController>(out var matchController)) matchController = root.AddComponent<MatchController>();
            var match = new SerializedObject(matchController);
            match.FindProperty("mode").objectReferenceValue = RaccoonStrikersSetup.EnsureMode(s.teams, s.playersPerTeam);
            match.FindProperty("puck").objectReferenceValue = puck.GetComponent<PuckController>();
            match.ApplyModifiedPropertiesWithoutUndo();

            Vector2 half = geometry.HalfExtents();
            definition.cameraBoundsSize = new Vector2(2f * half.x + 1f, 2f * half.y + 1f);
        }

        /// <summary>Rotation qui aligne l'axe X local sur une direction horizontale (Y reste vertical)</summary>
        private static Quaternion AxisRotation(Vector3 along) => Quaternion.LookRotation(Vector3.Cross(along, Vector3.up), Vector3.up);

        private static void Segment(Transform parent, string name, Vector3 lineCenter, Vector3 tangent, float u0, float u1, float height, float thickness, Material material)
        {
            if (u1 - u0 < 0.01f) return;
            Box(parent, name, lineCenter + tangent * ((u0 + u1) * 0.5f), tangent, u1 - u0, height, thickness, material, 0);
        }

        /// <summary>
        /// Barrière pour les joueurs : collider invisible de la hauteur des murs, dessinée comme une ligne au sol
        /// (le palet la traverse et doit rester visible)
        /// </summary>
        private static void Delimiter(Transform parent, string name, Vector3 center, Vector3 along, float length, float thickness, Material material, int layer)
        {
            var barrier = new GameObject(name) { layer = layer };
            barrier.transform.SetParent(parent, false);
            barrier.transform.SetPositionAndRotation(center, AxisRotation(along));
            barrier.transform.localScale = new Vector3(length, 1f, thickness);
            barrier.AddComponent<BoxCollider>();

            var paint = GameObject.CreatePrimitive(PrimitiveType.Cube);
            paint.name = "Ligne";
            paint.layer = layer;
            Object.DestroyImmediate(paint.GetComponent<Collider>());
            paint.transform.SetParent(barrier.transform, false);
            paint.transform.localPosition = new Vector3(0f, 0.012f, 0f);
            paint.transform.localScale = new Vector3(1f, 0.02f, 1f);
            if (material != null) paint.GetComponent<Renderer>().sharedMaterial = material;
        }

        private static void Box(Transform parent, string name, Vector3 center, Vector3 along, float length, float height, float thickness, Material material, int layer)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.layer = layer;
            box.transform.SetParent(parent, false);
            box.transform.SetPositionAndRotation(center, AxisRotation(along));
            box.transform.localScale = new Vector3(length, height, thickness);
            if (material != null) box.GetComponent<Renderer>().sharedMaterial = material;
        }

        private static Transform Child(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static void MeshObject(string name, Transform parent, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            if (material != null) renderer.sharedMaterial = material;
        }

        private static Transform Child(GameObject parent, string name) => Child(parent.transform, name);
        #endregion

        #region Maillages
        /// <summary>Polygone convexe parallèle à l'arène, chaque côté repoussé de <paramref name="margin"/></summary>
        private static Vector3[] OffsetPolygon(ArenaGeometry geometry, float margin)
        {
            int count = geometry.SideCount;
            var vertices = new Vector3[count];
            for (int s = 0; s < count; s++)
            {
                Vector3 a = geometry.Normals[s], b = geometry.Normals[(s + 1) % count];
                float da = geometry.Distances[s] + margin, db = geometry.Distances[(s + 1) % count] + margin;
                float det = a.x * b.z - b.x * a.z;
                vertices[s] = new Vector3((da * b.z - db * a.z) / det, 0f, (a.x * db - b.x * da) / det);
            }
            return vertices;
        }

        /// <summary>Polygone convexe plein, face vers le haut (éventail depuis le centre)</summary>
        private static Mesh PolygonMesh(Vector3[] outline, float y)
        {
            int n = outline.Length;
            var vertices = new Vector3[n + 1];
            var uvs = new Vector2[n + 1];
            var normals = new Vector3[n + 1];
            vertices[0] = new Vector3(0f, y, 0f);
            normals[0] = Vector3.up;
            for (int i = 0; i < n; i++)
            {
                vertices[i + 1] = new Vector3(outline[i].x, y, outline[i].z);
                uvs[i + 1] = new Vector2(outline[i].x, outline[i].z) * 0.1f;
                normals[i + 1] = Vector3.up;
            }

            // Contour dans le sens trigonométrique vu de dessus : triangles (centre, i+1, i) pour être visibles d'en haut
            var triangles = new int[n * 3];
            for (int i = 0; i < n; i++)
            {
                triangles[3 * i] = 0;
                triangles[3 * i + 1] = 1 + (i + 1) % n;
                triangles[3 * i + 2] = 1 + i;
            }

            var mesh = new Mesh { vertices = vertices, uv = uvs, normals = normals, triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Enregistre le maillage ; s'il existe déjà, son contenu est remplacé (les références sont gardées)</summary>
        private static Mesh SaveMesh(Mesh mesh, string path)
        {
            mesh.name = Path.GetFileNameWithoutExtension(path);
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }

            existing.Clear();
            existing.vertices = mesh.vertices;
            existing.uv = mesh.uv;
            existing.normals = mesh.normals;
            existing.triangles = mesh.triangles;
            existing.RecalculateBounds();
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(mesh);
            return existing;
        }
        #endregion

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}

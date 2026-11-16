using System.Linq;
using Assets.Scripts.Match;
using UnityEditor;
using UnityEngine;

namespace Assets.Scripts.EditorTools
{
    /// <summary>Fenêtre "Raccoon Strikers > Générateur d'arène" : réglages, aperçu vu de dessus, génération, vérification</summary>
    public class ArenaGeneratorWindow : EditorWindow
    {
        private const float ReferenceAreaPerPlayer = 91f; // terrain 1v1 actuel : 16.6 x 11 pour 2 joueurs

        [SerializeField] private ArenaSettings settings = ArenaSettings.Preset(2, 1);
        [SerializeField] private bool addToLoader = true;
        private Vector2 _scroll;

        private static readonly Color[] TeamColors =
        {
            new(0.25f, 0.55f, 1f), new(1f, 0.35f, 0.3f), new(0.35f, 0.85f, 0.35f),
            new(1f, 0.85f, 0.2f), new(0.7f, 0.4f, 1f), new(1f, 0.6f, 0.2f),
        };

        [MenuItem("Raccoon Strikers/Générateur d'arène", priority = 30)]
        public static void Open()
        {
            var window = GetWindow<ArenaGeneratorWindow>("Générateur d'arène");
            window.minSize = new Vector2(420f, 600f);
        }

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            EditorGUILayout.LabelField("Format de départ", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("1v1")) settings = ArenaSettings.Preset(2, 1);
                if (GUILayout.Button("2v2")) settings = ArenaSettings.Preset(2, 2);
                if (GUILayout.Button("1v1v1")) settings = ArenaSettings.Preset(3, 1);
                if (GUILayout.Button("1v1v1v1")) settings = ArenaSettings.Preset(4, 1);
            }

            EditorGUILayout.Space();
            settings.name = EditorGUILayout.TextField("Nom", settings.name);
            settings.teams = EditorGUILayout.IntSlider(new GUIContent("Équipes (buts)"), settings.teams, 2, 6);
            settings.playersPerTeam = EditorGUILayout.IntSlider(new GUIContent("Joueurs par équipe"), settings.playersPerTeam, 1, 3);

            EditorGUILayout.LabelField("Forme", EditorStyles.boldLabel);
            settings.goalDistance = EditorGUILayout.Slider(new GUIContent("Distance au but", "Centre → face intérieure des murs de but"), settings.goalDistance, 3f, 20f);
            settings.sideDistance = EditorGUILayout.Slider(new GUIContent("Distance aux côtés", "Centre → face intérieure des murs entre les buts. Égale à la distance au but = polygone régulier"), settings.sideDistance, 2f, 20f);
            settings.rotation = EditorGUILayout.Slider("Rotation", settings.rotation, 0f, 360f);
            settings.goalWidth = EditorGUILayout.Slider("Largeur des buts", settings.goalWidth, 1f, 8f);

            EditorGUILayout.LabelField("Murs et buts", EditorStyles.boldLabel);
            settings.wallThickness = EditorGUILayout.Slider("Épaisseur des murs", settings.wallThickness, 0.3f, 3f);
            settings.wallHeight = EditorGUILayout.Slider("Hauteur des murs", settings.wallHeight, 0.5f, 3f);
            settings.goalPockets = EditorGUILayout.Toggle(new GUIContent("Fond derrière les buts", "Le palet ne peut pas sortir par le but"), settings.goalPockets);

            EditorGUILayout.LabelField("Zones des joueurs", EditorStyles.boldLabel);
            settings.zoneDelimiters = EditorGUILayout.Toggle(new GUIContent("Séparer les zones", "Ligne médiane (2 équipes) ou séparations entre secteurs : chaque équipe reste chez elle"), settings.zoneDelimiters);
            settings.delimiterThickness = EditorGUILayout.Slider("Épaisseur des séparations", settings.delimiterThickness, 0.2f, 3f);
            settings.goalZoneDepth = EditorGUILayout.Slider(new GUIContent("Zone interdite dans le but", "Sur la largeur du but, à partir de la face des murs (rien ne dépasse dans le terrain) : moitié de sa profondeur dans le but. 0 = pas de zone"), settings.goalZoneDepth, 0f, 3f);

            EditorGUILayout.LabelField("Apparition", EditorStyles.boldLabel);
            settings.spawnDistance = EditorGUILayout.Slider(new GUIContent("Distance au but", "Centre du but → points d'apparition"), settings.spawnDistance, 1f, 15f);
            settings.spawnSpacing = EditorGUILayout.Slider("Écart entre coéquipiers", settings.spawnSpacing, 0.5f, 5f);

            var geometry = new ArenaGeometry(settings);
            EditorGUILayout.Space();
            DrawPreview(geometry);
            DrawInfo(geometry);

            if (geometry.Error != null) EditorGUILayout.HelpBox(geometry.Error, MessageType.Error);

            EditorGUILayout.Space();
            addToLoader = EditorGUILayout.ToggleLeft(new GUIContent("Ajouter à la liste des arènes de la scène ouverte et la choisir", "ArenaLoader de la scène ouverte : il suffit ensuite de lancer le jeu"), addToLoader);
            EditorGUILayout.LabelField($"Prefab : {ArenaGenerator.PrefabPath(settings)} (avec son MatchController, mode {string.Join("v", Enumerable.Repeat(settings.playersPerTeam, settings.teams))})", EditorStyles.wordWrappedMiniLabel);

            using (new EditorGUI.DisabledScope(geometry.Error != null || Application.isPlaying))
            {
                if (GUILayout.Button("Générer", GUILayout.Height(32f))) Generate();
            }

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Vérifier les arènes")) MapValidator.ValidateMenu();
                if (GUILayout.Button("Simulation d'équité…")) FairnessWindow.Open();
            }

            EditorGUILayout.EndScrollView();
        }

        private void Generate()
        {
            bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(ArenaGenerator.PrefabPath(settings)) != null;
            if (exists && !EditorUtility.DisplayDialog("Générateur d'arène", $"{ArenaGenerator.PrefabPath(settings)} existe déjà. Le remplacer ?", "Remplacer", "Annuler")) return;

            string error = ArenaGenerator.Generate(settings.Clone(), addToLoader, out var prefab);
            if (error != null)
            {
                EditorUtility.DisplayDialog("Générateur d'arène", error, "OK");
                return;
            }

            EditorGUIUtility.PingObject(prefab);
            MapValidator.Report(MapValidator.Validate(prefab), prefab.name);
        }

        private void DrawInfo(ArenaGeometry geometry)
        {
            if (geometry.Error != null) return;
            float area = Area(geometry);
            int players = settings.teams * settings.playersPerTeam;
            Vector2 half = geometry.HalfExtents();
            float cameraSize = Mathf.Max(half.x / (16f / 9f), half.y * Mathf.Sin(67f * Mathf.Deg2Rad));
            EditorGUILayout.LabelField(
                $"Terrain {2 * half.x:0.#} x {2 * half.y:0.#} · {area / players:0} u² par joueur ({FairnessSimulation.Percent(area / players / ReferenceAreaPerPlayer)} du 1v1 actuel) · zoom caméra pour tout voir ≈ {cameraSize:0.#}",
                EditorStyles.wordWrappedMiniLabel);
        }

        private static float Area(ArenaGeometry geometry)
        {
            float sum = 0f;
            var v = geometry.Vertices;
            for (int i = 0; i < v.Length; i++)
            {
                var a = v[i];
                var b = v[(i + 1) % v.Length];
                sum += a.x * b.z - b.x * a.z;
            }
            return Mathf.Abs(sum) * 0.5f;
        }

        private void DrawPreview(ArenaGeometry geometry)
        {
            var rect = GUILayoutUtility.GetRect(10f, 280f, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(rect, new Color(0.13f, 0.13f, 0.13f));
            if (geometry.Vertices.Any(v => float.IsNaN(v.x) || float.IsInfinity(v.x))) return;

            Vector2 half = geometry.HalfExtents();
            float scale = Mathf.Min(rect.width / (2f * half.x + 2f), rect.height / (2f * half.y + 2f));
            Vector3 Gui(Vector3 p) => new(rect.center.x + p.x * scale, rect.center.y - p.z * scale, 0f);

            Handles.BeginGUI();
            var outline = geometry.Vertices.Select(Gui).ToArray();
            Handles.color = new Color(0.55f, 0.36f, 0.34f);
            Handles.DrawAAConvexPolygon(outline);
            Handles.color = new Color(0.9f, 0.9f, 0.9f);
            Handles.DrawAAPolyLine(3f, outline.Concat(new[] { outline[0] }).ToArray());

            var s = geometry.Settings;
            for (int team = 0; team < geometry.TeamCount; team++)
            {
                int side = 2 * team;
                Vector3 middle = geometry.SideMiddle(side), tangent = geometry.Tangent(side), n = geometry.Normals[side];
                Vector3 halfGoal = tangent * (s.goalWidth * 0.5f);
                if (s.goalZoneDepth > 0f)
                {
                    Vector3 depth = n * s.goalZoneDepth;
                    Handles.color = new Color(0.5f, 0.5f, 0.5f);
                    // Dans l'embouchure du but, à partir de la face des murs
                    Handles.DrawAAConvexPolygon(Gui(middle - halfGoal), Gui(middle + halfGoal), Gui(middle + halfGoal + 2f * depth), Gui(middle - halfGoal + 2f * depth));
                }

                Handles.color = TeamColors[team % TeamColors.Length];
                Handles.DrawAAPolyLine(6f, Gui(middle - halfGoal), Gui(middle + halfGoal));

                Handles.color = TeamColors[team % TeamColors.Length];
                for (int i = 0; i < s.playersPerTeam; i++)
                {
                    Vector3 p = geometry.SpawnPoint(team, i);
                    float r = 0.35f;
                    Handles.DrawAAConvexPolygon(Gui(p + new Vector3(-r, 0, -r)), Gui(p + new Vector3(r, 0, -r)), Gui(p + new Vector3(r, 0, r)), Gui(p + new Vector3(-r, 0, r)));
                }
            }

            if (s.zoneDelimiters)
            {
                Handles.color = new Color(0.45f, 0.45f, 0.45f);
                if (geometry.TeamCount == 2)
                {
                    Vector3 t = geometry.Tangent(0);
                    Handles.DrawAAPolyLine(3f, Gui(-t * s.sideDistance), Gui(t * s.sideDistance));
                }
                else
                {
                    for (int side = 1; side < geometry.SideCount; side += 2)
                        Handles.DrawAAPolyLine(3f, Gui(Vector3.zero), Gui(geometry.Normals[side] * s.sideDistance));
                }
            }

            Handles.color = Color.white;
            float puck = 0.3f;
            Handles.DrawAAConvexPolygon(Gui(new Vector3(-puck, 0, 0)), Gui(new Vector3(0, 0, puck)), Gui(new Vector3(puck, 0, 0)), Gui(new Vector3(0, 0, -puck)));
            Handles.EndGUI();
        }
    }

    /// <summary>Fenêtre "Raccoon Strikers > Simulation d'équité"</summary>
    public class FairnessWindow : EditorWindow
    {
        [SerializeField] private FairnessSimulation.Settings settings = new();
        [SerializeField] private ArenaDefinition arena;
        private Vector2 _scroll;

        [MenuItem("Raccoon Strikers/Simulation d'équité", priority = 41)]
        public static void Open()
        {
            var window = GetWindow<FairnessWindow>("Équité");
            window.minSize = new Vector2(420f, 320f);
        }

        private void OnEnable() => FairnessSimulation.Finished += Repaint;
        private void OnDisable() => FairnessSimulation.Finished -= Repaint;

        private void OnInspectorUpdate()
        {
            if (FairnessSimulation.IsRunning) Repaint();
        }

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EditorGUILayout.HelpBox(
                "Joue une arène dans la scène ouverte, en bots contre bots (même niveau pour tous), en accéléré et sans effets, puis compare les équipes. " +
                "Les bots étant identiques, une équipe qui encaisse nettement plus que les autres révèle un déséquilibre de la map.",
                MessageType.Info);

            settings.minutes = EditorGUILayout.Slider("Durée de jeu (min)", settings.minutes, 1f, 30f);
            settings.speed = EditorGUILayout.Slider("Vitesse", settings.speed, 1f, 8f);
            settings.level = (Bot.BotLevel)EditorGUILayout.EnumPopup("Niveau des bots", settings.level);
            var placed = ArenaTools.PlacedArena();
            if (placed != null)
                EditorGUILayout.HelpBox($"{placed.name} est posée dans la scène : c'est elle qui est jouée.", MessageType.Info);
            else
            {
                if (arena == null) arena = ArenaTools.ChosenArena();
                arena = (ArenaDefinition)EditorGUILayout.ObjectField(new GUIContent("Arène", "Prefab d'arène à jouer (par défaut celle choisie dans l'ArenaLoader)"), arena, typeof(ArenaDefinition), false);
            }
            EditorGUILayout.LabelField($"≈ {settings.minutes * 60f / settings.speed:0} s réelles · plus c'est long, plus le verdict est fiable (visez 30+ buts)", EditorStyles.wordWrappedMiniLabel);

            if (FairnessSimulation.IsRunning)
            {
                var rect = GUILayoutUtility.GetRect(10f, 20f, GUILayout.ExpandWidth(true));
                EditorGUI.ProgressBar(rect, FairnessSimulation.Progress, $"Simulation… {FairnessSimulation.Progress:P0}");
                if (GUILayout.Button("Arrêter (résultat partiel)")) FairnessSimulation.Stop();
            }
            else
            {
                using (new EditorGUI.DisabledScope(Application.isPlaying))
                {
                    var played = placed != null ? placed : arena;
                    using (new EditorGUI.DisabledScope(played == null || (placed == null && ArenaTools.FindLoader() == null)))
                    {
                        if (GUILayout.Button($"Lancer ({(played != null ? played.name : "aucune arène")})", GUILayout.Height(30f)))
                            FairnessSimulation.Start(settings, placed != null ? null : arena);
                    }
                    if (placed == null && ArenaTools.FindLoader() == null)
                        EditorGUILayout.HelpBox("Ouvre la scène de jeu (celle qui a l'ArenaLoader) pour lancer la simulation.", MessageType.Warning);
                }
            }

            var result = FairnessSimulation.LastResult;
            if (result != null && !FairnessSimulation.IsRunning) DrawResult(result);
            EditorGUILayout.EndScrollView();
        }

        private static void DrawResult(FairnessSimulation.Result result)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField($"{result.arena} · {result.mode} · {result.date}", EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"{result.simulatedMinutes:0.#} min de jeu (bots {result.level}) · {result.goals} buts · {result.matchesFinished} match(s) terminé(s)" + (result.stoppedEarly ? " · arrêtée avant la fin" : ""), EditorStyles.miniLabel);

            float totalZone = Mathf.Max(0.001f, result.teams.Sum(t => t.zoneSeconds));
            using (new EditorGUILayout.HorizontalScope())
            {
                foreach (var header in new[] { "Équipe", "Marqués", "Encaissés", "CSC", "KO", "Zone" })
                    EditorGUILayout.LabelField(header, EditorStyles.miniBoldLabel, GUILayout.MinWidth(50f));
            }
            foreach (var team in result.teams)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(team.name, GUILayout.MinWidth(50f));
                    EditorGUILayout.LabelField(team.scored.ToString(), GUILayout.MinWidth(50f));
                    EditorGUILayout.LabelField(team.conceded.ToString(), GUILayout.MinWidth(50f));
                    EditorGUILayout.LabelField(team.ownGoals.ToString(), GUILayout.MinWidth(50f));
                    EditorGUILayout.LabelField(team.knockOuts.ToString(), GUILayout.MinWidth(50f));
                    EditorGUILayout.LabelField(FairnessSimulation.Percent(team.zoneSeconds / totalZone), GUILayout.MinWidth(50f));
                }
            }

            foreach (var line in result.verdict)
            {
                var type = line.StartsWith("DÉSÉQUILIBRÉ") ? MessageType.Error
                    : line.StartsWith("ÉQUILIBRÉ") ? MessageType.Info
                    : MessageType.Warning;
                EditorGUILayout.HelpBox(line, type);
            }

            if (!string.IsNullOrEmpty(result.reportPath))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Ouvrir le rapport")) EditorUtility.OpenWithDefaultApp(result.reportPath);
                    if (GUILayout.Button("Dossier des rapports")) EditorUtility.RevealInFinder(result.reportPath);
                }
            }
        }
    }
}

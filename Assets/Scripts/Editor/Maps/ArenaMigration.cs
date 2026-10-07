using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Assets.Scripts.Match;
using Assets.Scripts.Puck;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Assets.Scripts.EditorTools
{
    /// <summary>
    /// Passage à "une arène = un prefab complet" (match, palet et buts dans le prefab ; la scène choisit l'arène dans une liste) :
    /// - prefabs du dossier des arènes : ajoute le MatchController (mode d'après le nombre de buts et de points d'apparition)
    ///   et, s'il manque, l'ArenaDefinition (buts, point d'engagement) ;
    /// - scène : remplace l'ancien MatchController par un ArenaLoader (liste des arènes, celle qui était utilisée est choisie)
    ///   et un MatchHud (textes de score, temps, messages), puis retire l'arène posée dans la scène.
    /// Se lance toute seule quand l'ancien câblage est détecté. Idempotente.
    /// </summary>
    [InitializeOnLoad]
    public static class ArenaMigration
    {
        static ArenaMigration()
        {
            if (Application.isBatchMode) return;
            EditorSceneManager.sceneOpened += (scene, _) => AutoMigrate(scene);
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                for (int i = 0; i < SceneManager.sceneCount; i++) AutoMigrate(SceneManager.GetSceneAt(i));
            };
        }

        [MenuItem("Raccoon Strikers/Migrer vers les arènes (scène ouverte)", priority = 45)]
        public static void MigrateOpenScene()
        {
            var scene = SceneManager.GetActiveScene();
            Report(Migrate(scene, out bool sceneChanged), scene, sceneChanged, true);
        }

        private static void AutoMigrate(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded) return;
            if (LegacyControllers(scene).Count == 0 && !PrefabsToMigrate().Any()) return;
            Report(Migrate(scene, out bool sceneChanged), scene, sceneChanged, false);
        }

        /// <summary>Migre les prefabs d'arène puis la scène. Renvoie le compte rendu (vide si rien à faire).</summary>
        public static List<string> Migrate(Scene scene, out bool sceneChanged)
        {
            var log = new List<string>();
            MigrateArenaPrefabs(log);
            sceneChanged = scene.IsValid() && scene.isLoaded && MigrateScene(scene, log);
            if (sceneChanged) EditorSceneManager.MarkSceneDirty(scene);
            return log;
        }

        private static void Report(List<string> log, Scene scene, bool sceneChanged, bool always)
        {
            if (log.Count == 0)
            {
                if (always && !Application.isBatchMode) EditorUtility.DisplayDialog("Migration vers les arènes", "Rien à migrer.", "OK");
                return;
            }

            string text = string.Join("\n", log.Select(line => "• " + line));
            if (sceneChanged) text += $"\n\nScène {scene.name} modifiée : pense à la sauvegarder.";
            Debug.Log($"[Migration arènes]\n{text}");
            if (!Application.isBatchMode) EditorUtility.DisplayDialog("Migration vers les arènes", text, "OK");
        }

        #region Prefabs d'arène
        private static IEnumerable<string> PrefabsToMigrate() => ArenaTools.ArenaPrefabPaths().Where(path =>
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            return asset != null && asset.GetComponent<MatchController>() == null
                   && (asset.GetComponent<ArenaDefinition>() != null || asset.GetComponentInChildren<GoalTriggerNotifier>(true) != null);
        });

        private static void MigrateArenaPrefabs(List<string> log)
        {
            foreach (var path in PrefabsToMigrate().ToList())
            {
                string name = Path.GetFileNameWithoutExtension(path);
                using var scope = new PrefabUtility.EditPrefabContentsScope(path);
                var root = scope.prefabContentsRoot;
                var puck = root.GetComponentInChildren<PuckController>(true);

                var definition = root.GetComponent<ArenaDefinition>();
                if (definition == null)
                {
                    definition = root.AddComponent<ArenaDefinition>();
                    FillDefinition(definition, puck);
                    log.Add($"{name} : ArenaDefinition ajoutée ({definition.goals.Count} buts, rangés de gauche à droite ; engagement à la place du palet).");
                }

                int teams = Mathf.Max(2, definition.goals.Count);
                int players = Mathf.Max(1, definition.goals.Select(g => g.spawnPoints.Count).DefaultIfEmpty(1).Max());
                var mode = RaccoonStrikersSetup.EnsureMode(teams, players);

                var match = root.AddComponent<MatchController>();
                var serialized = new SerializedObject(match);
                serialized.FindProperty("mode").objectReferenceValue = mode;
                serialized.FindProperty("puck").objectReferenceValue = puck;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                log.Add($"{name} : MatchController ajouté (mode {mode.displayName}){(puck == null ? " — pas de palet dans le prefab !" : "")}.");
            }
        }

        /// <summary>Arène faite à la main sans ArenaDefinition : ses buts (GoalTriggerNotifier) et un point d'engagement à la place du palet</summary>
        private static void FillDefinition(ArenaDefinition definition, PuckController puck)
        {
            var root = definition.transform;
            definition.displayName = root.name;

            var spawn = new GameObject("PuckSpawn").transform;
            spawn.SetParent(root, false);
            spawn.position = puck != null ? puck.transform.position : root.position;
            definition.puckSpawn = spawn;

            foreach (var goal in root.GetComponentsInChildren<GoalTriggerNotifier>(true)
                         .Select(g => g.GetComponent<Collider>())
                         .Where(c => c != null)
                         .OrderBy(c => c.transform.position.x)
                         .ThenBy(c => c.transform.position.z))
                definition.goals.Add(new ArenaGoal { goal = goal });
        }
        #endregion

        #region Scène
        /// <summary>
        /// MatchController posé dans la scène, hors d'une arène : l'ancien câblage. Une ArenaDefinition vide à côté ne change rien :
        /// Unity l'ajoutait tout seul à l'ouverture de la scène pendant que le MatchController l'exigeait (RequireComponent).
        /// </summary>
        private static List<MatchController> LegacyControllers(Scene scene) => scene.GetRootGameObjects()
            .SelectMany(r => r.GetComponentsInChildren<MatchController>(true))
            .Where(IsLegacy)
            .ToList();

        public static bool IsLegacy(MatchController match) =>
            !match.TryGetComponent<ArenaDefinition>(out var definition) || (definition.IsEmpty && !PrefabUtility.IsPartOfPrefabInstance(definition));

        private static bool MigrateScene(Scene scene, List<string> log)
        {
            var legacy = LegacyControllers(scene);
            if (legacy.Count == 0) return false;

            foreach (var match in legacy)
            {
                var host = match.gameObject;
                var old = ReadLegacyFields(scene, match);
                var objects = old != null ? SceneObjectsByFileId(scene) : null;

                // Affichage : il reste dans la scène
                var hud = FindInScene<MatchHud>(scene);
                if (hud == null) hud = Undo.AddComponent<MatchHud>(host);
                if (old != null)
                {
                    var serializedHud = new SerializedObject(hud);
                    var texts = serializedHud.FindProperty("scoreTexts");
                    if (texts.arraySize == 0)
                    {
                        var resolved = old.ScoreTexts.Select(id => Resolve<Text>(objects, id)).ToList();
                        while (resolved.Count > 0 && resolved[^1] == null) resolved.RemoveAt(resolved.Count - 1);
                        foreach (var text in resolved)
                        {
                            texts.InsertArrayElementAtIndex(texts.arraySize);
                            texts.GetArrayElementAtIndex(texts.arraySize - 1).objectReferenceValue = text;
                        }
                    }
                    SetIfEmpty(serializedHud, "pointsCanvas", Resolve<CanvasGroup>(objects, old.PointsCanvas));
                    SetIfEmpty(serializedHud, "timerText", Resolve<Text>(objects, old.TimerText));
                    SetIfEmpty(serializedHud, "messageText", Resolve<Text>(objects, old.MessageText));
                    serializedHud.ApplyModifiedProperties();
                    log.Add(texts.arraySize > 0
                        ? $"{host.name} : MatchHud ajouté avec {texts.arraySize} texte(s) de score."
                        : $"{host.name} : MatchHud ajouté, sans texte de score retrouvé (scène déjà réenregistrée ?) : rebranche-les dessus.");
                }
                else log.Add($"{host.name} : MatchHud ajouté, ancien câblage illisible (scène jamais sauvegardée ?) : rebranche les textes de score dessus.");

                // Liste des arènes, avec celle qui était utilisée
                var loader = FindInScene<ArenaLoader>(scene);
                if (loader == null) loader = Undo.AddComponent<ArenaLoader>(host);
                RaccoonStrikersSetup.AddMissingToList(loader, "arenas", ArenaTools.ProjectArenas().Where(a => a.GetComponent<MatchController>() != null));
                var serializedMatch = new SerializedObject(match);
                var chosen = PreviousArena(scene, old, objects, serializedMatch.FindProperty("mode").objectReferenceValue as GameModeConfig);
                if (chosen != null) ArenaTools.AddToLoader(chosen, true, loader);
                log.Add($"{host.name} : ArenaLoader avec {loader.Arenas.Count} arène(s), arène jouée : {(loader.SelectedPrefab != null ? loader.SelectedPrefab.name : "aucune")}.");

                var botPrefab = serializedMatch.FindProperty("botPrefab").objectReferenceValue;
                if (botPrefab != null) log.Add($"Le prefab de bot {botPrefab.name} de l'ancien MatchController est à remettre sur le MatchController des arènes.");
                Undo.DestroyObjectImmediate(match);
                if (host.TryGetComponent<ArenaDefinition>(out var emptyDefinition)) Undo.DestroyObjectImmediate(emptyDefinition);
            }

            RemovePlacedArenas(scene, log);
            return true;
        }

        /// <summary>Arène utilisée avant la migration : ancien champ arenaDefinition, sinon arène posée dans la scène, sinon arène du même mode</summary>
        private static ArenaDefinition PreviousArena(Scene scene, LegacyFields old, Dictionary<ulong, Object> objects, GameModeConfig oldMode)
        {
            if (old != null && !string.IsNullOrEmpty(old.ArenaGuid))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(old.ArenaGuid));
                if (prefab != null && prefab.TryGetComponent<ArenaDefinition>(out var asset)) return asset;
            }

            var instance = old != null ? Resolve<ArenaDefinition>(objects, old.ArenaFileId) : null;
            var source = instance != null ? PrefabUtility.GetCorrespondingObjectFromSource(instance) : null;
            if (source != null) return source;
            source = scene.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<ArenaDefinition>(true))
                .Select(a => PrefabUtility.GetCorrespondingObjectFromSource(a))
                .FirstOrDefault(a => a != null);
            if (source != null) return source;

            return oldMode == null ? null : ArenaTools.ProjectArenas().FirstOrDefault(a =>
                a.TryGetComponent<MatchController>(out var match) && new SerializedObject(match).FindProperty("mode").objectReferenceValue == oldMode);
        }

        /// <summary>Retire les arènes posées dans la scène : l'ArenaLoader instancie celle de la liste (sauf modifications locales à ne pas perdre)</summary>
        private static void RemovePlacedArenas(Scene scene, List<string> log)
        {
            var placed = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<ArenaDefinition>(true)).ToList();
            foreach (var arena in placed)
            {
                var root = arena.gameObject;
                var source = PrefabUtility.GetCorrespondingObjectFromSource(root);
                if (source == null || !PrefabUtility.IsOutermostPrefabInstanceRoot(root))
                    log.Add($"{root.name} : arène posée dans la scène sans être un prefab, gardée (elle est jouée à la place de la liste).");
                else if (HasLocalChanges(root, source))
                    log.Add($"{root.name} : arène posée dans la scène avec des modifications locales, gardée (elle est jouée à la place de la liste). " +
                            "Applique ses modifications au prefab (Overrides > Apply All) puis supprime-la pour jouer l'arène choisie dans la liste.");
                else
                {
                    log.Add($"{root.name} : retirée de la scène (l'ArenaLoader instancie l'arène choisie au lancement).");
                    Undo.DestroyObjectImmediate(root);
                }
            }
        }

        private static bool HasLocalChanges(GameObject instance, GameObject source)
        {
            Transform t = instance.transform, s = source.transform;
            if (t.parent != null || t.localPosition != s.localPosition || t.localRotation != s.localRotation || t.localScale != s.localScale) return true;

            // Nom, activation et placement de la racine mis à part
            var modifications = PrefabUtility.GetPropertyModifications(instance) ?? Array.Empty<PropertyModification>();
            if (modifications.Any(m => m.target != source && m.target != s)) return true;
            return PrefabUtility.GetAddedComponents(instance).Count > 0 || PrefabUtility.GetRemovedComponents(instance).Count > 0
                   || PrefabUtility.GetAddedGameObjects(instance).Count > 0 || PrefabUtility.GetRemovedGameObjects(instance).Count > 0;
        }

        private static T FindInScene<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects().Select(r => r.GetComponentInChildren<T>(true)).FirstOrDefault(c => c != null);

        private static void SetIfEmpty(SerializedObject serialized, string property, Object value)
        {
            var field = serialized.FindProperty(property);
            if (value != null && field.objectReferenceValue == null) field.objectReferenceValue = value;
        }
        #endregion

        #region Lecture de l'ancien câblage
        /// <summary>Champs de l'ancien MatchController qui n'existent plus dans le code : relus dans le fichier de la scène</summary>
        private sealed class LegacyFields
        {
            public string ArenaGuid;
            public long ArenaFileId;
            public readonly List<long> ScoreTexts = new();
            public long PointsCanvas;
            public long TimerText;
            public long MessageText;
        }

        private static LegacyFields ReadLegacyFields(Scene scene, MatchController match)
        {
            if (string.IsNullOrEmpty(scene.path) || !File.Exists(scene.path)) return null;
            var id = GlobalObjectId.GetGlobalObjectIdSlow(match);
            if (id.targetObjectId == 0 || id.targetPrefabId != 0) return null;

            string yaml = File.ReadAllText(scene.path);
            var header = Regex.Match(yaml, $@"^--- !u!114 &{id.targetObjectId}\b[^\n]*\n", RegexOptions.Multiline);
            if (!header.Success) return null;
            int start = header.Index + header.Length;
            int end = yaml.IndexOf("\n--- ", start, StringComparison.Ordinal);
            string block = yaml.Substring(start, (end < 0 ? yaml.Length : end) - start);

            var fields = new LegacyFields
            {
                PointsCanvas = SceneFileId(block, "pointsCanvas"),
                TimerText = SceneFileId(block, "timerText"),
                MessageText = SceneFileId(block, "messageText"),
            };
            var arena = Reference(block, "arenaDefinition");
            if (arena.Success)
            {
                fields.ArenaFileId = arena.Groups[2].Success ? 0 : long.Parse(arena.Groups[1].Value);
                fields.ArenaGuid = arena.Groups[2].Success ? arena.Groups[2].Value : null;
            }
            foreach (System.Text.RegularExpressions.Match text in Regex.Matches(block, @"^\s+scoreText: \{fileID: (-?\d+)", RegexOptions.Multiline))
                fields.ScoreTexts.Add(long.Parse(text.Groups[1].Value));
            return fields;
        }

        private static System.Text.RegularExpressions.Match Reference(string block, string key) =>
            Regex.Match(block, $@"^\s+{key}: \{{fileID: (-?\d+)(?:, guid: ([0-9a-f]{{32}}))?", RegexOptions.Multiline);

        private static long SceneFileId(string block, string key)
        {
            var reference = Reference(block, key);
            return reference.Success && !reference.Groups[2].Success ? long.Parse(reference.Groups[1].Value) : 0;
        }

        /// <summary>Objets de la scène par identifiant dans le fichier (objets d'instances de prefab compris)</summary>
        private static Dictionary<ulong, Object> SceneObjectsByFileId(Scene scene)
        {
            var objects = scene.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<Transform>(true))
                .SelectMany(t => t.GetComponents<Component>().Where(c => c != null).Cast<Object>().Prepend(t.gameObject))
                .ToArray();
            var ids = new GlobalObjectId[objects.Length];
            GlobalObjectId.GetGlobalObjectIdsSlow(objects, ids);

            var map = new Dictionary<ulong, Object>();
            for (int i = 0; i < objects.Length; i++)
            {
                var id = ids[i];
                ulong fileId = id.targetPrefabId == 0 ? id.targetObjectId : (id.targetObjectId ^ id.targetPrefabId) & 0x7FFFFFFFFFFFFFFFUL;
                map.TryAdd(fileId, objects[i]);
            }
            return map;
        }

        private static T Resolve<T>(Dictionary<ulong, Object> objects, long fileId) where T : Component
        {
            if (objects == null || fileId == 0 || !objects.TryGetValue(unchecked((ulong)fileId), out var found)) return null;
            return found switch
            {
                T component => component,
                GameObject go => go.GetComponent<T>(),
                Component other => other.GetComponent<T>(),
                _ => null,
            };
        }
        #endregion
    }
}

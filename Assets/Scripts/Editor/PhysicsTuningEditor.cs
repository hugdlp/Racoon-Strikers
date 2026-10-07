using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Player;
using Assets.Scripts.Puck;
using Assets.Scripts.Tuning;
using UnityEditor;
using UnityEngine;

namespace Assets.Scripts.EditorTools
{
    [CustomEditor(typeof(PhysicsTuning))]
    public class PhysicsTuningEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            var tuning = (PhysicsTuning)target;

            EditorGUILayout.HelpBox(
                "Ligne cochée : la valeur de cette config remplace celle d'origine (prefab / scène).\n" +
                "Ligne décochée : la valeur d'origine est gardée. Tout décoché = physique inchangée.\n" +
                "Les modifications s'appliquent en direct en jeu et restent dans l'asset.",
                MessageType.Info);

            if (Application.isPlaying)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    bool active = PhysicsTuning.Active == tuning;
                    EditorGUILayout.LabelField(active ? "● Config active" : "○ Config inactive", EditorStyles.boldLabel);
                    if (!active && GUILayout.Button("Activer", GUILayout.Width(80f))) Activate(tuning);
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Tout cocher")) SetAllEnabled(tuning, true);
                if (GUILayout.Button("Tout décocher")) SetAllEnabled(tuning, false);
                if (GUILayout.Button(new GUIContent("Lire les valeurs d'origine",
                        "Copie dans la config les valeurs actuelles du jeu (en jeu : objets présents ; sinon scène ouverte, puis prefabs). Les cases ne changent pas.")))
                    ReadOrigins(tuning);
            }
            if (GUILayout.Button(new GUIContent("Importer un JSON (réglages sauvegardés en jeu)…",
                    "Reprend dans cet asset une config sauvegardée depuis le panneau F1 (build ou éditeur)")))
                ImportJson(tuning);

            int enabledCount = PhysicsTuning.Fields.Count(f => f.Get(tuning).enabled);
            EditorGUILayout.LabelField($"{enabledCount} réglage(s) coché(s) sur {PhysicsTuning.Fields.Count}", EditorStyles.miniLabel);
            EditorGUILayout.Space();

            DrawDefaultInspector();
        }

        private static void ImportJson(PhysicsTuning tuning)
        {
            string folder = PhysicsTuningController.SaveFolder;
            string path = EditorUtility.OpenFilePanel("Importer des réglages physiques", System.IO.Directory.Exists(folder) ? folder : "", "json");
            if (string.IsNullOrEmpty(path)) return;

            Undo.RecordObject(tuning, "Importer des réglages");
            string assetName = tuning.name;
            JsonUtility.FromJsonOverwrite(System.IO.File.ReadAllText(path), tuning);
            tuning.name = assetName;
            Commit(tuning);
            Debug.Log($"[Réglages physiques] {path} importé dans {AssetDatabase.GetAssetPath(tuning)}");
        }

        private static void Activate(PhysicsTuning tuning)
        {
            var controller = Object.FindAnyObjectByType<PhysicsTuningController>();
            if (controller != null) controller.SetConfig(tuning);
            else PhysicsTuning.SetActive(tuning);
        }

        private static void SetAllEnabled(PhysicsTuning tuning, bool enabled)
        {
            Undo.RecordObject(tuning, enabled ? "Tout cocher" : "Tout décocher");
            foreach (var field in PhysicsTuning.Fields)
            {
                var value = field.Get(tuning);
                value.enabled = enabled;
                field.Set(tuning, value);
            }
            Commit(tuning);
        }

        private static void ReadOrigins(PhysicsTuning tuning)
        {
            Undo.RecordObject(tuning, "Lire les valeurs d'origine");
            var origins = PhysicsTuningOrigins.Collect();
            foreach (var field in PhysicsTuning.Fields)
            {
                if (!origins.TryGetValue(field.Name, out float origin)) continue;
                var value = field.Get(tuning);
                value.value = origin;
                field.Set(tuning, value);
            }
            Commit(tuning);
        }

        private static void Commit(PhysicsTuning tuning)
        {
            EditorUtility.SetDirty(tuning);
            if (Application.isPlaying && PhysicsTuning.Active == tuning) PhysicsTuning.NotifyChanged();
        }
    }

    /// <summary>
    /// Valeurs d'origine des réglages physiques : en jeu, celles remontées par les objets ;
    /// hors jeu, celles des objets de la scène ouverte (palet : celui de l'arène choisie), à défaut celles des prefabs.
    /// </summary>
    public static class PhysicsTuningOrigins
    {
        public static Dictionary<string, float> Collect()
        {
            var values = new Dictionary<string, float>();

            if (Application.isPlaying)
            {
                foreach (var field in PhysicsTuning.Fields)
                    if (PhysicsTuning.TryGetOrigin(field.Name, out float origin)) values[field.Name] = origin;
                return values;
            }

            var player = Object.FindAnyObjectByType<PlayerController>();
            if (player == null) player = FindPrefabComponent<PlayerController>();
            if (player != null) Add(values, player.CreateTuningBindings());

            // Le palet est dans les arènes : celui de l'arène jouée par la scène ouverte
            var puck = ArenaTools.TemplatePuck();
            if (puck == null) puck = FindPrefabComponent<PuckController>();
            if (puck != null) Add(values, puck.CreateTuningBindings());

            values[nameof(PhysicsTuning.physicsRate)] = 1f / Time.fixedDeltaTime;
            return values;
        }

        private static void Add(Dictionary<string, float> values, IEnumerable<TuningBinding> bindings)
        {
            foreach (var binding in bindings) values[binding.Name] = binding.Origin;
        }

        private static T FindPrefabComponent<T>() where T : Component
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                // Les assets tiers contiennent des milliers de prefabs : inutile de les charger
                if (path.StartsWith("Assets/Epic Toon FX/") || path.StartsWith("Assets/Feel/")) continue;

                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab != null && prefab.TryGetComponent<T>(out var component)) return component;
            }
            return null;
        }
    }
}

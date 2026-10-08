using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Assets.Scripts.Tuning
{
    /// <summary>
    /// Choisit la config de réglages physiques active dans la scène et applique les réglages "monde".
    /// En jeu : panneau de réglage (F1 ou ²) et passage à la config suivante (F2).
    /// Les réglages modifiés en jeu peuvent être sauvegardés (JSON) : un build les recharge au lancement.
    /// Sans config (ou config tout décochée), la physique reste celle des prefabs / de la scène.
    /// </summary>
    public class PhysicsTuningController : MonoBehaviour
    {
        [Tooltip("Config appliquée. Vide = valeurs d'origine. Peut être changée en jeu")]
        [SerializeField] private PhysicsTuning activeConfig;

        [Tooltip("Configs entre lesquelles basculer en jeu (raccourci et panneau). C'est cette liste qu'un build embarque")]
        [SerializeField] private List<PhysicsTuning> presets = new();

        [Tooltip("Éditeur : la liste suit automatiquement toutes les configs du projet (pensez à sauvegarder la scène pour qu'un build les ait)")]
        [SerializeField] private bool includeAllProjectConfigs = true;

        [Header("En jeu")]
        [Tooltip("Ouvre / ferme le panneau de réglage")]
        [SerializeField] private Key togglePanelKey = Key.F1;
        [Tooltip("Touche alternative pour le panneau : ² sur un clavier AZERTY (sur beaucoup de portables, F1 demande Fn)")]
        [SerializeField] private Key togglePanelKeyAlt = Key.Backquote;
        [Tooltip("Passe à la config suivante de la liste")]
        [SerializeField] private Key nextPresetKey = Key.F2;
        [SerializeField] private bool showPanelOnStart;

        private TuningBinding[] _world;
        private float _originalFixedDeltaTime;
        private PhysicsTuningPanel _panel;
        private string _toast;
        private float _toastUntil;
        private readonly Dictionary<PhysicsTuning, string> _originals = new();

        public PhysicsTuning ActiveConfig => activeConfig;
        /// <summary>Configs proposées en jeu (menu d'avant-match, F2)</summary>
        public IReadOnlyList<PhysicsTuning> Presets => presets;
        public Key TogglePanelKey => togglePanelKey;
        public Key TogglePanelKeyAlt => togglePanelKeyAlt;
        public Key NextPresetKey => nextPresetKey;

        /// <summary>Dossier des réglages sauvegardés depuis le panneau (partagé par l'éditeur et les builds)</summary>
        public static string SaveFolder => Path.Combine(Application.persistentDataPath, "Reglages physiques");
        public static string SavePath(PhysicsTuning config) => Path.Combine(SaveFolder, config.name + ".json");

        void Awake()
        {
            _originalFixedDeltaTime = Time.fixedDeltaTime;
            float originalRate = 1f / _originalFixedDeltaTime;
            _world = new[]
            {
                // Retour exact au pas d'origine quand le réglage revient à sa valeur d'origine
                new TuningBinding(nameof(PhysicsTuning.physicsRate),
                    () => 1f / Time.fixedDeltaTime,
                    v => Time.fixedDeltaTime = v == originalRate ? _originalFixedDeltaTime : 1f / Mathf.Max(v, 1f)),
            };
            TuningBinding.ReportOrigins(_world);

            _panel = new PhysicsTuningPanel(this) { Visible = showPanelOnStart };
#if UNITY_EDITOR
            if (includeAllProjectConfigs) AddProjectConfigs();
#endif
            SnapshotAndLoadSaves();
            PhysicsTuning.Changed += ApplyWorld;
            PhysicsTuning.SetActive(activeConfig);
        }

        void OnDestroy()
        {
            PhysicsTuning.Changed -= ApplyWorld;
            // Time.fixedDeltaTime est global : on le rend tel qu'on l'a trouvé
            Time.fixedDeltaTime = _originalFixedDeltaTime;
            if (PhysicsTuning.Active == activeConfig) PhysicsTuning.SetActive(null);
        }

        void OnValidate()
        {
            // Config glissée dans l'inspecteur pendant le jeu
            if (Application.isPlaying)
            {
                if (_world != null && PhysicsTuning.Active != activeConfig) PhysicsTuning.SetActive(activeConfig);
                return;
            }
#if UNITY_EDITOR
            if (includeAllProjectConfigs) UnityEditor.EditorApplication.delayCall += SyncPresetsWithProject;
#endif
        }

#if UNITY_EDITOR
        private void AddProjectConfigs()
        {
            var found = new List<PhysicsTuning>();
            foreach (var guid in UnityEditor.AssetDatabase.FindAssets("t:" + nameof(PhysicsTuning)))
            {
                var config = UnityEditor.AssetDatabase.LoadAssetAtPath<PhysicsTuning>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                if (config != null && !presets.Contains(config)) found.Add(config);
            }
            found.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            presets.AddRange(found);
        }

        // Hors jeu : la liste enregistrée dans la scène suit les configs du projet, pour qu'un build les embarque toutes
        private void SyncPresetsWithProject()
        {
            if (this == null || Application.isPlaying || UnityEditor.EditorUtility.IsPersistent(this)) return;
            presets.RemoveAll(p => p == null);
            int before = presets.Count;
            AddProjectConfigs();
            if (presets.Count == before) return;
            UnityEditor.EditorUtility.SetDirty(this);
            if (gameObject.scene.IsValid()) UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
        }
#endif

        #region Sauvegarde
        private IEnumerable<PhysicsTuning> AllConfigs() => presets.Append(activeConfig).Where(c => c != null).Distinct();

        /// <summary>Mémorise les valeurs livrées (pour "Annuler les modifs") ; dans un build, recharge les réglages sauvegardés</summary>
        private void SnapshotAndLoadSaves()
        {
            foreach (var config in AllConfigs())
            {
                if (_originals.ContainsKey(config)) continue;
                _originals[config] = JsonUtility.ToJson(config);
#if !UNITY_EDITOR
                // Dans l'éditeur l'asset fait foi (les modifs y restent) ; dans un build, la sauvegarde remplace les valeurs livrées
                string path = SavePath(config);
                if (!File.Exists(path)) continue;
                try
                {
                    JsonUtility.FromJsonOverwrite(File.ReadAllText(path), config);
                    Debug.Log($"[Réglages physiques] {config.name} : réglages sauvegardés rechargés ({path})");
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[Réglages physiques] Sauvegarde illisible, ignorée : {path}\n{e.Message}");
                }
#endif
            }
        }

        public bool HasSave(PhysicsTuning config) => config != null && File.Exists(SavePath(config));

        public void SaveActive()
        {
            var config = PhysicsTuning.Active;
            if (config == null) return;
            try
            {
                Directory.CreateDirectory(SaveFolder);
                File.WriteAllText(SavePath(config), JsonUtility.ToJson(config, true));
                ShowToast($"Sauvegardé : {config.name}");
            }
            catch (Exception e)
            {
                ShowToast("Sauvegarde impossible (voir le log)");
                Debug.LogWarning($"[Réglages physiques] {e.Message}");
            }
        }

        /// <summary>Revient aux valeurs du lancement et supprime la sauvegarde de la config active</summary>
        public void RevertActive()
        {
            var config = PhysicsTuning.Active;
            if (config == null) return;
            if (_originals.TryGetValue(config, out string json)) JsonUtility.FromJsonOverwrite(json, config);
            try
            {
                if (File.Exists(SavePath(config))) File.Delete(SavePath(config));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Réglages physiques] {e.Message}");
            }
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(config);
#endif
            PhysicsTuning.NotifyChanged();
            ShowToast($"{config.name} : valeurs du lancement restaurées");
        }

        public void OpenSaveFolder()
        {
            Directory.CreateDirectory(SaveFolder);
            Application.OpenURL("file:///" + SaveFolder.Replace('\\', '/'));
        }
        #endregion

        private void ApplyWorld() => TuningBinding.ApplyAll(_world, PhysicsTuning.Active);

        public void SetConfig(PhysicsTuning config)
        {
            activeConfig = config;
            PhysicsTuning.SetActive(config);
            ShowToast($"Physique : {(config != null ? config.name : "valeurs d'origine")}");
        }

        public void NextPreset() => StepPreset(1);
        public void PreviousPreset() => StepPreset(-1);

        private void StepPreset(int step)
        {
            if (presets.Count == 0) return;
            int index = presets.IndexOf(activeConfig);
            index = index < 0 ? 0 : (index + step + presets.Count) % presets.Count;
            SetConfig(presets[index]);
        }

        private void ShowToast(string message)
        {
            _toast = message;
            _toastUntil = Time.unscaledTime + 2f;
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (Pressed(keyboard, togglePanelKey) || Pressed(keyboard, togglePanelKeyAlt)) _panel.Visible = !_panel.Visible;
            if (Pressed(keyboard, nextPresetKey)) NextPreset();
        }

        private static bool Pressed(Keyboard keyboard, Key key) => key != Key.None && keyboard[key].wasPressedThisFrame;

        void OnGUI()
        {
            // Taille lisible quelle que soit la résolution (référence 1080p)
            float scale = Mathf.Max(1f, Screen.height / 1080f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float width = Screen.width / scale;
            float height = Screen.height / scale;

            if (_panel.Visible) _panel.Draw(height);

            if (Time.unscaledTime < _toastUntil)
                GUI.Box(new Rect(width * 0.5f - 180f, 12f, 360f, 28f), _toast);
        }
    }
}

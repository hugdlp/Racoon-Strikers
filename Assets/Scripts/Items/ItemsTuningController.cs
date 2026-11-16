using System;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Assets.Scripts.Items
{
    /// <summary>
    /// Config des objets en cours (asset Resources « Objets ») et réglage en jeu :
    /// F5 ouvre le panneau, F6 remplit les jauges (un objet apparaît dans chaque camp).
    /// Comme la physique et la caméra, les réglages se sauvegardent en JSON et un build les recharge.
    /// Créé automatiquement au lancement s'il n'est pas dans la scène.
    /// </summary>
    public class ItemsTuningController : MonoBehaviour
    {
        public static ItemsTuningController Instance { get; private set; }

        [Tooltip("Config des objets. Vide = asset Resources « Objets », sinon valeurs du code")]
        [SerializeField] private ItemsConfig config;
        [SerializeField] private Key togglePanelKey = Key.F5;
        [Tooltip("Test : remplit les jauges de toutes les équipes")]
        [SerializeField] private Key fillGaugesKey = Key.F6;

        private static ItemsConfig _fallback;
        private ItemsTuningPanel _panel;
        private string _originalJson;
        private string _toast;
        private float _toastUntil;

        /// <summary>Config active (jamais null)</summary>
        public static ItemsConfig Config
        {
            get
            {
                if (Instance != null && Instance.config != null) return Instance.config;
                if (_fallback == null) _fallback = Resources.Load<ItemsConfig>(ItemsConfig.ResourceName);
                if (_fallback == null) _fallback = ItemsConfig.CreateDefault();
                return _fallback;
            }
        }

        public Key TogglePanelKey => togglePanelKey;
        public Key FillGaugesKey => fillGaugesKey;
        public static string SaveFolder => Path.Combine(Application.persistentDataPath, "Reglages objets");
        public static string SavePath(ItemsConfig itemsConfig) => Path.Combine(SaveFolder, itemsConfig.name + ".json");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            _fallback = null;
            if (FindAnyObjectByType<ItemsTuningController>() != null) return;
            new GameObject("Objets (réglages)").AddComponent<ItemsTuningController>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            if (config == null) config = Config;
            _panel = new ItemsTuningPanel(this);
            _originalJson = JsonUtility.ToJson(config);
#if !UNITY_EDITOR
            LoadSave();
#endif
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (togglePanelKey != Key.None && keyboard[togglePanelKey].wasPressedThisFrame) _panel.Visible = !_panel.Visible;
            if (fillGaugesKey != Key.None && keyboard[fillGaugesKey].wasPressedThisFrame) FillGauges();
        }

        public void FillGauges()
        {
            if (ItemSpawner.Active == null)
            {
                ShowToast("Pas de match en cours");
                return;
            }
            ItemSpawner.Active.FillAllGauges();
            ShowToast("Jauges remplies : un objet apparaît dans chaque camp");
        }

        /// <summary>Un réglage a changé dans le panneau</summary>
        public void NotifyEdited()
        {
#if UNITY_EDITOR
            // Dans l'éditeur, les réglages faits en jeu sont gardés dans l'asset
            UnityEditor.EditorUtility.SetDirty(config);
#endif
        }

        #region Sauvegarde
        private void LoadSave()
        {
            string path = SavePath(config);
            if (!File.Exists(path)) return;
            try
            {
                JsonUtility.FromJsonOverwrite(File.ReadAllText(path), config);
                Debug.Log($"[Objets] Réglages sauvegardés rechargés ({path})");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Objets] Sauvegarde illisible, ignorée : {path}\n{e.Message}");
            }
        }

        public bool HasSave() => File.Exists(SavePath(config));

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(SaveFolder);
                File.WriteAllText(SavePath(config), JsonUtility.ToJson(config, true));
                ShowToast($"Sauvegardé : {SavePath(config)}");
            }
            catch (Exception e)
            {
                ShowToast("Sauvegarde impossible (voir le log)");
                Debug.LogWarning($"[Objets] {e.Message}");
            }
        }

        /// <summary>Revient aux valeurs du lancement et supprime la sauvegarde</summary>
        public void Revert()
        {
            JsonUtility.FromJsonOverwrite(_originalJson, config);
            try
            {
                if (File.Exists(SavePath(config))) File.Delete(SavePath(config));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Objets] {e.Message}");
            }
            NotifyEdited();
            ShowToast("Objets : valeurs du lancement restaurées");
        }

        public void OpenSaveFolder()
        {
            Directory.CreateDirectory(SaveFolder);
            Application.OpenURL("file:///" + SaveFolder.Replace('\\', '/'));
        }
        #endregion

        private void ShowToast(string message)
        {
            _toast = message;
            _toastUntil = Time.unscaledTime + 2f;
        }

        void OnGUI()
        {
            float scale = Mathf.Max(1f, Screen.height / 1080f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float width = Screen.width / scale;
            float height = Screen.height / scale;

            if (_panel.Visible) _panel.Draw(config, width, height);
            if (Time.unscaledTime < _toastUntil)
                GUI.Box(new Rect(width * 0.5f - 220f, 78f, 440f, 28f), _toast);
        }
    }
}

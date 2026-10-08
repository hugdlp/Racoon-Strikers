using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Assets.Scripts.CameraRig
{
    /// <summary>
    /// Choisit le profil de caméra appliqué à la MatchCamera et permet de le régler en jeu :
    /// F4 passe au profil suivant, F3 ouvre le panneau (mélange des presets + tous les réglages).
    /// Comme les réglages physiques, les profils modifiés en jeu se sauvegardent en JSON (rechargés dans un build).
    /// </summary>
    public class CameraTuningController : MonoBehaviour
    {
        /// <summary>Un choix de caméra : la caméra telle que réglée dans la scène (profil null), un preset ou le mélange</summary>
        public sealed class Entry
        {
            public string Name;
            public CameraProfile Profile;
            public CameraProfileData Data;
            public bool IsScene => Profile == null;
        }

        public static CameraTuningController Instance { get; private set; }

        [Tooltip("Profil appliqué au lancement. Vide = caméra telle que réglée dans la scène")]
        [SerializeField] private CameraProfile activeProfile;
        [Tooltip("Caméras de référence (Mario Strikers, Boomerang Fu, Brawl Stars...) : F4 passe de l'une à l'autre, le mélange les combine")]
        [SerializeField] private List<CameraProfile> presets = new();
        [Tooltip("Profil qui reçoit le mélange des presets (sliders du panneau)")]
        [SerializeField] private CameraProfile mixProfile;

        [Header("En jeu")]
        [Tooltip("Ouvre / ferme le panneau de réglage de la caméra")]
        [SerializeField] private Key togglePanelKey = Key.F3;
        [Tooltip("Passe au profil suivant (scène, presets, mélange)")]
        [SerializeField] private Key nextProfileKey = Key.F4;
        [SerializeField] private bool showPanelOnStart;

        private MatchCamera _camera;
        private CameraProfileData _sceneData;
        private List<Entry> _entries;
        private CameraTuningPanel _panel;
        private string _toast;
        private float _toastUntil;
        private bool _started;
        private readonly Dictionary<CameraProfile, string> _originals = new();

        public Key TogglePanelKey => togglePanelKey;
        public Key NextProfileKey => nextProfileKey;
        public IReadOnlyList<CameraProfile> Presets => presets;
        public CameraProfile MixProfile => mixProfile;
        public CameraProfile ActiveProfile => activeProfile;
        public bool IsMixActive => mixProfile != null && activeProfile == mixProfile;
        public bool PanelVisible
        {
            get => _panel != null && _panel.Visible;
            set { if (_panel != null) _panel.Visible = value; }
        }

        /// <summary>Dossier des profils sauvegardés depuis le panneau (partagé par l'éditeur et les builds)</summary>
        public static string SaveFolder => Path.Combine(Application.persistentDataPath, "Reglages camera");
        public static string SavePath(CameraProfile profile) => Path.Combine(SaveFolder, profile.name + ".json");

        /// <summary>Choix possibles : la caméra de la scène, les presets, le mélange</summary>
        public IReadOnlyList<Entry> Entries
        {
            get
            {
                if (_entries == null) BuildEntries();
                return _entries;
            }
        }

        public Entry ActiveEntry => Entries.FirstOrDefault(e => e.Profile == activeProfile) ?? Entries[0];
        public string ActiveName => ActiveEntry.Name;
        /// <summary>Réglages en cours (ceux du profil actif, ou ceux capturés sur la scène)</summary>
        public CameraProfileData ActiveData => ActiveEntry.Data;

        void Awake()
        {
            Instance = this;
            _panel = new CameraTuningPanel(this) { Visible = showPanelOnStart };
        }

        void Start()
        {
            // Après tous les Awake : la MatchCamera a lu son point de vue dans la scène
            _camera = GetComponent<MatchCamera>();
            if (_camera == null) _camera = MatchCamera.Main != null ? MatchCamera.Main : FindAnyObjectByType<MatchCamera>();
            if (_camera == null)
            {
                Debug.LogWarning("[Caméra] Pas de MatchCamera dans la scène : les profils de caméra ne s'appliquent pas.", this);
                enabled = false;
                return;
            }

            _sceneData = _camera.Capture();
            _entries = null; // la liste a pu être construite avant la capture (menu)
            EnsureMixWeights();
            SnapshotAndLoadSaves();
            _started = true;
            ApplyActive();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void BuildEntries()
        {
            _entries = new List<Entry> { new() { Name = "Caméra de la scène", Data = _sceneData ?? new CameraProfileData() } };
            foreach (var preset in presets.Where(p => p != null))
                _entries.Add(new Entry { Name = preset.DisplayName, Profile = preset, Data = preset.data });
            if (mixProfile != null && !presets.Contains(mixProfile))
                _entries.Add(new Entry { Name = mixProfile.DisplayName, Profile = mixProfile, Data = mixProfile.data });
        }

        private void EnsureMixWeights()
        {
            if (mixProfile == null) return;
            while (mixProfile.mixWeights.Count < presets.Count) mixProfile.mixWeights.Add(0f);
            if (mixProfile.mixWeights.Count > presets.Count) mixProfile.mixWeights.RemoveRange(presets.Count, mixProfile.mixWeights.Count - presets.Count);
        }

        #region Choix du profil
        public void Activate(CameraProfile profile)
        {
            activeProfile = profile;
            ApplyActive();
            ShowToast($"Caméra : {ActiveName}");
        }

        public void ActivateEntry(int index)
        {
            if (index < 0 || index >= Entries.Count) return;
            Activate(Entries[index].Profile);
        }

        public void NextProfile() => StepProfile(1);
        public void PreviousProfile() => StepProfile(-1);

        private void StepProfile(int step)
        {
            int count = Entries.Count;
            int index = _entries.IndexOf(ActiveEntry);
            ActivateEntry((index + step + count) % count);
        }

        /// <summary>Applique les réglages du profil actif à la caméra (après une modification aussi)</summary>
        public void ApplyActive()
        {
            if (!_started) return;
            _camera.Apply(ActiveData);
        }

        /// <summary>Un réglage du profil actif a changé dans le panneau</summary>
        public void NotifyEdited()
        {
            ApplyActive();
#if UNITY_EDITOR
            // Dans l'éditeur, les réglages faits en jeu sont gardés dans l'asset
            if (activeProfile != null) UnityEditor.EditorUtility.SetDirty(activeProfile);
#endif
        }
        #endregion

        #region Mélange
        public float GetMixWeight(int presetIndex) =>
            mixProfile != null && presetIndex < mixProfile.mixWeights.Count ? mixProfile.mixWeights[presetIndex] : 0f;

        /// <summary>Change le poids d'un preset dans le mélange, recalcule le mélange et l'active</summary>
        public void SetMixWeight(int presetIndex, float weight)
        {
            if (mixProfile == null || presetIndex < 0 || presetIndex >= presets.Count) return;
            EnsureMixWeights();
            mixProfile.mixWeights[presetIndex] = Mathf.Clamp01(weight);
            Remix();
        }

        /// <summary>Recalcule le profil de mélange d'après les poids, puis l'active</summary>
        public void Remix()
        {
            if (mixProfile == null) return;
            EnsureMixWeights();
            var datas = presets.Select(p => p != null ? p.data : new CameraProfileData()).ToList();
            mixProfile.data.CopyFrom(CameraProfileData.Blend(datas, mixProfile.mixWeights));
            if (activeProfile != mixProfile) Activate(mixProfile);
            else ApplyActive();
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(mixProfile);
#endif
        }

        /// <summary>Part du profil actif pour le mélange (ses réglages copiés, poids remis à zéro) et l'active</summary>
        public void CopyActiveToMix()
        {
            if (mixProfile == null || activeProfile == mixProfile) return;
            mixProfile.data.CopyFrom(ActiveData);
            EnsureMixWeights();
            for (int i = 0; i < mixProfile.mixWeights.Count; i++) mixProfile.mixWeights[i] = presets[i] == activeProfile ? 1f : 0f;
            Activate(mixProfile);
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(mixProfile);
#endif
        }
        #endregion

        #region Sauvegarde
        private IEnumerable<CameraProfile> AllProfiles() => presets.Append(mixProfile).Append(activeProfile).Where(p => p != null).Distinct();

        /// <summary>Mémorise les valeurs livrées (pour "Annuler les modifs") ; dans un build, recharge les profils sauvegardés</summary>
        private void SnapshotAndLoadSaves()
        {
            foreach (var profile in AllProfiles())
            {
                if (_originals.ContainsKey(profile)) continue;
                _originals[profile] = JsonUtility.ToJson(profile);
#if !UNITY_EDITOR
                string path = SavePath(profile);
                if (!File.Exists(path)) continue;
                try
                {
                    JsonUtility.FromJsonOverwrite(File.ReadAllText(path), profile);
                    Debug.Log($"[Caméra] {profile.name} : profil sauvegardé rechargé ({path})");
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[Caméra] Sauvegarde illisible, ignorée : {path}\n{e.Message}");
                }
#endif
            }
        }

        public bool HasSave(CameraProfile profile) => profile != null && File.Exists(SavePath(profile));

        public void SaveActive()
        {
            if (activeProfile == null) return;
            try
            {
                Directory.CreateDirectory(SaveFolder);
                File.WriteAllText(SavePath(activeProfile), JsonUtility.ToJson(activeProfile, true));
                ShowToast($"Sauvegardé : {activeProfile.name}");
            }
            catch (Exception e)
            {
                ShowToast("Sauvegarde impossible (voir le log)");
                Debug.LogWarning($"[Caméra] {e.Message}");
            }
        }

        /// <summary>Revient aux valeurs du lancement et supprime la sauvegarde du profil actif</summary>
        public void RevertActive()
        {
            if (activeProfile == null)
            {
                ShowToast("La caméra de la scène n'a pas de sauvegarde");
                return;
            }
            if (_originals.TryGetValue(activeProfile, out string json)) JsonUtility.FromJsonOverwrite(json, activeProfile);
            try
            {
                if (File.Exists(SavePath(activeProfile))) File.Delete(SavePath(activeProfile));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Caméra] {e.Message}");
            }
            EnsureMixWeights();
            NotifyEdited();
            ShowToast($"{activeProfile.name} : valeurs du lancement restaurées");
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

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (togglePanelKey != Key.None && keyboard[togglePanelKey].wasPressedThisFrame) _panel.Visible = !_panel.Visible;
            if (nextProfileKey != Key.None && keyboard[nextProfileKey].wasPressedThisFrame) NextProfile();
        }

        void OnGUI()
        {
            if (!_started) return;
            // Taille lisible quelle que soit la résolution (référence 1080p)
            float scale = Mathf.Max(1f, Screen.height / 1080f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float width = Screen.width / scale;
            float height = Screen.height / scale;

            if (_panel.Visible) _panel.Draw(width, height);

            // Sous le toast des réglages physiques
            if (Time.unscaledTime < _toastUntil)
                GUI.Box(new Rect(width * 0.5f - 180f, 44f, 360f, 28f), _toast);
        }
    }
}

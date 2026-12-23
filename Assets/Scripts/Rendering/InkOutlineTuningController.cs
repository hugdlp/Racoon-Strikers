using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Assets.Scripts.Rendering
{
    /// <summary>
    /// Réglage de l'encrage en jeu : F7 ouvre le panneau, F8 coupe / rallume l'encrage (comparer avant / après).
    /// Modifie l'<see cref="InkOutline"/> du Volume de la scène (dans l'éditeur, les modifs du panneau restent dans le
    /// profil, comme les autres réglages ; la coupure par F8, elle, est rendue en quittant le jeu) ; sans Volume qui le
    /// porte, en crée un global.
    /// Créé automatiquement au lancement s'il n'est pas dans la scène.
    /// </summary>
    public class InkOutlineTuningController : MonoBehaviour
    {
        public Key togglePanelKey = Key.F7;
        public Key toggleInkKey = Key.F8;

        private const float Width = 340f;

        private InkOutline _settings;
        private VolumeProfile _profile;
        private float _intensityBeforeOff = 1f;
        private bool _cutByToggle;          // encrage coupé par F8 : rallumé en quittant le jeu
        private bool _visible;
        private Vector2 _scroll;
        private GUIStyle _titleStyle, _hintStyle, _sectionStyle;
        private string _toast;
        private float _toastUntil;

        /// <summary>Bornes des sliders pour les réglages sans bornes propres</summary>
        private static readonly Dictionary<string, Vector2> Ranges = new Dictionary<string, Vector2>
        {
            { nameof(InkOutline.nearDistance), new Vector2(0f, 60f) },
            { nameof(InkOutline.farDistance), new Vector2(0f, 150f) },
            { nameof(InkOutline.fadeDistance), new Vector2(1f, 200f) },
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (FindAnyObjectByType<InkOutlineTuningController>() != null) return;
            new GameObject("Encrage (réglages)").AddComponent<InkOutlineTuningController>();
        }

        void Start()
        {
            FindSettings();
        }

        private void FindSettings()
        {
            foreach (var volume in FindObjectsByType<Volume>())
            {
                var profile = volume.sharedProfile;
                if (profile != null && profile.TryGet(out InkOutline ink))
                {
                    _profile = profile;
                    _settings = ink;
                    return;
                }
            }
            // Aucun Volume ne porte l'encrage : volume global créé pour pouvoir le régler
            var go = new GameObject("Encrage (volume)");
            go.transform.SetParent(transform, false);
            var v = go.AddComponent<Volume>();
            v.isGlobal = true;
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _settings = _profile.Add<InkOutline>(true);
            v.sharedProfile = _profile;
        }

        void OnDestroy()
        {
            // F8 sert à comparer : ne pas laisser le profil sans encrage après la partie
            if (_cutByToggle && _settings != null && _settings.intensity.value <= 0f)
                Set(_settings.intensity, Mathf.Max(_intensityBeforeOff, 0.05f));
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (togglePanelKey != Key.None && keyboard[togglePanelKey].wasPressedThisFrame) _visible = !_visible;
            if (toggleInkKey != Key.None && keyboard[toggleInkKey].wasPressedThisFrame) ToggleInk();
        }

        public void ToggleInk()
        {
            if (_settings == null) FindSettings();
            bool on = _settings.intensity.value > 0f;
            if (on) _intensityBeforeOff = _settings.intensity.value;
            _cutByToggle = on;
            Set(_settings.intensity, on ? 0f : Mathf.Max(_intensityBeforeOff, 0.05f));
            ShowToast(on ? "Encrage coupé" : "Encrage actif");
        }

        private void Set(VolumeParameter<float> p, float value)
        {
            p.overrideState = true;
            p.value = value;
            MarkDirty();
        }

        private void MarkDirty()
        {
#if UNITY_EDITOR
            if (_profile != null && UnityEditor.EditorUtility.IsPersistent(_profile))
            {
                UnityEditor.EditorUtility.SetDirty(_settings);
                UnityEditor.EditorUtility.SetDirty(_profile);
            }
#endif
        }

        private void ShowToast(string message)
        {
            _toast = message;
            _toastUntil = Time.unscaledTime + 1.5f;
        }

        void OnGUI()
        {
            float scale = Mathf.Max(1f, Screen.height / 1080f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float width = Screen.width / scale;
            float height = Screen.height / scale;

            InitStyles();
            if (Time.unscaledTime < _toastUntil)
                GUI.Label(new Rect(width * 0.5f - 150f, height - 60f, 300f, 30f), _toast, _titleStyle);

            if (!_visible || _settings == null) return;

            GUILayout.BeginArea(new Rect(width - Width - 10f, 10f, Width, Mathf.Min(height - 20f, 720f)), GUI.skin.box);
            GUILayout.Label("Encrage", _titleStyle);
            GUILayout.Label($"{togglePanelKey} : fermer   {toggleInkKey} : couper / rallumer", _hintStyle);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(_settings.intensity.value > 0f ? "Couper l'encrage" : "Rallumer l'encrage")) ToggleInk();
            if (GUILayout.Button(new GUIContent("Valeurs par défaut", "Revient aux valeurs du code (InkOutline.cs)"))) ResetToDefaults();
            GUILayout.EndHorizontal();

            _scroll = GUILayout.BeginScrollView(_scroll);
            foreach (var field in typeof(InkOutline).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                var header = field.GetCustomAttribute<HeaderAttribute>();
                if (header != null) GUILayout.Label(header.header, _sectionStyle);
                var tooltip = field.GetCustomAttribute<TooltipAttribute>()?.tooltip ?? "";
                var value = field.GetValue(_settings);
                switch (value)
                {
                    case ClampedFloatParameter clamped:
                        Slider(field.Name, tooltip, clamped, clamped.min, clamped.max);
                        break;
                    case MinFloatParameter min:
                        var range = Ranges.TryGetValue(field.Name, out var r) ? r : new Vector2(min.min, min.min + 100f);
                        Slider(field.Name, tooltip, min, range.x, range.y);
                        break;
                    case ColorParameter color:
                        ColorSliders(field.Name, tooltip, color);
                        break;
                }
            }
            GUILayout.EndScrollView();
            GUILayout.Label(GUI.tooltip, _hintStyle, GUILayout.Height(34f));
            GUILayout.EndArea();
        }

        private void Slider(string label, string tooltip, VolumeParameter<float> p, float min, float max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(new GUIContent(Pretty(label), tooltip), GUILayout.Width(130f));
            float v = GUILayout.HorizontalSlider(p.value, min, max, GUILayout.MinWidth(120f));
            GUILayout.Label(p.value.ToString(p.value < 0.1f ? "0.000" : "0.00"), GUILayout.Width(48f));
            GUILayout.EndHorizontal();
            if (!Mathf.Approximately(v, p.value)) Set(p, v);
        }

        private void ColorSliders(string label, string tooltip, ColorParameter p)
        {
            GUILayout.Label(new GUIContent(Pretty(label), tooltip));
            var c = p.value;
            var before = c;
            c.r = ColorRow("R", c.r);
            c.g = ColorRow("V", c.g);
            c.b = ColorRow("B", c.b);
            if (c != before)
            {
                p.overrideState = true;
                p.value = c;
                MarkDirty();
            }
        }

        private static float ColorRow(string label, float value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(20f));
            value = GUILayout.HorizontalSlider(value, 0f, 1f);
            GUILayout.Label(value.ToString("0.00"), GUILayout.Width(48f));
            GUILayout.EndHorizontal();
            return value;
        }

        private void ResetToDefaults()
        {
            var defaults = ScriptableObject.CreateInstance<InkOutline>();
            foreach (var field in typeof(InkOutline).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (field.GetValue(_settings) is VolumeParameter target && field.GetValue(defaults) is VolumeParameter source)
                {
                    target.SetValue(source);
                    target.overrideState = true;
                }
            }
            Destroy(defaults);
            MarkDirty();
            ShowToast("Encrage : valeurs par défaut");
        }

        /// <summary>Nom lisible d'un réglage (libellés en français)</summary>
        private static string Pretty(string field) => field switch
        {
            nameof(InkOutline.intensity) => "Opacité",
            nameof(InkOutline.thickness) => "Épaisseur (près)",
            nameof(InkOutline.farThickness) => "Épaisseur (loin)",
            nameof(InkOutline.nearDistance) => "Distance proche",
            nameof(InkOutline.farDistance) => "Distance lointaine",
            nameof(InkOutline.characterThickness) => "× personnages",
            nameof(InkOutline.depthThreshold) => "Seuil profondeur",
            nameof(InkOutline.grazingBoost) => "Durcir de biais",
            nameof(InkOutline.normalThreshold) => "Seuil normales",
            nameof(InkOutline.minLength) => "Longueur min. d'un trait",
            nameof(InkOutline.irregularity) => "Irrégularité",
            nameof(InkOutline.irregularityScale) => "Taille des variations",
            nameof(InkOutline.inkColor) => "Couleur de l'encre",
            nameof(InkOutline.surfaceTint) => "Teinte de la surface",
            nameof(InkOutline.fadeDistance) => "Effacement au loin",
            _ => field,
        };

        private void InitStyles()
        {
            if (_titleStyle != null) return;
            _titleStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 15 };
            _sectionStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, margin = new RectOffset(4, 4, 8, 2) };
            _hintStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true };
        }
    }
}

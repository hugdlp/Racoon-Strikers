using UnityEngine;

namespace Assets.Scripts.Tuning
{
    /// <summary>
    /// Panneau de réglage en jeu (IMGUI) : une ligne par réglage de la config active,
    /// case à cocher (remplacer ou garder la valeur d'origine) + slider. Fonctionne aussi dans un build.
    /// </summary>
    public sealed class PhysicsTuningPanel
    {
        private const float Width = 470f;
        private const float LabelWidth = 215f;
        private const float ValueWidth = 54f;

        private readonly PhysicsTuningController _controller;
        private Vector2 _scroll;
        private GUIStyle _sectionStyle;
        private GUIStyle _titleStyle;
        private GUIStyle _hintStyle;
        private GUIStyle _descriptionStyle;
        private bool _hasSave;

        public bool Visible { get; set; }

        public PhysicsTuningPanel(PhysicsTuningController controller)
        {
            _controller = controller;
        }

        public void Draw(float screenHeight)
        {
            InitStyles();
            var config = PhysicsTuning.Active;

            GUILayout.BeginArea(new Rect(10f, 10f, Width, screenHeight - 20f), GUI.skin.box);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("<", GUILayout.Width(28f))) _controller.PreviousPreset();
            GUILayout.Label(config != null ? config.name : "Valeurs d'origine", _titleStyle);
            if (GUILayout.Button(">", GUILayout.Width(28f))) _controller.NextPreset();
            GUILayout.EndHorizontal();
            GUILayout.Label($"{_controller.TogglePanelKey} ou ² : fermer   {_controller.NextPresetKey} : config suivante   (cochée = remplace la valeur d'origine)", _hintStyle);
            // Hauteur fixe, dessiné même vide : la structure ne change pas d'une config à l'autre
            GUILayout.Label(config != null ? config.description : "", _descriptionStyle, GUILayout.Height(64f));

            if (config == null)
            {
                GUILayout.Label("Aucune config active : le jeu utilise les valeurs d'origine. Assignez des configs au PhysicsTuningController.", _hintStyle);
                GUILayout.EndArea();
                return;
            }

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Tout décocher")) SetAllEnabled(config, false);
            if (GUILayout.Button(new GUIContent("Reprendre les valeurs d'origine", "Copie les valeurs d'origine dans la config (les cases ne changent pas)"))) CopyOrigins(config);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(new GUIContent("Sauvegarder", "Écrit cette config dans un fichier : un build la recharge à chaque lancement"))) _controller.SaveActive();
            if (GUILayout.Button(new GUIContent("Annuler les modifs", "Revient aux valeurs du lancement et supprime la sauvegarde"))) _controller.RevertActive();
            if (GUILayout.Button(new GUIContent("Dossier", PhysicsTuningController.SaveFolder), GUILayout.Width(70f))) _controller.OpenSaveFolder();
            GUILayout.EndHorizontal();
            // Vérifié une fois par passe de layout (accès disque), le texte ne change pas la structure
            if (Event.current.type == EventType.Layout) _hasSave = _controller.HasSave(config);
            GUILayout.Label(_hasSave ? "Sauvegarde présente : rechargée au lancement d'un build" : "Pas de sauvegarde pour cette config", _hintStyle);

            _scroll = GUILayout.BeginScrollView(_scroll);
            string section = null;
            foreach (var field in PhysicsTuning.Fields)
            {
                if (field.Section != section)
                {
                    section = field.Section;
                    GUILayout.Label(section, _sectionStyle);
                }
                DrawRow(config, field);
            }
            GUILayout.EndScrollView();

            // Toujours dessiné (même vide) pour garder la même structure entre les passes Layout et Repaint
            GUILayout.Label(GUI.tooltip, _hintStyle, GUILayout.Height(34f));
            GUILayout.EndArea();
        }

        private static void DrawRow(PhysicsTuning config, PhysicsTuning.Field field)
        {
            var tunable = field.Get(config);
            bool hasOrigin = PhysicsTuning.TryGetOrigin(field.Name, out float origin);
            string tooltip = hasOrigin ? $"{field.Tooltip}\nValeur d'origine : {Format(origin)}" : field.Tooltip;

            GUILayout.BeginHorizontal();
            bool enabled = GUILayout.Toggle(tunable.enabled, GUIContent.none, GUILayout.Width(18f));
            GUILayout.Label(new GUIContent(field.Label, tooltip), GUILayout.Width(LabelWidth));

            bool wasEnabled = GUI.enabled;
            GUI.enabled = enabled;
            float value = field.Max > field.Min
                ? GUILayout.HorizontalSlider(tunable.value, field.Min, field.Max, GUILayout.ExpandWidth(true))
                : tunable.value;
            GUI.enabled = wasEnabled;

            // Valeur réellement utilisée en jeu : celle de la config si cochée, sinon celle d'origine
            float effective = enabled || !hasOrigin ? value : origin;
            GUILayout.Label(Format(effective), GUILayout.Width(ValueWidth));
            GUILayout.EndHorizontal();

            if (enabled == tunable.enabled && value == tunable.value) return;
            tunable.enabled = enabled;
            if (value != tunable.value) tunable.value = Mathf.Round(value * 1000f) / 1000f;
            field.Set(config, tunable);
            OnConfigEdited(config);
        }

        private static void SetAllEnabled(PhysicsTuning config, bool enabled)
        {
            foreach (var field in PhysicsTuning.Fields)
            {
                var tunable = field.Get(config);
                tunable.enabled = enabled;
                field.Set(config, tunable);
            }
            OnConfigEdited(config);
        }

        private static void CopyOrigins(PhysicsTuning config)
        {
            foreach (var field in PhysicsTuning.Fields)
            {
                if (!PhysicsTuning.TryGetOrigin(field.Name, out float origin)) continue;
                var tunable = field.Get(config);
                tunable.value = origin;
                field.Set(config, tunable);
            }
            OnConfigEdited(config);
        }

        private static void OnConfigEdited(PhysicsTuning config)
        {
#if UNITY_EDITOR
            // Dans l'éditeur, les réglages faits en jeu sont gardés dans l'asset
            UnityEditor.EditorUtility.SetDirty(config);
#endif
            PhysicsTuning.NotifyChanged();
        }

        private static string Format(float value) => value.ToString("0.###");

        private void InitStyles()
        {
            if (_titleStyle != null) return;
            _titleStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 15 };
            _sectionStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, margin = new RectOffset(4, 4, 8, 2) };
            _hintStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true };
            _descriptionStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true, fontStyle = FontStyle.Italic };
        }
    }
}

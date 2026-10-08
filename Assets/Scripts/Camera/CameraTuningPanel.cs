using UnityEngine;

namespace Assets.Scripts.CameraRig
{
    /// <summary>
    /// Panneau de réglage de la caméra en jeu (IMGUI, à droite de l'écran) : choix du profil, mélange des presets
    /// (un slider par caméra de référence), puis tous les réglages du profil actif. Fonctionne aussi dans un build.
    /// </summary>
    public sealed class CameraTuningPanel
    {
        private const float Width = 470f;
        private const float LabelWidth = 215f;
        private const float ValueWidth = 54f;

        private readonly CameraTuningController _controller;
        private Vector2 _scroll;
        private GUIStyle _sectionStyle;
        private GUIStyle _titleStyle;
        private GUIStyle _hintStyle;
        private GUIStyle _descriptionStyle;
        private bool _hasSave;

        public bool Visible { get; set; }

        public CameraTuningPanel(CameraTuningController controller)
        {
            _controller = controller;
        }

        public void Draw(float screenWidth, float screenHeight)
        {
            InitStyles();
            var entry = _controller.ActiveEntry;
            var data = entry.Data;

            GUILayout.BeginArea(new Rect(screenWidth - Width - 10f, 10f, Width, screenHeight - 20f), GUI.skin.box);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("<", GUILayout.Width(28f))) _controller.PreviousProfile();
            GUILayout.Label(entry.Name, _titleStyle);
            if (GUILayout.Button(">", GUILayout.Width(28f))) _controller.NextProfile();
            GUILayout.EndHorizontal();
            GUILayout.Label($"{_controller.TogglePanelKey} : fermer   {_controller.NextProfileKey} : caméra suivante", _hintStyle);

            // Choix direct
            GUILayout.BeginHorizontal();
            var entries = _controller.Entries;
            for (int i = 0; i < entries.Count; i++)
            {
                bool wasEnabled = GUI.enabled;
                GUI.enabled = entries[i] != entry;
                if (GUILayout.Button(entries[i].Name)) _controller.ActivateEntry(i);
                GUI.enabled = wasEnabled;
            }
            GUILayout.EndHorizontal();
            // Hauteur fixe, dessiné même vide : la structure ne change pas d'un profil à l'autre
            GUILayout.Label(entry.Profile != null ? entry.Profile.description : "La caméra telle qu'elle est réglée dans la scène.", _descriptionStyle, GUILayout.Height(48f));

            DrawMix(entry);
            DrawSaveRow(entry);

            _scroll = GUILayout.BeginScrollView(_scroll);
            string section = null;
            foreach (var field in CameraProfileData.Fields)
            {
                if (field.Section != section)
                {
                    section = field.Section;
                    GUILayout.Label(section, _sectionStyle);
                }
                DrawRow(data, field);
            }
            GUILayout.EndScrollView();

            // Toujours dessiné (même vide) pour garder la même structure entre les passes Layout et Repaint
            GUILayout.Label(GUI.tooltip, _hintStyle, GUILayout.Height(34f));
            GUILayout.EndArea();
        }

        private void DrawMix(CameraTuningController.Entry entry)
        {
            if (_controller.MixProfile == null || _controller.Presets.Count == 0) return;

            GUILayout.Label("Mélange des caméras de référence", _sectionStyle);
            for (int i = 0; i < _controller.Presets.Count; i++)
            {
                var preset = _controller.Presets[i];
                if (preset == null) continue;
                GUILayout.BeginHorizontal();
                GUILayout.Label(new GUIContent(preset.DisplayName, preset.description), GUILayout.Width(LabelWidth));
                float weight = _controller.GetMixWeight(i);
                float value = GUILayout.HorizontalSlider(weight, 0f, 1f, GUILayout.ExpandWidth(true));
                GUILayout.Label(value.ToString("0.00"), GUILayout.Width(ValueWidth));
                GUILayout.EndHorizontal();
                if (!Mathf.Approximately(value, weight)) _controller.SetMixWeight(i, value);
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label("Bouger un poids recalcule le profil « Mélange » et l'active ; les réglages ci-dessous l'affinent ensuite.", _hintStyle);
            bool wasEnabled = GUI.enabled;
            GUI.enabled = entry.Profile != _controller.MixProfile;
            if (GUILayout.Button(new GUIContent("Partir de ce profil", "Copie le profil actif dans le mélange pour l'ajuster sans toucher au preset"), GUILayout.Width(140f)))
                _controller.CopyActiveToMix();
            GUI.enabled = wasEnabled;
            GUILayout.EndHorizontal();
        }

        private void DrawSaveRow(CameraTuningController.Entry entry)
        {
            bool wasEnabled = GUI.enabled;
            GUI.enabled = entry.Profile != null;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(new GUIContent("Sauvegarder", "Écrit ce profil dans un fichier : un build le recharge à chaque lancement"))) _controller.SaveActive();
            if (GUILayout.Button(new GUIContent("Annuler les modifs", "Revient aux valeurs du lancement et supprime la sauvegarde"))) _controller.RevertActive();
            if (GUILayout.Button(new GUIContent("Dossier", CameraTuningController.SaveFolder), GUILayout.Width(70f))) _controller.OpenSaveFolder();
            GUILayout.EndHorizontal();
            GUI.enabled = wasEnabled;

            // Vérifié une fois par passe de layout (accès disque), le texte ne change pas la structure
            if (Event.current.type == EventType.Layout) _hasSave = _controller.HasSave(entry.Profile);
            GUILayout.Label(entry.Profile == null ? "La caméra de la scène se règle ici le temps de la session : partez d'elle dans le mélange pour garder le résultat"
                : _hasSave ? "Sauvegarde présente : rechargée au lancement d'un build" : "Pas de sauvegarde pour ce profil", _hintStyle);
        }

        private void DrawRow(CameraProfileData data, CameraProfileData.Field field)
        {
            GUILayout.BeginHorizontal();
            if (field.IsBool)
            {
                bool current = field.GetBool(data);
                bool value = GUILayout.Toggle(current, new GUIContent(field.Label, field.Tooltip));
                GUILayout.EndHorizontal();
                if (value == current) return;
                field.Set(data, value);
            }
            else
            {
                GUILayout.Label(new GUIContent(field.Label, field.Tooltip), GUILayout.Width(LabelWidth));
                float current = field.GetFloat(data);
                float value = field.Max > field.Min
                    ? GUILayout.HorizontalSlider(current, field.Min, field.Max, GUILayout.ExpandWidth(true))
                    : current;
                GUILayout.Label(current.ToString("0.##"), GUILayout.Width(ValueWidth));
                GUILayout.EndHorizontal();
                if (value == current) return;
                field.Set(data, Mathf.Round(value * 100f) / 100f);
            }
            _controller.NotifyEdited();
        }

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

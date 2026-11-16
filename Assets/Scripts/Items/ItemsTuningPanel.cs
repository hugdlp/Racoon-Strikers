using Assets.Scripts.Match;
using Assets.Scripts.Tuning;
using UnityEngine;

namespace Assets.Scripts.Items
{
    /// <summary>
    /// Panneau de réglage des objets en jeu (IMGUI, au centre : la physique est à gauche, la caméra à droite).
    /// Tous les réglages de <see cref="ItemsConfig"/>, l'état des jauges, sauvegarde.
    /// </summary>
    public sealed class ItemsTuningPanel
    {
        private const float Width = 440f;
        private const float LabelWidth = 215f;
        private const float ValueWidth = 46f;

        private readonly ItemsTuningController _controller;
        private Vector2 _scroll;
        private GUIStyle _sectionStyle;
        private GUIStyle _titleStyle;
        private GUIStyle _hintStyle;
        private bool _hasSave;

        public bool Visible { get; set; }

        public ItemsTuningPanel(ItemsTuningController controller) => _controller = controller;

        public void Draw(ItemsConfig config, float screenWidth, float screenHeight)
        {
            InitStyles();
            GUILayout.BeginArea(new Rect((screenWidth - Width) * 0.5f, 10f, Width, Mathf.Min(screenHeight - 20f, 760f)), GUI.skin.box);

            GUILayout.Label("Objets", _titleStyle);
            GUILayout.Label($"{_controller.TogglePanelKey} : fermer   {_controller.FillGaugesKey} : faire apparaître un objet dans chaque camp", _hintStyle);

            DrawGauges();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(new GUIContent("Sauvegarder", "Écrit ces réglages dans un fichier : un build les recharge à chaque lancement"))) _controller.Save();
            if (GUILayout.Button(new GUIContent("Annuler les modifs", "Revient aux valeurs du lancement et supprime la sauvegarde"))) _controller.Revert();
            if (GUILayout.Button(new GUIContent("Dossier", ItemsTuningController.SaveFolder), GUILayout.Width(70f))) _controller.OpenSaveFolder();
            GUILayout.EndHorizontal();
            if (Event.current.type == EventType.Layout) _hasSave = _controller.HasSave();
            GUILayout.Label(_hasSave ? "Sauvegarde présente : rechargée au lancement d'un build" : "Pas de sauvegarde", _hintStyle);

            _scroll = GUILayout.BeginScrollView(_scroll);
            string section = null;
            foreach (var field in TuningFields.Of(typeof(ItemsConfig)))
            {
                if (field.Section != section)
                {
                    section = field.Section;
                    GUILayout.Label(section, _sectionStyle);
                }
                DrawRow(config, field);
            }
            GUILayout.EndScrollView();

            GUILayout.Label(GUI.tooltip, _hintStyle, GUILayout.Height(34f));
            GUILayout.EndArea();
        }

        private void DrawGauges()
        {
            var spawner = ItemSpawner.Active;
            var match = MatchController.Instance;
            GUILayout.BeginHorizontal();
            if (spawner == null || match == null) GUILayout.Label("Pas de match en cours", _hintStyle);
            else
            {
                foreach (var team in match.Teams)
                    GUILayout.Label($"{team.Name} : {spawner.GaugeRatio(team.Index) * 100f:0} %", _hintStyle);
                GUILayout.Label($"Calme : {Mathf.Min(spawner.CalmTime, 999f):0} s", _hintStyle);
            }
            GUILayout.EndHorizontal();
        }

        private void DrawRow(ItemsConfig config, TuningFields.Field field)
        {
            GUILayout.BeginHorizontal();
            if (field.IsBool)
            {
                bool current = field.GetBool(config);
                bool value = GUILayout.Toggle(current, new GUIContent(field.Label, field.Tooltip));
                GUILayout.EndHorizontal();
                if (value == current) return;
                field.Set(config, value);
            }
            else
            {
                GUILayout.Label(new GUIContent(field.Label, field.Tooltip), GUILayout.Width(LabelWidth));
                float current = field.GetFloat(config);
                float value = GUILayout.HorizontalSlider(current, field.Min, field.Max, GUILayout.ExpandWidth(true));
                GUILayout.Label(current.ToString("0.##"), GUILayout.Width(ValueWidth));
                GUILayout.EndHorizontal();
                if (value == current) return;
                field.Set(config, Mathf.Round(value * 100f) / 100f);
            }
            _controller.NotifyEdited();
        }

        private void InitStyles()
        {
            if (_titleStyle != null) return;
            _titleStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 15 };
            _sectionStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, margin = new RectOffset(4, 4, 8, 2) };
            _hintStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true };
        }
    }
}

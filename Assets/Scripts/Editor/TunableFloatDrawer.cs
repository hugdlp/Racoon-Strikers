using System.Reflection;
using Assets.Scripts.Tuning;
using UnityEditor;
using UnityEngine;

namespace Assets.Scripts.EditorTools
{
    /// <summary>
    /// Une ligne par réglage : [case] Libellé [slider + valeur]. Décochée, la ligne est grisée :
    /// la valeur d'origine (prefab / scène) est utilisée.
    /// </summary>
    [CustomPropertyDrawer(typeof(TunableFloat))]
    public class TunableFloatDrawer : PropertyDrawer
    {
        private const float ToggleWidth = 18f;

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var enabledProperty = property.FindPropertyRelative(nameof(TunableFloat.enabled));
            var valueProperty = property.FindPropertyRelative(nameof(TunableFloat.value));
            var tuning = fieldInfo.GetCustomAttribute<TuningAttribute>();

            string tooltip = label.tooltip;
            if (PhysicsTuning.TryGetOrigin(property.name, out float origin))
                tooltip = $"{tooltip}\nValeur d'origine en jeu : {origin:0.###}".Trim();
            var content = new GUIContent(tuning != null ? tuning.Label : label.text, tooltip);

            EditorGUI.BeginProperty(position, label, property);
            int indent = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;

            var toggleRect = new Rect(position.x, position.y, ToggleWidth, position.height);
            enabledProperty.boolValue = EditorGUI.Toggle(toggleRect, enabledProperty.boolValue);

            var rowRect = new Rect(position.x + ToggleWidth + 2f, position.y, position.width - ToggleWidth - 2f, position.height);
            using (new EditorGUI.DisabledScope(!enabledProperty.boolValue))
            {
                var style = enabledProperty.boolValue ? EditorStyles.boldLabel : EditorStyles.label;
                var fieldRect = EditorGUI.PrefixLabel(rowRect, GUIUtility.GetControlID(FocusType.Passive), content, style);
                valueProperty.floatValue = tuning != null && tuning.Max > tuning.Min
                    ? EditorGUI.Slider(fieldRect, valueProperty.floatValue, tuning.Min, tuning.Max)
                    : EditorGUI.FloatField(fieldRect, valueProperty.floatValue);
            }

            EditorGUI.indentLevel = indent;
            EditorGUI.EndProperty();
        }
    }
}

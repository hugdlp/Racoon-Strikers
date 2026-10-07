using System;

namespace Assets.Scripts.Tuning
{
    /// <summary>
    /// Valeur réglable d'une config : si <see cref="enabled"/> est coché, <see cref="value"/> remplace
    /// la valeur d'origine de l'objet (prefab / scène). Décochée, la valeur d'origine est gardée.
    /// </summary>
    [Serializable]
    public struct TunableFloat
    {
        public bool enabled;
        public float value;

        public TunableFloat(float value, bool enabled = false)
        {
            this.value = value;
            this.enabled = enabled;
        }

        public float Resolve(float origin) => enabled ? value : origin;
    }

    /// <summary>
    /// Libellé et bornes du slider d'une <see cref="TunableFloat"/> (inspecteur et panneau en jeu).
    /// </summary>
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class TuningAttribute : Attribute
    {
        public readonly string Label;
        public readonly float Min;
        public readonly float Max;

        public TuningAttribute(string label, float min, float max)
        {
            Label = label;
            Min = min;
            Max = max;
        }
    }
}

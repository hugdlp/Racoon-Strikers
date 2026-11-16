using System;

namespace Assets.Scripts.Tuning
{
    /// <summary>Libellé affiché dans les panneaux de réglage en jeu (cases à cocher, groupes de réglages)</summary>
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class LabelAttribute : Attribute
    {
        public readonly string Text;

        public LabelAttribute(string text) => Text = text;
    }
}

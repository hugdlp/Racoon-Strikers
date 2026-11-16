using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Assets.Scripts.Tuning
{
    /// <summary>
    /// Liste les réglages d'un objet pour un panneau en jeu : les float avec [Tuning] (slider), les bool (case à cocher),
    /// en descendant dans les classes [Serializable] imbriquées. Les sections viennent des [Header] et des [Label].
    /// </summary>
    public static class TuningFields
    {
        public sealed class Field
        {
            public string Label;
            public string Section;
            public string Tooltip;
            public float Min;
            public float Max;
            public bool IsBool;
            /// <summary>Chemin depuis l'objet racine (classes imbriquées puis le champ lui-même)</summary>
            public FieldInfo[] Path;

            private object Owner(object root)
            {
                object current = root;
                for (int i = 0; i < Path.Length - 1 && current != null; i++) current = Path[i].GetValue(current);
                return current;
            }

            public float GetFloat(object root) => (float)Path[^1].GetValue(Owner(root));
            public bool GetBool(object root) => (bool)Path[^1].GetValue(Owner(root));
            // Les classes imbriquées sont des références : modifier le champ de l'objet trouvé suffit
            public void Set(object root, float value) => Path[^1].SetValue(Owner(root), value);
            public void Set(object root, bool value) => Path[^1].SetValue(Owner(root), value);
        }

        private static readonly Dictionary<Type, List<Field>> Cache = new();

        public static IReadOnlyList<Field> Of(Type type)
        {
            if (Cache.TryGetValue(type, out var fields)) return fields;
            fields = new List<Field>();
            Collect(type, new List<FieldInfo>(), "", fields);
            Cache[type] = fields;
            return fields;
        }

        private static void Collect(Type type, List<FieldInfo> path, string section, List<Field> fields)
        {
            foreach (var info in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                var header = info.GetCustomAttribute<HeaderAttribute>();
                if (header != null) section = header.header;

                var label = info.GetCustomAttribute<LabelAttribute>();
                var tooltip = info.GetCustomAttribute<TooltipAttribute>();
                var tuning = info.GetCustomAttribute<TuningAttribute>();
                var fieldPath = new List<FieldInfo>(path) { info };

                if (info.FieldType == typeof(float) && tuning != null)
                {
                    fields.Add(new Field
                    {
                        Label = tuning.Label, Section = section, Tooltip = tooltip?.tooltip ?? "",
                        Min = tuning.Min, Max = tuning.Max, Path = fieldPath.ToArray(),
                    });
                }
                else if (info.FieldType == typeof(bool))
                {
                    fields.Add(new Field
                    {
                        Label = label?.Text ?? Nicify(info.Name), Section = section, Tooltip = tooltip?.tooltip ?? "",
                        IsBool = true, Path = fieldPath.ToArray(),
                    });
                }
                else if (info.FieldType.IsClass && info.FieldType.IsDefined(typeof(SerializableAttribute), false)
                         && !typeof(UnityEngine.Object).IsAssignableFrom(info.FieldType) && info.FieldType.Namespace?.StartsWith("Assets.") == true)
                {
                    // Classe imbriquée : ses réglages suivent, dans une sous-section si elle a un libellé
                    string subSection = label != null ? $"{section} : {label.Text}" : section;
                    Collect(info.FieldType, fieldPath, subSection, fields);
                }
            }
        }

        private static string Nicify(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            var chars = new List<char> { char.ToUpperInvariant(name[0]) };
            for (int i = 1; i < name.Length; i++)
            {
                if (char.IsUpper(name[i])) chars.Add(' ');
                chars.Add(char.ToLowerInvariant(name[i]));
            }
            return new string(chars.ToArray());
        }
    }
}

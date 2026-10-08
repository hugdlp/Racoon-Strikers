using System;
using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts.Tuning;
using UnityEngine;

namespace Assets.Scripts.CameraRig
{
    /// <summary>
    /// Tous les réglages d'une caméra de match : point de vue, cadrage, lissage, limites, tremblement.
    /// Des profils se mélangent (moyenne pondérée des valeurs, vote pour les cases à cocher) :
    /// c'est ce qui permet de chercher "le bon mix" entre plusieurs caméras de référence.
    /// </summary>
    [Serializable]
    public class CameraProfileData
    {
        [Header("Point de vue")]
        [Tooltip("Angle au-dessus du sol : 90 = vue de dessus, 45 = caméra de télé")]
        [Tuning("Inclinaison (°)", 20f, 90f)] public float pitch = 67.1f;
        [Tooltip("Rotation autour de la verticale (0 = la caméra regarde vers +Z)")]
        [Tuning("Orientation (°)", -180f, 180f)] public float yaw;
        [Tooltip("Projection orthographique : pas de perspective, les deux bouts du terrain ont la même taille")]
        public bool orthographic = true;
        [Tooltip("Ouverture de la perspective (ignoré en orthographique) : petit = téléobjectif plat, grand = grand angle")]
        [Tuning("Champ de vision (°)", 15f, 90f)] public float fieldOfView = 60f;

        [Header("Cadrage")]
        [Tooltip("Poids du palet dans le point visé : 0 = centre des joueurs, 1 = palet")]
        [Tuning("Poids du palet", 0f, 1f)] public float puckWeight = 0.3f;
        [Tooltip("Marge gardée autour des cibles (unités monde)")]
        [Tuning("Marge autour des cibles", 0f, 6f)] public float padding = 3f;
        [Tooltip("Demi-hauteur visible minimale (zoom avant maximal)")]
        [Tuning("Taille min", 2f, 15f)] public float minSize = 5f;
        [Tooltip("Demi-hauteur visible maximale (zoom arrière maximal)")]
        [Tuning("Taille max", 2f, 20f)] public float maxSize = 7f;
        [Tooltip("La caméra vise en avant du palet, selon sa vitesse (secondes d'avance)")]
        [Tuning("Anticipation du palet (s)", 0f, 1f)] public float lookAhead;
        [Tooltip("0 = suit les joueurs et le palet, 1 = reste centrée sur l'arène")]
        [Tuning("Ancrage au centre de l'arène", 0f, 1f)] public float arenaAnchor;
        [Tooltip("0 = zoome selon l'écartement des cibles, 1 = montre toujours l'arène entière")]
        [Tuning("Zoom sur l'arène entière", 0f, 1f)] public float arenaZoom;
        [Tooltip("Autorise à dézoomer au-delà de la taille max pour montrer toute l'arène si les joueurs sont aux quatre coins")]
        public bool zoomOutToArena = true;
        [Tooltip("Ignore les joueurs KO dans le cadrage")]
        public bool ignoreKnockedOutPlayers;

        [Header("Lissage")]
        [Tooltip("Temps de réponse du suivi (temps réel, insensible aux ralentis)")]
        [Tuning("Suivi (s)", 0f, 1f)] public float followSmoothTime = 0.25f;
        [Tooltip("Temps de réponse du zoom")]
        [Tuning("Zoom (s)", 0f, 1.5f)] public float zoomSmoothTime = 0.45f;

        [Header("Limites du terrain")]
        [Tooltip("Les bords de l'image restent dans le terrain tant que le zoom le permet")]
        public bool clampToBounds = true;
        [Tooltip("Reprend les limites définies par l'arène (ArenaDefinition) à la place de la largeur / profondeur ci-dessous")]
        public bool useArenaBounds = true;
        [Tuning("Largeur des limites", 5f, 40f)] public float boundsWidth = 20f;
        [Tuning("Profondeur des limites", 5f, 40f)] public float boundsDepth = 13f;

        [Header("Tremblement")]
        [Tooltip("Décalage max quand le trauma est à 1")]
        [Tuning("Décalage max", 0f, 2f)] public float maxShakeOffset = 0.5f;
        [Tooltip("Rotation max (degrés) quand le trauma est à 1")]
        [Tuning("Roulis max (°)", 0f, 10f)] public float maxShakeRoll = 2f;
        [Tuning("Fréquence", 1f, 60f)] public float shakeFrequency = 22f;
        [Tooltip("Trauma perdu par seconde")]
        [Tuning("Amortissement", 0.1f, 5f)] public float traumaDecay = 1.6f;

        public CameraProfileData Clone() => JsonUtility.FromJson<CameraProfileData>(JsonUtility.ToJson(this));

        public void CopyFrom(CameraProfileData other) => JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(other), this);

        /// <summary>
        /// Mélange de profils : moyenne pondérée des valeurs, vote pondéré pour les cases à cocher.
        /// Poids tous nuls = poids égaux.
        /// </summary>
        public static CameraProfileData Blend(IReadOnlyList<CameraProfileData> profiles, IReadOnlyList<float> weights)
        {
            var result = new CameraProfileData();
            if (profiles.Count == 0) return result;

            float total = 0f;
            for (int i = 0; i < profiles.Count; i++) total += Mathf.Max(0f, i < weights.Count ? weights[i] : 0f);
            float Weight(int i) => total > 0f ? Mathf.Max(0f, i < weights.Count ? weights[i] : 0f) / total : 1f / profiles.Count;

            foreach (var field in Fields)
            {
                if (field.IsBool)
                {
                    float yes = 0f;
                    for (int i = 0; i < profiles.Count; i++)
                        if ((bool)field.Info.GetValue(profiles[i])) yes += Weight(i);
                    field.Info.SetValue(result, yes > 0.5f);
                }
                else
                {
                    float sum = 0f;
                    for (int i = 0; i < profiles.Count; i++) sum += (float)field.Info.GetValue(profiles[i]) * Weight(i);
                    field.Info.SetValue(result, sum);
                }
            }
            return result;
        }

        #region Description des champs (panneau en jeu)
        public sealed class Field
        {
            public string Name;
            public string Label;
            public string Section;
            public string Tooltip;
            public float Min;
            public float Max;
            public bool IsBool;
            public FieldInfo Info;

            public float GetFloat(CameraProfileData data) => (float)Info.GetValue(data);
            public bool GetBool(CameraProfileData data) => (bool)Info.GetValue(data);
            public void Set(CameraProfileData data, float value) => Info.SetValue(data, value);
            public void Set(CameraProfileData data, bool value) => Info.SetValue(data, value);
        }

        private static List<Field> _fields;

        /// <summary>Tous les réglages, dans l'ordre de déclaration</summary>
        public static IReadOnlyList<Field> Fields
        {
            get
            {
                if (_fields != null) return _fields;
                _fields = new List<Field>();
                string section = "";
                foreach (var info in typeof(CameraProfileData).GetFields(BindingFlags.Public | BindingFlags.Instance))
                {
                    bool isBool = info.FieldType == typeof(bool);
                    if (!isBool && info.FieldType != typeof(float)) continue;

                    var header = info.GetCustomAttribute<HeaderAttribute>();
                    if (header != null) section = header.header;
                    var tuning = info.GetCustomAttribute<TuningAttribute>();
                    var tooltip = info.GetCustomAttribute<TooltipAttribute>();
                    _fields.Add(new Field
                    {
                        Name = info.Name,
                        Label = tuning != null ? tuning.Label : ObjectNames(info.Name),
                        Section = section,
                        Tooltip = tooltip != null ? tooltip.tooltip : "",
                        Min = tuning != null ? tuning.Min : 0f,
                        Max = tuning != null ? tuning.Max : 0f,
                        IsBool = isBool,
                        Info = info,
                    });
                }
                return _fields;
            }
        }

        /// <summary>Libellé des cases à cocher (pas de [Tuning]) : nom du champ, lisible</summary>
        private static string ObjectNames(string fieldName) => fieldName switch
        {
            nameof(orthographic) => "Orthographique",
            nameof(zoomOutToArena) => "Dézoom jusqu'à l'arène entière",
            nameof(ignoreKnockedOutPlayers) => "Ignorer les joueurs KO",
            nameof(clampToBounds) => "Rester dans les limites",
            nameof(useArenaBounds) => "Limites de l'arène",
            _ => fieldName,
        };
        #endregion
    }

    /// <summary>
    /// Profil de caméra (asset) : une caméra de référence (Mario Strikers, Boomerang Fu, Brawl Stars...) ou le mélange
    /// en cours. Choisi avant le match, changé en jeu (F4), réglé en jeu (F3) avec sauvegarde JSON comme la physique.
    /// </summary>
    [CreateAssetMenu(fileName = "Camera", menuName = "Raccoon Strikers/Profil de caméra")]
    public class CameraProfile : ScriptableObject
    {
        public string displayName;
        [TextArea(2, 4)] public string description;
        public CameraProfileData data = new();
        [Tooltip("Profil de mélange : poids de chaque preset du CameraTuningController (dans l'ordre de sa liste)")]
        public List<float> mixWeights = new();

        public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? name : displayName;
    }
}

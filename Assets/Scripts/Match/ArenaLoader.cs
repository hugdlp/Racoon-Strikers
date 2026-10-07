using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Assets.Scripts.Match
{
    /// <summary>
    /// Charge l'arène jouée : instancie au lancement le prefab choisi dans la liste, qui apporte tout le match
    /// (MatchController et son mode, palet, buts, points d'apparition). Une arène déjà posée dans la scène
    /// (pour la tester) est jouée telle quelle, à la place du choix de la liste.
    /// </summary>
    [DefaultExecutionOrder(-1000)] // l'arène existe avant les Awake des autres objets de la scène (caméra, effets...)
    public class ArenaLoader : MonoBehaviour
    {
#if UNITY_EDITOR
        /// <summary>Outils de l'éditeur (simulation d'équité) : chemin d'un prefab d'arène à jouer à la place du choix de la liste</summary>
        public const string EditorOverrideKey = "RS_ARENA_OVERRIDE";
#endif

        [Tooltip("Arènes jouables : prefabs avec ArenaDefinition et MatchController")]
        [SerializeField] private List<ArenaDefinition> arenas = new();
        [Tooltip("Arène jouée (index dans la liste)")]
        [SerializeField] private int selected;

        public IReadOnlyList<ArenaDefinition> Arenas => arenas;
        public int Selected => selected;
        /// <summary>Prefab choisi dans la liste</summary>
        public ArenaDefinition SelectedPrefab => selected >= 0 && selected < arenas.Count ? arenas[selected] : null;
        /// <summary>Arène en jeu</summary>
        public ArenaDefinition Current { get; private set; }

        /// <summary>Arène jouable déjà posée dans la scène (remplie et avec son MatchController), ou null</summary>
        public static ArenaDefinition FindPlacedArena() => FindObjectsByType<ArenaDefinition>(FindObjectsSortMode.None)
            .FirstOrDefault(a => !a.IsEmpty && a.GetComponent<MatchController>() != null);

        void Awake()
        {
            var placed = FindPlacedArena();
            if (placed != null)
            {
                Current = placed;
                Debug.Log($"[Arènes] {placed.name} est posée dans la scène : elle est jouée à la place de l'arène choisie dans la liste.", placed);
                return;
            }

            var prefab = PrefabToLoad();
            if (prefab == null)
            {
                Debug.LogError("[Arènes] Aucune arène à charger : remplissez la liste de l'ArenaLoader et choisissez une arène.", this);
                return;
            }

            Current = Instantiate(prefab);
            Current.name = prefab.name;
        }

        private ArenaDefinition PrefabToLoad()
        {
#if UNITY_EDITOR
            string forced = UnityEditor.SessionState.GetString(EditorOverrideKey, "");
            if (!string.IsNullOrEmpty(forced))
            {
                var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<ArenaDefinition>(forced);
                if (prefab != null) return prefab;
            }
#endif
            return SelectedPrefab;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Assets.Scripts.Match
{
    /// <summary>
    /// Charge l'arène jouée : instancie le prefab choisi dans la liste, qui apporte tout le match
    /// (MatchController et son mode, palet, buts, points d'apparition). Une arène déjà posée dans la scène
    /// (pour la tester) est jouée telle quelle, à la place du choix de la liste.
    /// Sans <see cref="MatchMenu"/> dans la scène, l'arène choisie est chargée dès le lancement ; avec, c'est le menu qui la charge.
    /// </summary>
    [DefaultExecutionOrder(-1000)] // l'arène existe avant les Awake des autres objets de la scène (caméra, effets...)
    public class ArenaLoader : MonoBehaviour
    {
#if UNITY_EDITOR
        /// <summary>Outils de l'éditeur (simulation d'équité) : chemin d'un prefab d'arène à jouer à la place du choix de la liste, dès le lancement</summary>
        public const string EditorOverrideKey = "RS_ARENA_OVERRIDE";
#endif

        [Tooltip("Arènes jouables : prefabs avec ArenaDefinition et MatchController")]
        [SerializeField] private List<ArenaDefinition> arenas = new();
        [Tooltip("Arène jouée (index dans la liste)")]
        [SerializeField] private int selected;

        /// <summary>Une arène vient d'être instanciée (ou trouvée posée dans la scène)</summary>
        public static event Action<ArenaDefinition> ArenaLoaded;
        /// <summary>L'arène jouée vient d'être retirée (son objet est en cours de destruction)</summary>
        public static event Action ArenaUnloaded;

        public static ArenaLoader Instance { get; private set; }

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
            if (Instance != null && Instance != this)
            {
                // Deux ArenaLoader dans la scène : on garde celui qui a une liste, l'autre ne charge rien
                var loser = Instance.arenas.Count >= arenas.Count ? this : Instance;
                Debug.LogWarning($"[Arènes] Deux ArenaLoader dans la scène ({Instance.name} et {name}) : {loser.name} est ignoré. Supprimez-en un.", loser);
                loser.enabled = false;
                if (loser == this) return;
            }
            Instance = this;
            var placed = FindPlacedArena();
            if (placed != null)
            {
                Current = placed;
                Debug.Log($"[Arènes] {placed.name} est posée dans la scène : elle est jouée à la place de l'arène choisie dans la liste.", placed);
                ArenaLoaded?.Invoke(placed);
                return;
            }

            var forced = ForcedPrefab();
            if (forced != null)
            {
                Load(forced);
                return;
            }

            // Avec un menu d'avant-match, c'est lui qui charge l'arène choisie
            if (FindAnyObjectByType<MatchMenu>() != null) return;
            if (SelectedPrefab == null)
            {
                Debug.LogError("[Arènes] Aucune arène à charger : remplissez la liste de l'ArenaLoader et choisissez une arène.", this);
                return;
            }
            Load(SelectedPrefab);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>Instancie une arène (remplace celle en jeu)</summary>
        public ArenaDefinition Load(ArenaDefinition prefab)
        {
            if (prefab == null) return null;
            if (Current != null) Unload();

            int index = arenas.IndexOf(prefab);
            if (index >= 0) selected = index;

            Current = Instantiate(prefab);
            Current.name = prefab.name;
            ArenaLoaded?.Invoke(Current);
            return Current;
        }

        /// <summary>Retire l'arène en jeu (et son match)</summary>
        public void Unload()
        {
            if (Current == null) return;
            var arena = Current;
            Current = null;
            Destroy(arena.gameObject);
            ArenaUnloaded?.Invoke();
        }

        private ArenaDefinition ForcedPrefab()
        {
#if UNITY_EDITOR
            string forced = UnityEditor.SessionState.GetString(EditorOverrideKey, "");
            if (!string.IsNullOrEmpty(forced)) return UnityEditor.AssetDatabase.LoadAssetAtPath<ArenaDefinition>(forced);
#endif
            return null;
        }
    }
}

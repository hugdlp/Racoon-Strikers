using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Match;
using Assets.Scripts.Puck;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Assets.Scripts.EditorTools
{
    /// <summary>Accès communs aux arènes pour les outils de l'éditeur (générateur, vérification, équité, migration)</summary>
    public static class ArenaTools
    {
        public const string ArenaFolder = "Assets/Data/Arenas";

        /// <summary>Chemins des prefabs du dossier des arènes</summary>
        public static IEnumerable<string> ArenaPrefabPaths() =>
            AssetDatabase.FindAssets("t:Prefab", new[] { ArenaFolder }).Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p);

        /// <summary>Prefabs d'arène du projet (avec ArenaDefinition), par nom</summary>
        public static List<ArenaDefinition> ProjectArenas() => ArenaPrefabPaths()
            .Select(AssetDatabase.LoadAssetAtPath<GameObject>)
            .Where(go => go != null)
            .Select(go => go.GetComponent<ArenaDefinition>())
            .Where(arena => arena != null)
            .ToList();

        /// <summary>ArenaLoader de la scène ouverte, ou null</summary>
        public static ArenaLoader FindLoader() => Object.FindAnyObjectByType<ArenaLoader>();

        /// <summary>Arène posée dans la scène ouverte (jouée à la place de la liste), ou null</summary>
        public static ArenaDefinition PlacedArena() => ArenaLoader.FindPlacedArena();

        /// <summary>Arène qui serait jouée en lançant la scène ouverte : posée dans la scène, sinon choisie dans la liste</summary>
        public static ArenaDefinition ChosenArena()
        {
            var placed = PlacedArena();
            if (placed != null) return placed;
            var loader = FindLoader();
            return loader != null ? loader.SelectedPrefab : null;
        }

        /// <summary>Palet de référence pour une nouvelle arène : celui de l'arène jouée par la scène ouverte, ou null</summary>
        public static PuckController TemplatePuck()
        {
            var placed = Object.FindAnyObjectByType<PuckController>();
            if (placed != null) return placed;
            var arena = ChosenArena();
            return arena != null ? arena.GetComponentInChildren<PuckController>(true) : null;
        }

        /// <summary>Ajoute une arène à la liste d'un ArenaLoader, par défaut celui de la scène ouverte (et la choisit). Faux s'il n'y a pas d'ArenaLoader.</summary>
        public static bool AddToLoader(ArenaDefinition prefab, bool select, ArenaLoader loader = null)
        {
            if (loader == null) loader = FindLoader();
            if (loader == null || prefab == null) return false;

            var serialized = new SerializedObject(loader);
            var list = serialized.FindProperty("arenas");
            int index = -1;
            for (int i = 0; i < list.arraySize; i++)
                if (list.GetArrayElementAtIndex(i).objectReferenceValue == prefab) index = i;
            if (index < 0)
            {
                index = list.arraySize;
                list.InsertArrayElementAtIndex(index);
                list.GetArrayElementAtIndex(index).objectReferenceValue = prefab;
            }
            if (select) serialized.FindProperty("selected").intValue = index;

            serialized.ApplyModifiedProperties();
            EditorSceneManager.MarkSceneDirty(loader.gameObject.scene);
            return true;
        }
    }
}

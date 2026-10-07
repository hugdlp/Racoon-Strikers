using System.Linq;
using Assets.Scripts.Match;
using UnityEditor;
using UnityEngine;

namespace Assets.Scripts.EditorTools
{
    /// <summary>Inspecteur de l'ArenaLoader : l'arène jouée se choisit dans une liste déroulante</summary>
    [CustomEditor(typeof(ArenaLoader))]
    public class ArenaLoaderEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var arenas = serializedObject.FindProperty("arenas");
            var selected = serializedObject.FindProperty("selected");

            if (arenas.arraySize > 0)
            {
                var names = new GUIContent[arenas.arraySize];
                for (int i = 0; i < arenas.arraySize; i++)
                {
                    var arena = arenas.GetArrayElementAtIndex(i).objectReferenceValue as ArenaDefinition;
                    names[i] = new GUIContent($"{i + 1}. {(arena != null ? arena.DisplayName : "(vide)")}");
                }
                int index = Mathf.Clamp(selected.intValue, 0, arenas.arraySize - 1);
                selected.intValue = EditorGUILayout.Popup(new GUIContent("Arène jouée", "Instanciée au lancement, avec son match, son palet et ses buts"), index, names);

                var chosen = arenas.GetArrayElementAtIndex(selected.intValue).objectReferenceValue as ArenaDefinition;
                if (chosen == null) EditorGUILayout.HelpBox("L'emplacement choisi est vide.", MessageType.Error);
                else if (chosen.GetComponent<MatchController>() == null) EditorGUILayout.HelpBox($"{chosen.name} n'a pas de MatchController : Raccoon Strikers > Migrer vers les arènes.", MessageType.Error);
            }
            else EditorGUILayout.HelpBox("Ajoutez les prefabs d'arène à la liste (bouton ci-dessous).", MessageType.Warning);

            EditorGUILayout.PropertyField(arenas, new GUIContent("Arènes"), true);

            if (!Application.isPlaying)
            {
                var placed = ArenaTools.PlacedArena();
                if (placed != null)
                    EditorGUILayout.HelpBox($"{placed.name} est posée dans la scène : c'est elle qui sera jouée, pas l'arène choisie ici.", MessageType.Info);
            }

            serializedObject.ApplyModifiedProperties();

            if (GUILayout.Button("Ajouter les arènes du projet"))
                RaccoonStrikersSetup.AddMissingToList(target, "arenas", ArenaTools.ProjectArenas().Where(a => a.GetComponent<MatchController>() != null));
        }
    }
}

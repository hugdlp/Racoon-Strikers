using Assets.Scripts.Items;
using UnityEditor;
using UnityEngine;

namespace Assets.Scripts.EditorTools
{
    /// <summary>
    /// Crée la config des objets (Resources « Objets ») si elle n'existe pas encore, à l'ouverture de l'éditeur.
    /// Le jeu la charge tout seul (ItemsTuningController) : rien à câbler dans la scène.
    /// </summary>
    [InitializeOnLoad]
    public static class ItemsConfigSetup
    {
        public const string Folder = "Assets/Data/Items/Resources";
        public const string AssetPath = Folder + "/" + ItemsConfig.ResourceName + ".asset";

        static ItemsConfigSetup()
        {
            EditorApplication.delayCall += () => EnsureConfig();
        }

        [MenuItem("Raccoon Strikers/Réglages des objets", priority = 40)]
        public static void SelectConfig()
        {
            Selection.activeObject = EnsureConfig();
            EditorGUIUtility.PingObject(Selection.activeObject);
        }

        public static ItemsConfig EnsureConfig()
        {
            var config = AssetDatabase.LoadAssetAtPath<ItemsConfig>(AssetPath);
            if (config != null || EditorApplication.isPlayingOrWillChangePlaymode) return config;

            ArenaGenerator.EnsureFolder(Folder);
            config = ScriptableObject.CreateInstance<ItemsConfig>();
            AssetDatabase.CreateAsset(config, AssetPath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Objets] Config des objets créée : {AssetPath}");
            return config;
        }
    }
}

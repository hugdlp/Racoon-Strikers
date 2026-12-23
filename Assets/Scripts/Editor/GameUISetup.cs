using System.Collections.Generic;
using System.IO;
using System.Linq;
using Assets.Scripts.CameraRig;
using Assets.Scripts.Match;
using Assets.Scripts.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace Assets.Scripts.EditorTools
{
    /// <summary>
    /// Installe l'interface (idempotent) : panneau UI Toolkit, objet « Interface » de la scène de jeu (document + HUD), câblage du menu,
    /// ancien Canvas désactivé, lumière. Et photographie les maps pour le menu.
    /// Batch : Assets.Scripts.EditorTools.GameUISetup.InstallBatch
    /// </summary>
    public static class GameUISetup
    {
        private const string GameScene = "Assets/Scenes/SampleScene.unity";
        private const string PanelPath = "Assets/UI/RaccoonPanel.asset";
        private const string PreviewFolder = "Assets/UI/Maps";
        private const string TeamsCameraPath = "Assets/Data/Camera/Camera_Impasse.asset";

        [MenuItem("Raccoon Strikers/Interface/Installer l'interface", priority = 27)]
        public static void Install()
        {
            var scene = EditorSceneManager.OpenScene(GameScene);
            var panel = EnsurePanel();   // après l'ouverture de la scène, qui décharge les assets

            var hud = Object.FindAnyObjectByType<MatchHud>(FindObjectsInactive.Include);
            if (hud != null && hud.GetComponent<UIDocument>() == null)
            {
                // Ancien affichage : textes du Canvas. Gardé dans la scène mais éteint
                var canvas = hud.gameObject;
                Object.DestroyImmediate(hud);
                canvas.SetActive(false);
                hud = null;
            }
            if (hud == null) hud = new GameObject("Interface", typeof(UIDocument)).AddComponent<MatchHud>();
            var document = hud.GetComponent<UIDocument>();
            document.panelSettings = panel;
            document.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/GameUI.uxml");
            Assign(hud, "document", document);

            var menu = Object.FindAnyObjectByType<MatchMenu>(FindObjectsInactive.Include);
            if (menu == null) menu = new GameObject("Menu").AddComponent<MatchMenu>();
            Assign(menu, "document", document);
            Assign(menu, "teamsCamera", AssetDatabase.LoadAssetAtPath<CameraProfile>(TeamsCameraPath));

            SetupLight();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Interface] Installée dans la scène de jeu.");
        }

        public static void InstallBatch()
        {
            Install();
            Photograph();
        }

        /// <summary>Soleil haut et ombre claire : les façades n'éteignent plus un côté du terrain, tous les joueurs restent lisibles</summary>
        private static void SetupLight()
        {
            var sun = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
            if (sun == null) return;
            sun.transform.rotation = Quaternion.Euler(72f, -28f, 0f);
            sun.shadowStrength = 0.55f;
            EditorUtility.SetDirty(sun);
        }

        private static PanelSettings EnsurePanel()
        {
            var panel = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelPath);
            if (panel == null)
            {
                panel = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(panel, PanelPath);
            }
            panel.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>("Assets/UI/RaccoonTheme.tss");
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new Vector2Int(1280, 720);
            panel.screenMatchMode = PanelScreenMatchMode.Expand;
            panel.sortingOrder = 10;
            EditorUtility.SetDirty(panel);
            AssetDatabase.SaveAssets();
            return panel;
        }

        private static void Assign(Object target, string property, Object value)
        {
            var serialized = new SerializedObject(target);
            serialized.FindProperty(property).objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        #region Photos
        /// <summary>Refait l'image de chaque map de l'ArenaLoader (à relancer quand une map change)</summary>
        [MenuItem("Raccoon Strikers/Interface/Photographier les maps", priority = 28)]
        public static void Photograph()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(GameScene);
            Directory.CreateDirectory(PreviewFolder);
            foreach (var player in Object.FindObjectsByType<PlayerController>(FindObjectsSortMode.None)) player.gameObject.SetActive(false);

            var paths = new List<string>();
            foreach (var prefab in Object.FindAnyObjectByType<ArenaLoader>().Arenas.Where(a => a != null).ToList())
            {
                var arena = Object.Instantiate(prefab);
                bool facingTeams = arena.goals.Count == 2;
                var texture = facingTeams ? Shoot(58f, false, 8.6f, 816, 452) : Shoot(67.1f, true, 9.2f, 816, 452);
                string path = $"{PreviewFolder}/{prefab.name}.png";
                File.WriteAllBytes(path, texture.EncodeToPNG());
                Object.DestroyImmediate(texture);
                Object.DestroyImmediate(arena.gameObject);
                paths.Add(AssetDatabase.GetAssetPath(prefab));
            }
            AssetDatabase.Refresh();

            foreach (string path in paths)
            {
                string image = $"{PreviewFolder}/{Path.GetFileNameWithoutExtension(path)}.png";
                Import(image);
                var root = PrefabUtility.LoadPrefabContents(path);
                root.GetComponent<ArenaDefinition>().preview = AssetDatabase.LoadAssetAtPath<Texture2D>(image);
                PrefabUtility.SaveAsPrefabAsset(root, path);
                PrefabUtility.UnloadPrefabContents(root);
            }
            EditorSceneManager.OpenScene(GameScene);   // rien de la séance photo ne reste dans la scène
            Debug.Log($"[Interface] {paths.Count} maps photographiées.");
        }

        private static Texture2D Shoot(float pitch, bool orthographic, float size, int width, int height)
        {
            var camera = Camera.main;
            var rotation = Quaternion.Euler(pitch, 0f, 0f);
            camera.orthographic = orthographic;
            camera.orthographicSize = size;
            camera.fieldOfView = 55f;
            float distance = orthographic ? 25f : size / Mathf.Tan(27.5f * Mathf.Deg2Rad);
            camera.transform.SetPositionAndRotation(-(rotation * Vector3.forward) * distance, rotation);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.gray;
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            camera.targetTexture = rt;
            camera.Render();
            camera.Render();      // la première image après un changement de scène peut manquer d'ombres
            RenderTexture.active = rt;
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            texture.Apply();
            RenderTexture.active = null;
            camera.targetTexture = null;
            Object.DestroyImmediate(rt);
            return texture;
        }

        private static void Import(string path)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.maxTextureSize = 1024;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }
        #endregion
    }
}

using System.IO;
using System.Linq;
using Assets.Scripts.CameraRig;
using Assets.Scripts.Match;
using Assets.Scripts.Puck;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Assets.Scripts.EditorTools
{
    /// <summary>
    /// Fait une arène jouable d'une map modélisée dans Blender : copie l'arène générique qui a servi de référence
    /// (mêmes colliders, buts, apparitions, palet), cache ses visuels (sauf le palet) et y pose le FBX de la map.
    /// L'arène est ajoutée à la liste de l'ArenaLoader de la scène de jeu.
    ///
    /// Batch : Unity.exe -batchmode -quit -projectPath . -executeMethod Assets.Scripts.EditorTools.MapArenaBuilder.BuildImpasseBatch
    /// </summary>
    public static class MapArenaBuilder
    {
        private const string GameScene = "Assets/Scenes/SampleScene.unity";
        private const string ImpasseBase = "Assets/Data/Arenas/Arene_1v1.prefab";
        private const string ImpasseFbx = "Assets/3D/fbx/Maps/Impasse/Impasse.fbx";
        private const string ImpasseArena = "Assets/Data/Arenas/Map_Impasse.prefab";
        private const string DecorName = "Decor";

        [MenuItem("Raccoon Strikers/Maps/Construire l'arène Impasse (FBX Blender)", priority = 120)]
        public static void BuildImpasse()
        {
            if (Build(ImpasseBase, ImpasseFbx, ImpasseArena, "L'Impasse") == null) return;
            AddToGameScene(ImpasseArena);
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<GameObject>(ImpasseArena);
        }

        public static void BuildImpasseBatch() => BuildImpasse();

        /// <summary>Crée ou met à jour l'arène outPath : copie de baseArena (une seule fois) + modèle fbx en enfant « Decor »</summary>
        public static ArenaDefinition Build(string baseArena, string fbx, string outPath, string displayName)
        {
            if (!ConfigureModel(fbx)) return null;
            if (AssetDatabase.LoadAssetAtPath<GameObject>(outPath) == null && !AssetDatabase.CopyAsset(baseArena, outPath))
            {
                Debug.LogError($"[Maps] Copie impossible : {baseArena} -> {outPath}");
                return null;
            }

            var root = PrefabUtility.LoadPrefabContents(outPath);
            try
            {
                var old = root.transform.Find(DecorName);
                if (old != null) Object.DestroyImmediate(old.gameObject);

                // Visuels de l'arène générique cachés (colliders, buts, apparitions gardés), sauf le palet
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                    if (r.GetComponentInParent<PuckController>(true) == null && r is not ParticleSystemRenderer)
                        r.enabled = false;

                var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
                var decor = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
                decor.name = DecorName;
                decor.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                decor.transform.localScale = Vector3.one;
                decor.transform.SetAsFirstSibling();
                foreach (var t in decor.GetComponentsInChildren<Transform>(true))
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);

                var definition = root.GetComponent<ArenaDefinition>();
                if (definition != null) definition.displayName = displayName;

                PrefabUtility.SaveAsPrefabAsset(root, outPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[Maps] Arène prête : {outPath}");
            return AssetDatabase.LoadAssetAtPath<ArenaDefinition>(outPath);
        }

        /// <summary>Import du FBX d'une map : décor seul (ni collider, ni caméra, ni lumière, ni animation), matériaux du FBX</summary>
        private static bool ConfigureModel(string fbx)
        {
            if (!(AssetImporter.GetAtPath(fbx) is ModelImporter importer))
            {
                Debug.LogError($"[Maps] FBX introuvable : {fbx} (exporter depuis Blender, voir Blender/README.md)");
                return false;
            }
            importer.addCollider = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importBlendShapes = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            RemapMaterials(fbx, importer);
            importer.SaveAndReimport();
            return true;
        }

        [System.Serializable] private class MaterialEntry { public string name; public float[] color; public float emission; public string texture; public bool decal; }
        [System.Serializable] private class MaterialList { public MaterialEntry[] materials; }

        /// <summary>
        /// Matériaux Unity (URP Lit) d'après &lt;fbx&gt;_materiaux.json écrit par l'export Blender, dans Materiaux/ à côté du FBX :
        /// mêmes noms que dans Blender, couleur et texture peinte (Textures/) reprises à chaque export. Une autre texture posée à la main est gardée.
        /// </summary>
        private static void RemapMaterials(string fbx, ModelImporter importer)
        {
            string jsonPath = Path.ChangeExtension(fbx, null) + "_materiaux.json";
            if (!File.Exists(jsonPath))
            {
                Debug.LogWarning($"[Maps] {jsonPath} absent : matériaux du FBX gardés tels quels");
                return;
            }
            var list = JsonUtility.FromJson<MaterialList>(File.ReadAllText(jsonPath));
            string folder = Path.GetDirectoryName(fbx).Replace('\\', '/') + "/Materiaux";
            if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder(Path.GetDirectoryName(folder).Replace('\\', '/'), "Materiaux");
            string textures = Path.GetDirectoryName(fbx).Replace('\\', '/') + "/Textures";
            ConfigureTextures(textures);
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            foreach (var entry in list.materials)
            {
                string path = $"{folder}/{entry.name}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null)
                {
                    mat = new Material(shader) { name = entry.name };
                    mat.SetFloat("_Smoothness", 0.15f);
                    AssetDatabase.CreateAsset(mat, path);
                }
                // Couleurs de Blender linéaires -> couleur gamma attendue par Material.SetColor
                var color = new Color(entry.color[0], entry.color[1], entry.color[2]).gamma;
                mat.SetColor("_BaseColor", color);
                var current = mat.GetTexture("_BaseMap");
                if (current == null || AssetDatabase.GetAssetPath(current).StartsWith(textures))
                    mat.SetTexture("_BaseMap", string.IsNullOrEmpty(entry.texture) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>($"{textures}/{entry.texture}.png"));
                if (entry.decal) SetupDecal(mat);
                if (entry.emission > 0f)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    mat.SetColor("_EmissionColor", color * entry.emission);
                }
                EditorUtility.SetDirty(mat);
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), entry.name), mat);
            }
            AssetDatabase.SaveAssets();
        }

        /// <summary>Import des textures peintes : elles se répètent, restent nettes en vue rasante ; décalques = transparence</summary>
        private static void ConfigureTextures(string folder)
        {
            if (!AssetDatabase.IsValidFolder(folder)) return;
            foreach (string path in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath))
            {
                string name = Path.GetFileName(path);
                if (!(AssetImporter.GetAtPath(path) is TextureImporter importer) || importer.userData == "impasse-1") continue;
                bool ground = name.StartsWith("Sol_"), decal = name.StartsWith("D_");
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
                importer.mipmapEnabled = true;
                importer.mipMapsPreserveCoverage = false;
                importer.alphaIsTransparency = decal;
                importer.wrapModeU = ground ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                importer.wrapModeV = ground || decal ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                importer.anisoLevel = 8;
                importer.maxTextureSize = ground ? 4096 : 2048;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.userData = "impasse-1";   // réglé une fois : les retouches dans l'inspecteur restent
                importer.SaveAndReimport();
            }
        }

        /// <summary>Décalque : transparent, sans ombre ; il n'écrit pas la profondeur, donc l'encrage ne le cerne pas</summary>
        private static void SetupDecal(Material mat)
        {
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Smoothness", 0f);
            mat.SetFloat("_SpecularHighlights", 0f);
            mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            mat.SetFloat("_EnvironmentReflections", 0f);
            mat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            mat.SetShaderPassEnabled("ShadowCaster", false);
            mat.SetShaderPassEnabled("DepthOnly", false);
        }

        /// <summary>Ajoute l'arène à l'ArenaLoader et les profils de caméra manquants à la caméra de la scène de jeu</summary>
        private static void AddToGameScene(string arenaPath)
        {
            var scene = EditorSceneManager.OpenScene(GameScene);
            RaccoonStrikersSetup.CreateCameraProfiles();
            var arena = AssetDatabase.LoadAssetAtPath<ArenaDefinition>(arenaPath);   // recharger : l'ouverture de la scène décharge les assets
            var loader = Object.FindAnyObjectByType<ArenaLoader>();
            if (loader != null) RaccoonStrikersSetup.AddMissingToList(loader, "arenas", new Object[] { arena });
            else Debug.LogWarning("[Maps] Pas d'ArenaLoader dans la scène de jeu.");

            var cameraTuning = Object.FindAnyObjectByType<CameraTuningController>();
            if (cameraTuning != null)
            {
                var profiles = AssetDatabase.FindAssets("t:CameraProfile", new[] { "Assets/Data/Camera" })
                    .Select(AssetDatabase.GUIDToAssetPath).Where(p => !p.Contains("Melange")).OrderBy(p => p)
                    .Select(AssetDatabase.LoadAssetAtPath<CameraProfile>);
                RaccoonStrikersSetup.AddMissingToList(cameraTuning, "presets", profiles);
            }
            EditorSceneManager.SaveScene(scene);
        }
    }
}

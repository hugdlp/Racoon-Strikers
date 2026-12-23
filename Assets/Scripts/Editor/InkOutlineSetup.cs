using Assets.Scripts.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Assets.Scripts.EditorTools
{
    /// <summary>
    /// Installe l'encrage (idempotent) : <see cref="InkOutlineFeature"/> sur les renderers URP de Assets/Settings
    /// (PC et Mobile) et un <see cref="InkOutline"/> dans le profil de Volume de la scène de jeu, pour le régler
    /// dans l'inspecteur. Batch : <c>Assets.Scripts.EditorTools.InkOutlineSetup.InstallBatch</c>.
    /// </summary>
    public static class InkOutlineSetup
    {
        private const string SettingsFolder = "Assets/Settings";
        private const string ScenePath = "Assets/Scenes/SampleScene.unity";
        private const string SceneProfilePath = SettingsFolder + "/SampleSceneProfile.asset";

        [MenuItem("Raccoon Strikers/Installer l'encrage (contour comics)", priority = 26)]
        public static void Install()
        {
            var shader = Shader.Find(InkOutlineFeature.ShaderName);
            if (shader == null)
            {
                Debug.LogError($"Encrage : shader {InkOutlineFeature.ShaderName} introuvable (Assets/Shaders/InkOutline.shader)");
                return;
            }

            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRendererData", new[] { SettingsFolder }))
            {
                var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(AssetDatabase.GUIDToAssetPath(guid));
                if (data != null) AddFeature(data, shader);
            }

            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(SceneProfilePath);
            if (profile == null) Debug.LogWarning($"Encrage : profil {SceneProfilePath} introuvable, réglages par défaut du code");
            else if (!profile.Has<InkOutline>())
            {
                var ink = profile.Add<InkOutline>(true);
                ink.name = nameof(InkOutline);
                ink.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(ink, profile);
                EditorUtility.SetDirty(profile);
                Debug.Log($"Encrage : réglages ajoutés à {SceneProfilePath}");
            }

            EnableAntialiasing();
            AssetDatabase.SaveAssets();
        }

        /// <summary>Idem + anticrénelage de la caméra de la scène de jeu (scène ouverte et enregistrée)</summary>
        public static void InstallBatch()
        {
            Install();
            var scene = EditorSceneManager.OpenScene(ScenePath);
            if (EnableAntialiasing()) EditorSceneManager.SaveScene(scene);
        }

        /// <summary>
        /// SMAA sur la caméra principale : le trait est net au pixel près, le SMAA lisse ses marches d'escalier sans
        /// l'étaler (le FXAA et le TAA le rendent flou). Vrai si la caméra a changé.
        /// </summary>
        private static bool EnableAntialiasing()
        {
            var camera = Camera.main;
            if (camera == null) return false;
            var data = camera.GetUniversalAdditionalCameraData();
            if (data.antialiasing == AntialiasingMode.SubpixelMorphologicalAntiAliasing) return false;
            Undo.RecordObject(data, "Anticrénelage de l'encrage");
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            EditorUtility.SetDirty(data);
            EditorSceneManager.MarkSceneDirty(camera.gameObject.scene);
            Debug.Log("Encrage : SMAA activé sur la caméra de la scène");
            return true;
        }

        private static void AddFeature(UniversalRendererData data, Shader shader)
        {
            foreach (var existing in data.rendererFeatures)
            {
                if (existing is InkOutlineFeature ink)
                {
                    if (ink.shader != shader)
                    {
                        ink.shader = shader;
                        EditorUtility.SetDirty(ink);
                    }
                    return;
                }
            }

            var feature = ScriptableObject.CreateInstance<InkOutlineFeature>();
            feature.name = "Encrage";
            feature.shader = shader;
            feature.hideFlags |= HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(feature, data);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long localId);

            // Même procédé que l'inspecteur du renderer URP : liste des features + table des identifiants
            var so = new SerializedObject(data);
            var features = so.FindProperty("m_RendererFeatures");
            var map = so.FindProperty("m_RendererFeatureMap");
            features.arraySize++;
            features.GetArrayElementAtIndex(features.arraySize - 1).objectReferenceValue = feature;
            map.arraySize++;
            map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
            so.ApplyModifiedPropertiesWithoutUndo();
            data.SetDirty();
            EditorUtility.SetDirty(data);
            Debug.Log($"Encrage : ajouté au renderer {data.name}");
        }
    }
}

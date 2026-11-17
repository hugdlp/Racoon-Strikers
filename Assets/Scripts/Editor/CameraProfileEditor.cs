using System.IO;
using Assets.Scripts.CameraRig;
using UnityEditor;
using UnityEngine;

namespace Assets.Scripts.EditorTools
{
    /// <summary>Inspecteur d'un profil de caméra : reprise de la caméra de la scène, aperçu hors jeu, import d'un JSON sauvegardé en jeu</summary>
    [CustomEditor(typeof(CameraProfile))]
    public class CameraProfileEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var profile = (CameraProfile)target;

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Reprendre la caméra de la scène", "Copie le point de vue et les réglages de la MatchCamera de la scène ouverte")))
                {
                    var camera = FindAnyObjectByType<MatchCamera>();
                    if (camera == null) EditorUtility.DisplayDialog("Profil de caméra", "Pas de MatchCamera dans la scène ouverte.", "OK");
                    else
                    {
                        Undo.RecordObject(profile, "Reprendre la caméra de la scène");
                        profile.data = CaptureFromScene(camera);
                        EditorUtility.SetDirty(profile);
                    }
                }
                using (new EditorGUI.DisabledScope(Application.isPlaying))
                {
                    if (GUILayout.Button(new GUIContent("Voir dans la scène", "Hors jeu : oriente la caméra de la scène comme ce profil et copie ses réglages dans la MatchCamera")))
                        ApplyToScene(profile.data);
                }
            }

            if (GUILayout.Button(new GUIContent("Importer un JSON", "Réglages sauvegardés depuis le panneau en jeu (" + CameraTuningController.SaveFolder + ")")))
            {
                string path = EditorUtility.OpenFilePanel("Importer un profil de caméra", Directory.Exists(CameraTuningController.SaveFolder) ? CameraTuningController.SaveFolder : "", "json");
                if (!string.IsNullOrEmpty(path))
                {
                    Undo.RecordObject(profile, "Importer un profil de caméra");
                    JsonUtility.FromJsonOverwrite(File.ReadAllText(path), profile);
                    EditorUtility.SetDirty(profile);
                }
            }
        }

        /// <summary>Point de vue (transform, projection) et réglages sérialisés de la MatchCamera de la scène, hors jeu</summary>
        public static CameraProfileData CaptureFromScene(MatchCamera matchCamera)
        {
            var serialized = new SerializedObject(matchCamera);
            var camera = matchCamera.GetComponent<Camera>();
            Vector3 euler = matchCamera.transform.rotation.eulerAngles;
            float Float(string name) => serialized.FindProperty(name).floatValue;
            bool Bool(string name) => serialized.FindProperty(name).boolValue;
            Vector2 bounds = serialized.FindProperty("boundsSize").vector2Value;

            return new CameraProfileData
            {
                pitch = euler.x,
                yaw = euler.y > 180f ? euler.y - 360f : euler.y,
                orthographic = camera.orthographic,
                fieldOfView = camera.fieldOfView,
                puckWeight = Float("puckWeight"),
                padding = Float("padding"),
                minSize = Float("minSize"),
                maxSize = Float("maxSize"),
                lookAhead = Float("lookAhead"),
                arenaAnchor = Float("arenaAnchor"),
                arenaZoom = Float("arenaZoom"),
                zoomOutToArena = Bool("zoomOutToArena"),
                ignoreKnockedOutPlayers = Bool("ignoreKnockedOutPlayers"),
                followSmoothTime = Float("followSmoothTime"),
                zoomSmoothTime = Float("zoomSmoothTime"),
                clampToBounds = Bool("clampToBounds"),
                useArenaBounds = Bool("useArenaBounds"),
                boundsWidth = bounds.x,
                boundsDepth = bounds.y,
                maxShakeOffset = Float("maxShakeOffset"),
                maxShakeRoll = Float("maxShakeRoll"),
                shakeFrequency = Float("shakeFrequency"),
                traumaDecay = Float("traumaDecay"),
            };
        }

        /// <summary>Hors jeu : la caméra de la scène prend le point de vue du profil (vers le centre du monde) et ses réglages</summary>
        private static void ApplyToScene(CameraProfileData data)
        {
            var matchCamera = FindAnyObjectByType<MatchCamera>();
            if (matchCamera == null)
            {
                EditorUtility.DisplayDialog("Profil de caméra", "Pas de MatchCamera dans la scène ouverte.", "OK");
                return;
            }
            var camera = matchCamera.GetComponent<Camera>();
            Undo.RecordObjects(new Object[] { matchCamera, camera, matchCamera.transform }, "Appliquer un profil de caméra");

            var rotation = Quaternion.Euler(data.pitch, data.yaw, 0f);
            float groundHeight = new SerializedObject(matchCamera).FindProperty("groundHeight").floatValue;
            var lookPoint = new Vector3(0f, groundHeight, 0f);
            float distance = data.orthographic ? 10f : data.minSize / Mathf.Tan(data.fieldOfView * 0.5f * Mathf.Deg2Rad);
            matchCamera.transform.SetPositionAndRotation(lookPoint - rotation * Vector3.forward * distance, rotation);
            camera.orthographic = data.orthographic;
            camera.fieldOfView = data.fieldOfView;
            camera.orthographicSize = data.minSize;

            var serialized = new SerializedObject(matchCamera);
            serialized.FindProperty("puckWeight").floatValue = data.puckWeight;
            serialized.FindProperty("padding").floatValue = data.padding;
            serialized.FindProperty("minSize").floatValue = data.minSize;
            serialized.FindProperty("maxSize").floatValue = data.maxSize;
            serialized.FindProperty("lookAhead").floatValue = data.lookAhead;
            serialized.FindProperty("arenaAnchor").floatValue = data.arenaAnchor;
            serialized.FindProperty("arenaZoom").floatValue = data.arenaZoom;
            serialized.FindProperty("zoomOutToArena").boolValue = data.zoomOutToArena;
            serialized.FindProperty("ignoreKnockedOutPlayers").boolValue = data.ignoreKnockedOutPlayers;
            serialized.FindProperty("followSmoothTime").floatValue = data.followSmoothTime;
            serialized.FindProperty("zoomSmoothTime").floatValue = data.zoomSmoothTime;
            serialized.FindProperty("clampToBounds").boolValue = data.clampToBounds;
            serialized.FindProperty("useArenaBounds").boolValue = data.useArenaBounds;
            serialized.FindProperty("boundsSize").vector2Value = new Vector2(data.boundsWidth, data.boundsDepth);
            serialized.FindProperty("maxShakeOffset").floatValue = data.maxShakeOffset;
            serialized.FindProperty("maxShakeRoll").floatValue = data.maxShakeRoll;
            serialized.FindProperty("shakeFrequency").floatValue = data.shakeFrequency;
            serialized.FindProperty("traumaDecay").floatValue = data.traumaDecay;
            serialized.ApplyModifiedProperties();
        }
    }
}

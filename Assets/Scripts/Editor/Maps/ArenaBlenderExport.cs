using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Assets.Scripts.Match;
using UnityEditor;
using UnityEngine;

namespace Assets.Scripts.EditorTools
{
    /// <summary>
    /// Exporte une arène (prefab) en JSON pour servir de référence dans Blender : murs, sol, buts, délimiteurs,
    /// triggers, points d'apparition, point d'engagement, plus un joueur et un palet pour l'échelle.
    /// Coordonnées Unity en mètres (monde du prefab) ; le script Blender (Blender/Tools/arena_reference.py)
    /// les convertit (Y haut → Z haut). Rien n'est modifié dans le projet.
    /// </summary>
    public static class ArenaBlenderExport
    {
        private const string PlayerPrefabPath = "Assets/3D/prefab/Player.prefab";
        private const string PuckPrefabPath = "Assets/3D/prefab/Puck.prefab";

        [Serializable]
        private class ExportData
        {
            public string arena;
            public string exportedAt;
            public List<MeshData> meshes = new();
            public List<Marker> markers = new();
            public List<MeshData> scaleReferences = new();
        }

        [Serializable]
        private class MeshData
        {
            public string name;
            public string path;
            /// <summary>Premier enfant sous la racine (Murs, Buts, Delimiteurs, Sol…), ou "Palet"</summary>
            public string group;
            public string layer;
            public bool isTrigger;
            /// <summary>Vrai si l'objet est visible en jeu (MeshRenderer), faux pour un collider seul</summary>
            public bool visible;
            public List<float> vertices = new();
            public List<int> triangles = new();
        }

        [Serializable]
        private class Marker
        {
            public string name;
            public string kind;
            public int team;
            public float[] position;
            /// <summary>Direction « avant » à plat (vers le centre pour les apparitions, vers le terrain pour les buts)</summary>
            public float[] facing;
            public float[] size;
        }

        [MenuItem("Raccoon Strikers/Maps/Exporter l'arène pour Blender (JSON)")]
        private static void ExportSelected()
        {
            var prefab = Selection.activeGameObject;
            string path = prefab != null ? AssetDatabase.GetAssetPath(prefab) : null;
            if (string.IsNullOrEmpty(path) || prefab.GetComponent<ArenaDefinition>() == null)
            {
                EditorUtility.DisplayDialog("Exporter pour Blender", "Sélectionner un prefab d'arène dans le Project (Assets/Data/Arenas).", "OK");
                return;
            }

            string projectRoot = Path.GetDirectoryName(Application.dataPath);
            string defaultDir = Path.Combine(projectRoot, "Blender", "Maps", "_Ref");
            Directory.CreateDirectory(defaultDir);
            string output = EditorUtility.SaveFilePanel("Exporter l'arène pour Blender", defaultDir, prefab.name + ".json", "json");
            if (string.IsNullOrEmpty(output)) return;

            Export(path, output);
            EditorUtility.RevealInFinder(output);
        }

        /// <summary>
        /// Batch : -executeMethod Assets.Scripts.EditorTools.ArenaBlenderExport.ExportBatch
        /// avec RS_ARENA (nom du prefab, défaut Arene_1v1) et RS_OUT (fichier JSON).
        /// </summary>
        public static void ExportBatch()
        {
            string arena = Environment.GetEnvironmentVariable("RS_ARENA");
            if (string.IsNullOrEmpty(arena)) arena = "Arene_1v1";
            string output = Environment.GetEnvironmentVariable("RS_OUT");
            if (string.IsNullOrEmpty(output))
                output = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Blender", "Maps", "_Ref", arena + ".json");

            string path = ArenaTools.ArenaPrefabPaths().FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == arena);
            if (path == null)
            {
                Debug.LogError($"[ArenaBlenderExport] Prefab d'arène introuvable : {arena}");
                EditorApplication.Exit(1);
                return;
            }

            Export(path, output);
            EditorApplication.Exit(0);
        }

        public static void Export(string prefabPath, string output)
        {
            var data = new ExportData { arena = Path.GetFileNameWithoutExtension(prefabPath), exportedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm") };

            var root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                CollectGeometry(root, data.meshes);
                CollectMarkers(root.GetComponent<ArenaDefinition>(), data.markers);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            AddScaleReference(PlayerPrefabPath, "Joueur", data.scaleReferences);
            AddScaleReference(PuckPrefabPath, "Palet", data.scaleReferences);

            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            File.WriteAllText(output, JsonUtility.ToJson(data, true));
            Debug.Log($"[ArenaBlenderExport] {data.arena} : {data.meshes.Count} objets, {data.markers.Count} repères → {output}");
        }

        private static void CollectGeometry(GameObject root, List<MeshData> meshes)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t == root.transform) continue;
                var filter = t.GetComponent<MeshFilter>();
                var renderer = t.GetComponent<MeshRenderer>();
                var box = t.GetComponent<BoxCollider>();
                string group = GroupOf(root.transform, t);

                if (filter != null && filter.sharedMesh != null && renderer != null)
                {
                    var data = NewMesh(t, group, box != null && box.isTrigger, true);
                    AppendMesh(data, filter.sharedMesh, t.localToWorldMatrix);
                    meshes.Add(data);
                }
                else if (box != null)
                {
                    // Collider sans rendu (délimiteurs, zones devant les buts, triggers de but) : sa boîte
                    var data = NewMesh(t, group, box.isTrigger, false);
                    AppendBox(data, box);
                    meshes.Add(data);
                }
            }
        }

        private static MeshData NewMesh(Transform t, string group, bool isTrigger, bool visible) => new()
        {
            name = t.name,
            path = PathOf(t),
            group = t.CompareTag("Puck") || t.GetComponentInParent<Puck.PuckController>(true) != null ? "Palet" : group,
            layer = LayerMask.LayerToName(t.gameObject.layer),
            isTrigger = isTrigger,
            visible = visible,
        };

        private static void AddScaleReference(string prefabPath, string label, List<MeshData> list)
        {
            var root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                // Corps seulement : on écarte les décalcomanies au sol et les visuels de charge
                var renderers = root.GetComponentsInChildren<MeshRenderer>(true)
                    .Where(r => r.enabled && HasMesh(r) && !r.name.ToLowerInvariant().Contains("decal"));
                foreach (var r in renderers)
                {
                    var data = new MeshData { name = $"{label} ({r.name})", path = PathOf(r.transform), group = label, layer = LayerMask.LayerToName(r.gameObject.layer), visible = true };
                    AppendMesh(data, r.GetComponent<MeshFilter>().sharedMesh, r.transform.localToWorldMatrix);
                    list.Add(data);
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static bool HasMesh(Component c)
        {
            var filter = c.GetComponent<MeshFilter>();
            return filter != null && filter.sharedMesh != null;
        }

        private static void CollectMarkers(ArenaDefinition arena, List<Marker> markers)
        {
            if (arena == null) return;
            Vector3 center = arena.puckSpawn != null ? arena.puckSpawn.position : arena.transform.position;
            markers.Add(new Marker { name = "Engagement", kind = "puckSpawn", team = -1, position = Vec(center), facing = Vec(Vector3.right) });

            for (int team = 0; team < arena.goals.Count; team++)
            {
                var slot = arena.goals[team];
                if (slot.goal != null)
                {
                    var bounds = slot.goal.bounds;
                    var toCenter = Flat(center - bounds.center);
                    markers.Add(new Marker { name = $"But equipe {team + 1}", kind = "goal", team = team, position = Vec(bounds.center), facing = Vec(toCenter), size = Vec(bounds.size) });
                }

                for (int i = 0; i < slot.spawnPoints.Count; i++)
                {
                    var point = slot.spawnPoints[i];
                    if (point == null) continue;
                    var facing = Flat(center - point.position);
                    markers.Add(new Marker { name = $"Apparition E{team + 1} J{i + 1}", kind = "spawn", team = team, position = Vec(point.position), facing = Vec(facing == Vector3.zero ? point.right : facing) });
                }
            }
        }

        private static void AppendMesh(MeshData data, Mesh mesh, Matrix4x4 toWorld)
        {
            foreach (var v in mesh.vertices) AddVertex(data, toWorld.MultiplyPoint3x4(v));
            data.triangles.AddRange(mesh.triangles);
        }

        private static void AppendBox(MeshData data, BoxCollider box)
        {
            var toWorld = box.transform.localToWorldMatrix;
            Vector3 c = box.center, h = box.size * 0.5f;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? -h.x : h.x, (i & 2) == 0 ? -h.y : h.y, (i & 4) == 0 ? -h.z : h.z);
                AddVertex(data, toWorld.MultiplyPoint3x4(c + corner));
            }
            // 12 triangles, sens horaire vu de l'extérieur (convention Unity)
            data.triangles.AddRange(new[]
            {
                0, 2, 3, 0, 3, 1, // -Z
                4, 5, 7, 4, 7, 6, // +Z
                0, 4, 6, 0, 6, 2, // -X
                1, 3, 7, 1, 7, 5, // +X
                0, 1, 5, 0, 5, 4, // -Y
                2, 6, 7, 2, 7, 3, // +Y
            });
        }

        private static void AddVertex(MeshData data, Vector3 v)
        {
            data.vertices.Add(v.x);
            data.vertices.Add(v.y);
            data.vertices.Add(v.z);
        }

        private static string GroupOf(Transform root, Transform t)
        {
            while (t.parent != null && t.parent != root) t = t.parent;
            return t.name;
        }

        private static string PathOf(Transform t)
        {
            var parts = new List<string>();
            for (; t != null; t = t.parent) parts.Add(t.name);
            parts.Reverse();
            return string.Join("/", parts);
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.zero;
        }

        private static float[] Vec(Vector3 v) => new[] { v.x, v.y, v.z };
    }
}

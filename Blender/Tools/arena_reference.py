"""
Construit (ou met à jour) un .blend de travail de map à partir d'une arène exportée par Unity
(menu Raccoon Strikers > Maps > Exporter l'arène pour Blender (JSON)).

Contenu créé :
  - collection « REF <arène> (ne pas exporter) » : sol, murs, buts, délimiteurs, palet,
    repères (engagement, buts, apparitions) et un joueur à chaque apparition pour l'échelle.
    Objets non sélectionnables et exclus du rendu : ils ne servent qu'à caler la map.
  - collection de travail (nom de la map), vide au premier lancement, jamais touchée ensuite.
  - caméras « Camera jeu » (vue de la scène de jeu : orthographique, plongée 67.1°).

Relancer le script sur un .blend existant ne remplace que la collection REF et les caméras.

Ligne de commande (depuis la racine du projet) :
  blender -b --python Blender/Tools/arena_reference.py -- \
      --json Blender/Maps/_Ref/Arene_1v1.json --blend Blender/Maps/Impasse/Impasse.blend --name Impasse

Repères : 1 unité Blender = 1 mètre = 1 unité Unity. Unity (x, y haut, z) → Blender (-x, -z, y haut) :
c'est la conversion que l'export FBX par défaut de Blender (Forward -Z, Up Y) annule exactement, donc une map
calée sur la REF arrive dans Unity à la bonne place sans rien tourner (vérifié par import dans Unity).
Conséquence : le haut de l'écran en jeu est vers -Y dans Blender. Pour composer, regarder par « Camera jeu »
(pavé numérique 0).
"""

import argparse
import json
import math
import os
import sys

import bpy
import bmesh
from mathutils import Vector

# Réglages de la caméra de SampleScene (Main Camera + MatchCamera)
CAMERA_PITCH = 67.1      # plongée en degrés sous l'horizontale
CAMERA_YAW = 0.0
CAMERA_SIZES = {"Camera jeu (zoom max)": 7.0, "Camera jeu (zoom min)": 5.0}  # orthographicSize Unity (minSize / maxSize)
RESOLUTION = (1920, 1080)

COLORS = {
    "Sol": (0.78, 0.78, 0.74, 1.0),
    "Socle": (0.35, 0.35, 0.35, 1.0),
    "Murs": (0.45, 0.45, 0.5, 1.0),
    "Buts": (0.95, 0.95, 0.95, 1.0),
    "Delimiteurs": (1.0, 0.8, 0.1, 1.0),
    "Palet": (0.1, 0.1, 0.1, 1.0),
    "Joueur": (0.9, 0.5, 0.2, 1.0),
    "Trigger": (0.2, 0.9, 0.4, 0.4),
}
TEAM_COLORS = [(0.2, 0.45, 0.95, 1.0), (0.95, 0.3, 0.3, 1.0), (0.4, 0.85, 0.3, 1.0), (0.95, 0.85, 0.2, 1.0)]


def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--json", required=True)
    parser.add_argument("--blend", required=True)
    parser.add_argument("--name", default="Map")
    return parser.parse_args(argv)


def to_blender(x, y, z):
    return Vector((-x, -z, y))


def material(name, color):
    mat = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    mat.diffuse_color = color
    return mat


def child_collection(parent, name):
    coll = bpy.data.collections.get(name)
    if coll is None:
        coll = bpy.data.collections.new(name)
    if coll.name not in parent.children:
        parent.children.link(coll)
    return coll


def remove_collection(coll):
    for child in list(coll.children):
        remove_collection(child)
    for obj in list(coll.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    bpy.data.collections.remove(coll)


def build_mesh(name, flat_vertices, triangles, offset=Vector()):
    verts = [to_blender(*flat_vertices[i:i + 3]) + offset for i in range(0, len(flat_vertices), 3)]
    mesh = bpy.data.meshes.new(name)
    bm = bmesh.new()
    bm_verts = [bm.verts.new(v) for v in verts]
    for i in range(0, len(triangles), 3):
        a, b, c = triangles[i:i + 3]
        try:
            # Changement de repère main gauche → main droite : on inverse l'ordre pour garder les normales vers l'extérieur
            bm.faces.new((bm_verts[a], bm_verts[c], bm_verts[b]))
        except ValueError:
            pass  # face en double
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bm.to_mesh(mesh)
    bm.free()
    return mesh


def lock(obj):
    obj.hide_select = True
    obj.hide_render = True


def build_reference(data, root):
    groups = {}

    def group(name):
        if name not in groups:
            groups[name] = child_collection(root, f"REF {name}")
        return groups[name]

    team_goal = 0
    for m in data["meshes"]:
        name = m["name"]
        grp = m["group"]
        if m["isTrigger"]:
            grp_key, color_key = "Buts", "Trigger"
            name = f"{name} (trigger)"
        else:
            grp_key, color_key = grp, grp
        mesh = build_mesh(name, m["vertices"], m["triangles"])
        obj = bpy.data.objects.new(name, mesh)
        group(grp_key).objects.link(obj)

        color = COLORS.get(color_key, (0.6, 0.6, 0.6, 1.0))
        if m["isTrigger"]:
            color = TEAM_COLORS[team_goal % len(TEAM_COLORS)]
            team_goal += 1
        obj.data.materials.append(material(f"REF_{color_key}", color))
        obj.color = color
        if m["isTrigger"] or not m["visible"]:
            obj.display_type = "WIRE"   # collider sans rendu en jeu : délimiteur invisible, zone de but
            obj.show_in_front = True
        lock(obj)

    markers = group("Reperes")
    spawns = []
    for k in data["markers"]:
        pos = to_blender(*k["position"])
        facing = to_blender(*k["facing"])
        empty = bpy.data.objects.new(k["name"], None)
        empty.location = pos
        if k["kind"] == "spawn":
            empty.empty_display_type = "SINGLE_ARROW"
            empty.empty_display_size = 1.0
            # La flèche d'un empty pointe en +Z : on la couche vers la direction de jeu
            empty.rotation_euler = (math.radians(90), 0, math.atan2(facing.y, facing.x) + math.radians(90))
            spawns.append((pos, facing, k["team"]))
        elif k["kind"] == "goal":
            empty.empty_display_type = "CUBE"
            size = to_blender(*k["size"]) if k.get("size") else Vector((1, 1, 1))
            empty.scale = size / 2
        else:
            empty.empty_display_type = "PLAIN_AXES"
            empty.empty_display_size = 0.5
        markers.objects.link(empty)
        lock(empty)

    # Un joueur à chaque apparition, tourné vers le centre (avant du joueur = +X local dans Unity, donc -X une fois converti)
    scale = group("Echelle joueurs")
    player_parts = [r for r in data.get("scaleReferences", []) if r["group"] == "Joueur"]
    for pos, facing, team in spawns:
        angle = math.atan2(facing.y, facing.x) - math.pi
        for part in player_parts:
            mesh = build_mesh(part["name"], part["vertices"], part["triangles"])
            obj = bpy.data.objects.new(f"{part['name']} E{team + 1}", mesh)
            obj.location = pos + Vector((0, 0, 0.17))  # le centre du joueur est à mi-hauteur
            obj.rotation_euler = (0, 0, angle)
            color = TEAM_COLORS[team % len(TEAM_COLORS)]
            obj.data.materials.append(material(f"REF_Joueur_E{team + 1}", color))
            obj.color = color
            scale.objects.link(obj)
            lock(obj)


def build_cameras(scene):
    for name, size in CAMERA_SIZES.items():
        old = bpy.data.objects.get(name)
        if old is not None:
            bpy.data.objects.remove(old, do_unlink=True)
        cam_data = bpy.data.cameras.new(name)
        cam_data.type = "ORTHO"
        aspect = RESOLUTION[0] / RESOLUTION[1]
        cam_data.ortho_scale = 2 * size * max(aspect, 1)  # Blender : largeur ; Unity : demi-hauteur
        cam_data.clip_end = 200
        cam = bpy.data.objects.new(name, cam_data)
        pitch = math.radians(CAMERA_PITCH)
        yaw = math.radians(CAMERA_YAW)
        # Avant de la caméra Unity (sin yaw, 0, cos yaw) converti : (-sin yaw, -cos yaw) à plat
        direction = Vector((-math.sin(yaw) * math.cos(pitch), -math.cos(yaw) * math.cos(pitch), -math.sin(pitch)))
        cam.location = -direction * 30
        cam.rotation_euler = (math.radians(90) - pitch, 0, math.pi - yaw)
        scene.collection.objects.link(cam)
    scene.camera = bpy.data.objects[next(iter(CAMERA_SIZES))]
    scene.render.resolution_x, scene.render.resolution_y = RESOLUTION


def main():
    args = parse_args()
    data = json.load(open(args.json, encoding="utf-8"))
    blend = os.path.abspath(args.blend)

    if os.path.exists(blend):
        bpy.ops.wm.open_mainfile(filepath=blend)
    else:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        scene = bpy.context.scene
        scene.unit_settings.system = "METRIC"
        scene.unit_settings.scale_length = 1.0
        # Lumière de travail
        sun = bpy.data.objects.new("Soleil", bpy.data.lights.new("Soleil", "SUN"))
        sun.rotation_euler = (math.radians(40), 0, math.radians(30))
        scene.collection.objects.link(sun)

    scene = bpy.context.scene
    ref_name = f"REF {data['arena']} (ne pas exporter)"
    old = bpy.data.collections.get(ref_name)
    if old is not None:
        remove_collection(old)
    ref = bpy.data.collections.new(ref_name)
    scene.collection.children.link(ref)
    ref.color_tag = "COLOR_01"
    build_reference(data, ref)

    work = bpy.data.collections.get(args.name)
    if work is None:
        work = bpy.data.collections.new(args.name)
        scene.collection.children.link(work)
        work.color_tag = "COLOR_04"

    build_cameras(scene)

    # La collection de travail est la collection active à l'ouverture
    layer = bpy.context.view_layer.layer_collection.children.get(work.name)
    if layer is not None:
        bpy.context.view_layer.active_layer_collection = layer

    os.makedirs(os.path.dirname(blend), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=blend)
    print(f"[arena_reference] {data['arena']} -> {blend}")


main()

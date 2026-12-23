"""
Exporte la collection de travail d'une map (sans la collection REF) en FBX pour Unity.

Dans Blender : onglet Scripting > ouvrir ce fichier > Run Script (exporte la collection active),
ou en ligne de commande depuis la racine du projet :
  blender -b Blender/Maps/Impasse/Impasse.blend --python Blender/Tools/export_map_fbx.py -- --collection Impasse

Sortie par défaut : Assets/3D/fbx/Maps/<collection>/<collection>.fbx (le dossier du projet Unity est
retrouvé à partir de l'emplacement du .blend). Réglages d'axes vérifiés par import dans Unity : un objet en
Blender (x, y, z haut) arrive en Unity à (-x, z haut, -y), à l'échelle 1, sans rotation. C'est l'inverse de la
conversion de arena_reference.py : une map calée sur la REF tombe pile sur l'arène dans Unity.
"""

import argparse
import json
import os
import sys

import bpy


def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--collection", default=None, help="collection à exporter (défaut : collection active)")
    parser.add_argument("--out", default=None, help="fichier FBX (défaut : Assets/3D/fbx/Maps/<collection>/<collection>.fbx)")
    return parser.parse_args(argv)


def project_root():
    path = os.path.dirname(bpy.data.filepath)
    while path and not os.path.isdir(os.path.join(path, "Assets")):
        parent = os.path.dirname(path)
        if parent == path:
            return None
        path = parent
    return path


def all_objects(coll):
    objs = set(coll.objects)
    for child in coll.children:
        objs |= all_objects(child)
    return objs


def main():
    args = parse_args()
    coll = bpy.data.collections.get(args.collection) if args.collection else bpy.context.view_layer.active_layer_collection.collection
    if coll is None or coll == bpy.context.scene.collection:
        raise RuntimeError("Collection à exporter introuvable : choisir la collection de la map (pas la scène)")
    if coll.name.startswith("REF "):
        raise RuntimeError("La collection REF ne s'exporte pas : choisir la collection de la map")

    out = args.out
    if out is None:
        root = project_root()
        if root is None:
            raise RuntimeError("Projet Unity introuvable : enregistrer le .blend dans le dossier du projet ou passer --out")
        out = os.path.join(root, "Assets", "3D", "fbx", "Maps", coll.name, coll.name + ".fbx")
    os.makedirs(os.path.dirname(out), exist_ok=True)

    # Les repères (boîtes en fil de fer des bâtiments et des ouvertures, propriété « repere ») ne partent jamais dans le jeu
    objects = [o for o in all_objects(coll) if (o.visible_get() or bpy.app.background) and o.get("repere") is None]
    for o in bpy.context.view_layer.objects:
        o.select_set(False)
    for o in objects:
        o.hide_select = False
        o.select_set(True)

    # « Carton.006 » (objet copié-collé depuis un autre .blend) = « Carton » s'ils ont la même couleur : un seul matériau dans Unity
    def couleur(m):
        bsdf = m.node_tree.nodes.get("Principled BSDF") if m.node_tree else None
        return [round(c, 3) for c in (bsdf.inputs["Base Color"].default_value if bsdf else m.diffuse_color)[:3]]

    for o in objects:
        for slot in getattr(o, "material_slots", []):
            m = slot.material
            base = bpy.data.materials.get(m.name[:-4]) if m and m.name[-4:-3] == "." and m.name[-3:].isdigit() else None
            if base is not None and couleur(base) == couleur(m):
                slot.material = base

    bpy.ops.export_scene.fbx(
        filepath=out,
        use_selection=True,
        object_types={"MESH", "EMPTY", "ARMATURE", "OTHER"},
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_UNITS",
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=True,
        use_mesh_modifiers=True,
        mesh_smooth_type="FACE",
        add_leaf_bones=False,
        bake_anim=False,
    )
    # Couleurs des matériaux à côté du FBX : Unity crée ses matériaux d'après ce fichier (le FBX ne les transmet
    # pas de façon fiable). Couleurs linéaires (celles de Blender), émission éventuelle.
    mats = {}
    for o in objects:
        for slot in getattr(o, "material_slots", []):
            m = slot.material
            if m is None or m.name in mats:
                continue
            color, emission = list(m.diffuse_color[:3]), 0.0
            bsdf = m.node_tree.nodes.get("Principled BSDF") if m.node_tree else None
            if bsdf is not None:
                color = list(bsdf.inputs["Base Color"].default_value[:3])
                if "Emission Strength" in bsdf.inputs:
                    emission = float(bsdf.inputs["Emission Strength"].default_value)
            # Texture posée par habiller.py : le fichier Textures/<nom>.png à côté du FBX ; décalque = matériau transparent
            tex = m.node_tree.nodes.get("Texture") if m.node_tree else None
            image = os.path.splitext(os.path.basename(bpy.path.abspath(tex.image.filepath)))[0] if tex and tex.image else ""
            mats[m.name] = {"color": [round(c, 4) for c in color], "emission": emission, "texture": image,
                            "decal": m.name.startswith("D_")}
    json_path = os.path.splitext(out)[0] + "_materiaux.json"
    with open(json_path, "w", encoding="utf-8") as f:
        json.dump({"materials": [{"name": k, **v} for k, v in sorted(mats.items())]}, f, indent=1, ensure_ascii=False)
    print(f"[export_map_fbx] {len(objects)} objets de « {coll.name} » -> {out} ({len(mats)} matériaux -> {json_path})")


main()

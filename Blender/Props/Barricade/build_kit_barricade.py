"""
Kit de barricade de l'Impasse : crée Kit_Barricade.blend, un catalogue d'objets à retoucher et à assembler à la main.

    blender -b --factory-startup --python Blender/Props/Barricade/build_kit_barricade.py

À lancer UNE fois : ensuite le .blend appartient à l'artiste. Si le fichier existe déjà, le script n'y touche pas et
écrit Kit_Barricade_nouveau.blend à côté (pour y prendre de nouveaux objets). Option : -- --sortie <chemin>.
"""
import math
import os
import sys
import uuid

import bpy
from mathutils import Vector

ICI = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, ICI)
sys.dont_write_bytecode = True
import kit_outils as K                                                  # noqa: E402
import kit_barrieres_plots, kit_poubelles, kit_mobilier, kit_divers     # noqa: E402,F401,E401

K.lire_palette(os.path.join(ICI, "..", "..", "Maps", "Impasse", "build_impasse.py"))
K.PALETTE.update({
    "Email": (0.86, 0.87, 0.85), "Ecran": (0.13, 0.17, 0.18), "Papier": (0.88, 0.87, 0.82), "Mousse": (0.86, 0.72, 0.40),
    "Tissu_Bleu": (0.20, 0.27, 0.40), "Tissu_Brun": (0.45, 0.29, 0.20), "Matelas": (0.82, 0.80, 0.74), "Tache_Matelas": (0.64, 0.54, 0.38),
    "Carton_Interieur": (0.50, 0.38, 0.25), "Scotch_Carton": (0.74, 0.62, 0.42), "Sac_Transparent": (0.62, 0.72, 0.62),
    "Marbre": (0.80, 0.79, 0.76), "Formica_Jaune": (0.90, 0.77, 0.42), "Cannage": (0.74, 0.60, 0.38), "Butane": (0.16, 0.38, 0.58),
    "Verre_Brun": (0.28, 0.15, 0.06), "Toile": (0.68, 0.59, 0.43), "Cuir": (0.42, 0.24, 0.13), "Geranium": (0.86, 0.14, 0.20),
    "Tomate": (0.80, 0.16, 0.09), "Bache_Bleue": (0.12, 0.33, 0.62), "Sol_Kit": (0.42, 0.42, 0.41), "Repere": (0.95, 0.75, 0.10),
})
FAMILLES = ["Barrieres", "Plots", "Poubelles", "Chaises", "Tables", "Palettes", "Cartons", "Pots", "Panneaux", "Encombrants", "Liens"]

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
sortie = args[args.index("--sortie") + 1] if "--sortie" in args else os.path.join(ICI, "Kit_Barricade.blend")
if os.path.exists(sortie) and "--sortie" not in args:
    sortie = os.path.join(ICI, "Kit_Barricade_nouveau.blend")
    print("[kit] Kit_Barricade.blend existe déjà, il n'est pas modifié ->", sortie)

# --- Scène vide -------------------------------------------------------------------------------------------------
for o in list(bpy.data.objects):
    bpy.data.objects.remove(o)
for c in list(bpy.data.collections):
    bpy.data.collections.remove(c)
scene = bpy.context.scene
scene.name = "Kit"
scene.unit_settings.system = "METRIC"
scene.view_settings.view_transform = "Standard"                          # couleurs telles que dans la palette


def coll(nom, parent):
    c = bpy.data.collections.new(nom)
    parent.children.link(c)
    return c


kit = coll("Kit", scene.collection)
reperes = coll("Reperes (ne pas exporter)", scene.collection)
montage = coll("Mes barricades", scene.collection)
montage.color_tag = "COLOR_04"
kit.color_tag, reperes.color_tag = "COLOR_05", "COLOR_01"


def etiquette(texte, loc, h, mat="Papier"):
    cu = bpy.data.curves.new("Etiquette", "FONT")
    cu.body, cu.size, cu.extrude = texte, h, 0.003
    loc = (loc[0], loc[1], 0.004)
    cu.materials.append(K.materiau(mat))
    o = bpy.data.objects.new("Etiquette", cu)
    o.location = loc
    reperes.objects.link(o)
    o.hide_select = True
    return o


# --- Objets : une rangée par famille ------------------------------------------------------------------------------
catalogues = {f: str(uuid.uuid5(uuid.NAMESPACE_URL, "racoon-strikers/kit/" + f)) for f in FAMILLES}
y, total, liste = 0.0, 0, []
xmax = 0.0
for fam in FAMILLES:
    cf = coll(fam, kit)
    props = [r for r in K.REGISTRE if r[0] == fam]
    prets, prof = [], 0.0
    for _, nom, infos, fn in props:
        p = K.Prop(nom, fam, infos)
        fn(p)
        c = coll(nom, cf)
        for o in p.pieces:
            c.objects.link(o)
        prets.append((p, c))
    bpy.context.view_layer.update()
    dims = []
    for p, c in prets:
        pts = [o.matrix_world @ v.co for o in p.pieces for v in o.data.vertices]
        mn, mx = (Vector([f(q[i] for q in pts) for i in range(3)]) for f in (min, max))
        dims.append((mn, mx))
        if abs(mn.z) > 0.012 and fam != "Liens":
            print(f"[kit] {p.nom} : le bas est à z = {mn.z:.3f}")
    avant, arriere = max(-d[0].y for d in dims), max(d[1].y for d in dims)
    y += avant + 0.75
    x = 0.0
    for (p, c), (mn, mx) in zip(prets, dims):
        x += max(0.35, -mn.x)
        o = p.pieces[0]
        o.location += Vector((x, y, 0))
        c.instance_offset = (x, y, 0)
        c.asset_mark()
        c.asset_data.catalog_id = catalogues[fam]
        c.asset_data.description = p.infos
        c.asset_data.tags.new("barricade")
        d = mx - mn
        faces = sum(len(q.data.polygons) for q in p.pieces)
        etiquette(f"{p.nom.replace('_', ' ')}\n{d.x:.2f} x {d.y:.2f} x {d.z:.2f} m", (x + min(-0.35, mn.x), y - avant - 0.14, 0.002), 0.09)
        liste.append((fam, p.nom, d, faces, c))
        total += faces
        x += max(0.35, mx.x) + 0.45
    xmax = max(xmax, x)
    etiquette(fam.upper(), (-2.6, y, 0.002), 0.34, "Repere")
    y += arriere
print(f"[kit] {len(liste)} objets, {total} faces")

# --- Repères : sol, hauteurs de barricade de l'Impasse, raton ----------------------------------------------------------
g = K.Geo()
g.box(xmax / 2 - 1.2, y / 2, -0.02, xmax + 4.5, y + 3.0, 0.02, "Sol_Kit")
r = K.Prop("Sol", "")
r.piece(g)
g = K.Geo()
for h, t in ((0.5, 0.012), (0.8, 0.012)):      # côté caméra : 50 cm ; mur du haut : 80 cm
    for dy in (0, 0.5):
        g.box(-3.4, 1.0 + dy, h - t, 1.2, t, t, "Repere")
    for dx in (-0.6, 0.6):
        g.box(-3.4 + dx, 1.25, h - t, t, 0.5, t, "Repere")
for dx in (-0.6, 0.6):
    for dy in (0, 0.5):
        g.box(-3.4 + dx, 1.0 + dy, 0, 0.012, 0.012, 0.8, "Repere")
rh = K.Prop("Hauteurs_Barricade", "")
rh.piece(g)
g = K.Geo()                                     # gabarit du raton (boîte du joueur en jeu : 0.25 x 0.35 x 0.33)
g.box(-3.4, 1.25, 0, 0.25, 0.35, 0.33, "Volet_Gris_Passe")
rr = K.Prop("Gabarit_Raton", "")
rr.piece(g, biseau=0.05)
for q in (r, rh, rr):
    for o in q.pieces:
        reperes.objects.link(o)
        o.hide_select = True
etiquette("Gabarit : un raton,\nhauteur max côté caméra 0.50 m,\nmur du haut 0.80 m", (-4.0, 0.45, 0.002), 0.09)

# --- Affichage : vue ombrée en couleurs de matériaux -----------------------------------------------------------------
sh = scene.display.shading
sh.light, sh.color_type, sh.show_cavity, sh.show_object_outline = "STUDIO", "MATERIAL", True, True
for screen in bpy.data.screens:
    for area in screen.areas:
        for sp in area.spaces:
            if sp.type == "VIEW_3D":
                sp.shading.type, sp.shading.color_type, sp.shading.show_cavity, sp.shading.show_object_outline = "SOLID", "MATERIAL", True, True
                sp.clip_end = 500
                rv = sp.region_3d
                if rv:
                    rv.view_location, rv.view_distance, rv.view_perspective = (xmax * 0.35, y * 0.3, 0), 16, "PERSP"
                    rv.view_rotation = Vector((0, 0.75, -0.66)).to_track_quat("-Z", "Y")

# --- Vignettes des assets ----------------------------------------------------------------------------------------------
vign = os.path.join(bpy.app.tempdir or ICI, "vignettes")
if "--vignettes" in args:
    vign = args[args.index("--vignettes") + 1]
os.makedirs(vign, exist_ok=True)
scene.render.engine = "BLENDER_WORKBENCH"
scene.render.resolution_x = scene.render.resolution_y = 400
scene.render.film_transparent = True
cd = bpy.data.cameras.new("tmp")
cam = bpy.data.objects.new("tmp", cd)
scene.collection.objects.link(cam)
scene.camera = cam
cd.lens, cd.clip_end = 60, 500
reperes.hide_render = True
for *_, c in liste:
    c.hide_render = True
for fam, nom, d, faces, c in liste:
    c.hide_render = False
    pts = [o.matrix_world @ v.co for o in c.objects for v in o.data.vertices]
    mn, mx = (Vector([f(q[i] for q in pts) for i in range(3)]) for f in (min, max))
    dirn = Vector((-0.55, -1, 0.75)).normalized()
    centre = (mn + mx) / 2
    cam.rotation_euler = (-dirn).to_track_quat("-Z", "Y").to_euler()
    cam.location = centre + dirn * 10
    bpy.context.view_layer.update()
    inv = cam.matrix_world.to_3x3().transposed()
    r_ = max(max(abs((inv @ (q - centre)).x), abs((inv @ (q - centre)).y)) for q in pts)
    cam.location = centre + dirn * (r_ * 1.12 / math.tan(cd.angle / 2) + r_ * 0.5)
    scene.render.filepath = os.path.join(vign, f"{nom}.png")
    bpy.ops.render.render(write_still=True)
    with bpy.context.temp_override(id=c):
        bpy.ops.ed.lib_id_load_custom_preview(filepath=scene.render.filepath)
    c.hide_render = True
for *_, c in liste:
    c.hide_render = False
reperes.hide_render = False
bpy.data.objects.remove(cam)
bpy.data.cameras.remove(cd)
scene.render.film_transparent = False

with open(os.path.join(os.path.dirname(os.path.abspath(sortie)), "blender_assets.cats.txt"), "w", encoding="utf-8") as f:
    f.write("VERSION 1\n\n" + "".join(f"{i}:Barricade/{n}:Barricade-{n}\n" for n, i in catalogues.items()))
bpy.context.view_layer.active_layer_collection = bpy.context.view_layer.layer_collection.children["Mes barricades"]
bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(sortie), compress=True)
print("[kit] enregistré :", sortie)

"""
Bouche les trous des barricades de Impasse.blend : cartons à la taille du trou, coincés entre les objets déjà
posés, et palettes dressées derrière (aucun objet n'est déplacé). Un objet Blender par objet, dans une collection « Bouche-trous » par mur.

  blender -b Blender/Maps/Impasse/Impasse.blend --python Blender/Maps/Impasse/boucher_trous.py

Un mur qui a déjà sa collection « Bouche-trous » est laissé tel quel (les retouches restent) : la supprimer pour recommencer.
"""
import math
import os
import sys

import bpy
from mathutils import Euler, Matrix, Vector

ICI = os.path.dirname(os.path.abspath(__file__)) if "__file__" in globals() else os.path.dirname(bpy.data.filepath)
sys.path.insert(0, os.path.normpath(os.path.join(ICI, "..", "..", "Props", "Barricade")))
sys.dont_write_bytecode = True
from blocs_outils import Bloc, arbre, boite      # noqa: E402

MURS = {   # nom : (départ, le long du mur, vers l'extérieur), comme dans build_impasse.py
    "Mur_Haut": ((8.662, -5.071, 0), (-1, 0, 0), (0, -1, 0)), "Mur_Bas": ((-8.662, 5.071, 0), (1, 0, 0), (0, 1, 0)),
    "Mur_Gauche_Bas": ((7.652, 5.071, 0), (0, -1, 0), (1, 0, 0)), "Mur_Gauche_Haut": ((7.652, -1.65, 0), (0, -1, 0), (1, 0, 0)),
    "Mur_Droite_Haut": ((-7.652, -5.071, 0), (0, 1, 0), (-1, 0, 0)), "Mur_Droite_Bas": ((-7.652, 1.65, 0), (0, 1, 0), (-1, 0, 0)),
}
DEB = dict(rx=97)              # palette dressée dans sa longueur, appuyée vers le terrain
FIN = dict(ry=83, rz=90)       # palette dressée dans sa largeur
# Carton coincé dans la ligne, à la taille du trou : (début, fin) le long du mur, recul v, profondeur, hauteur
# Objet derrière la ligne : position le long du mur ; il part de v (1.75 m) et avance jusqu'au contact
C = "Carton"
TROUS = {
    "Mur_Haut": [(C, (2.45, 2.65), 0.05, 0.36, 0.74), (C, (4.70, 4.94), 0.04, 0.40, 0.82), (C, (6.58, 6.64), 0.05, 0.50, 0.78),
                 (C, (7.215, 7.305), 0.05, 0.45, 0.86), (C, (8.605, 8.655), 0.05, 0.40, 0.70), (C, (9.83, 9.915), 0.26, 0.35, 0.76),
                 (C, (11.91, 12.05), 0.04, 0.38, 0.66), (C, (12.63, 12.675), 0.05, 0.45, 0.72), (C, (14.69, 14.91), 0.05, 0.36, 0.60),
                 (C, (15.955, 16.0), 0.05, 0.35, 0.74),
                 ("Palette_Europe", 0.75, DEB), ("Palette_Cassee", 1.98, dict(rz=-3, **DEB)), ("Palette_Perdue", 7.75, dict(rx=95)),
                 ("Palette_Bleue", 10.55, dict(rz=2, **DEB)), ("Palette_Europe", 11.95, dict(rz=-2, **DEB))],
    "Mur_Bas": [(C, (1.74, 2.02), 0.61, 0.32, 0.62), (C, (8.63, 9.03), 0.61, 0.36, 0.66), (C, (10.41, 10.53), 0.42, 0.33, 0.76),
                (C, (10.62, 11.02), 0.26, 0.33, 0.38), (C, (11.56, 11.94), 0.26, 0.33, 0.36), (C, (13.115, 13.225), 0.05, 0.40, 0.70),
                (C, (13.27, 13.61), 0.80, 0.22, 0.72), (C, (14.87, 15.22), 0.80, 0.22, 0.66), (C, (15.355, 15.445), 0.08, 0.42, 0.72),
                (C, (16.31, 16.39), 0.14, 0.35, 0.64),
                ("Palette_Bleue", 7.08, dict(rz=2, **DEB)), ("Palette_Europe", 8.14, FIN)],
    "Mur_Gauche_Bas": [(C, (0.89, 1.07), 0.05, 0.36, 0.72), (C, (2.755, 2.85), 0.05, 0.36, 0.38), (C, (2.62, 2.96), 0.61, 0.32, 0.74),
                       ("Palette_Cassee", 0.72, dict(v=1.0, **DEB))],
    "Mur_Gauche_Haut": [(C, (1.55, 1.84), 0.05, 0.34, 0.70)],
    "Mur_Droite_Haut": [(C, (2.235, 2.325), 0.04, 0.34, 0.72)],
    "Mur_Droite_Bas": [(C, (2.01, 2.11), 0.05, 0.36, 0.72), (C, (1.87, 2.17), 0.61, 0.30, 0.56), ("Palette_Europe", 2.96, dict(v=1.2, **FIN))],
}


def tous(c):
    return list(c.objects) + [o for k in c.children for o in tous(k)]


barr = bpy.data.collections["Barricades"]
murs_objets = [o for c in barr.children if c.name != "Stock_Rue" for o in tous(c) if o.type == "MESH"]
modeles = {}
for o in tous(barr):           # un exemplaire de chaque objet, déjà dans la map
    modeles.setdefault(o.name.split(".")[0], o)
outil = Bloc.__new__(Bloc)     # pour « glisser jusqu'au contact »
outil.obs = [o for o in murs_objets if not o.name.startswith("Rubalise")]


def traverse(ob):
    T, (a0, a1) = arbre(ob), boite(ob)
    return [o.name for o in outil.obs if o is not ob and all(a0[i] <= boite(o)[1][i] and boite(o)[0][i] <= a1[i] for i in range(3)) and T.overlap(arbre(o))]


for mur, liste in TROUS.items():
    c_mur = bpy.data.collections.get(mur)
    if c_mur is None or any(k.name.startswith("Bouche-trous") for k in c_mur.children):
        print(f"[trous] {mur} : déjà fait ou absent, laissé tel quel")
        continue
    c = bpy.data.collections.new("Bouche-trous")
    c_mur.children.link(c)
    p0, t, d = (Vector(q) for q in MURS[mur])
    R = Matrix((t, d, (0, 0, 1))).transposed()
    for q in liste:
        nom = q[0] if q[0] != C else "Carton_Ferme" if q[1][1] - q[1][0] > 0.27 else "Carton_Long"
        me = modeles[nom].data.copy()
        ob = bpy.data.objects.new(nom, me)
        c.objects.link(ob)
        if q[0] == C:
            (u0, u1), v, prof, haut = q[1:]
            u, k = (u0 + u1) / 2, dict(ry=90, rz=90) if nom == "Carton_Long" else {}
            taille = (haut, u1 - u0, prof) if nom == "Carton_Long" else (u1 - u0, prof, haut)
            for a, l in enumerate(taille):              # le carton est retaillé, pas mis à l'échelle
                xs = [p.co[a] for p in me.vertices]
                for p in me.vertices:
                    p.co[a] *= l / (max(xs) - min(xs))
        else:
            _, u, k = q
            v = k.get("v", 1.75)
        ob.rotation_euler = (R @ Euler([math.radians(k.get(a, 0)) for a in ("rx", "ry", "rz")]).to_matrix()).to_euler()
        bpy.context.view_layer.update()
        lo, hi = boite(ob)
        epais = abs((hi - lo).dot(d))
        but = p0 + t * u + d * (v + (epais / 2 if q[0] == C else 0))
        m = (lo + hi) / 2
        ob.location += Vector((but.x - m.x, but.y - m.y, -lo.z))
        bpy.context.view_layer.update()
        if q[0] != C:
            outil.glisser(ob, -d, v - epais / 2 - 0.03, -0.004)     # sans dépasser la face côté terrain
        outil.obs.append(ob)
        lo, hi = boite(ob)
        w = sorted(((lo - p0).dot(d), (hi - p0).dot(d)))
        print(f"[trous] {mur} {u:5.2f} {ob.name:20s} derrière la face de {w[0]:.2f} à {w[1]:.2f}  haut {hi.z:.2f}", "TRAVERSE " + str(traverse(ob)) if traverse(ob) else "")
bpy.ops.wm.save_mainfile()

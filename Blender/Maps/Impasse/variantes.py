"""
Versions de l'Impasse pour les autres modes : 2v2 (rue élargie), 1v1v1 et 1v1v1v1 (une place en travaux, maisons tout autour : place.py).

  blender -b Blender/Maps/Impasse/Impasse.blend --python Blender/Maps/Impasse/variantes.py -- 2v2
  (options : --recomposer refait toutes les barricades ; --sortie <dossier> écrit ailleurs, pour essayer)

Impasse.blend n'est jamais réécrit. Le script écarte les façades, retire ce qui gêne (sol, cages, barricades, poubelles sur le
terrain) et pose ce qui est propre au mode, dans la collection « Impasse_<mode> ». Il écrit :
- Blender/Maps/Impasse/Impasse_<mode>.blend : à ouvrir pour retoucher les barricades (collection « Barricades <mode> », un objet par
  objet). Elles sont composées une seule fois, avec des COPIES des blocs de l'Impasse 1v1 ; au passage suivant le script reprend
  celles du fichier. Pour en recomposer un mur : supprimer sa collection. « Contexte » = le décor lié à Impasse.blend, à titre indicatif.
- Assets/3D/fbx/Maps/Impasse/Impasse_<mode>.fbx : seulement ce qui change ; Impasse_<mode>_decor.json : les objets d'Impasse.fbx à
  reprendre tels quels, avec leur décalage et leur rotation (lu par MapArenaBuilder). Une maison retouchée dans Impasse.blend suit donc partout.
- sol_<mode>.json : le terrain ; s'il a changé, peindre_textures.py --variante <mode> repeint le sol (Python du système).
Repère : l'écran de la caméra du jeu a le haut vers -Y et la gauche vers +X. Dimensions : arènes génériques (Blender/Maps/_Ref).
"""
import json
import math
import os
import random
import runpy
import subprocess
import shutil
import sys
import tempfile

import bmesh
import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

ICI = os.path.dirname(os.path.abspath(__file__))
RACINE = os.path.normpath(os.path.join(ICI, "..", "..", ".."))
args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
MODE = args[0] if args else "2v2"
SORTIE = args[args.index("--sortie") + 1] if "--sortie" in args else None        # dossier d'essai
FBX = SORTIE or os.path.join(RACINE, "Assets", "3D", "fbx", "Maps", "Impasse")
BLENDS = SORTIE or ICI

# dx : façades écartées de chaque côté ; dy : ce qui est au-dessus du terrain recule d'autant
# côtés : (angle de la normale vers l'extérieur, distance au centre, équipe qui défend le but ou None, cage « haute » ou « basse »)
# place : maisons tout autour et rues entre les buts (place.py), au lieu de la rue élargie
G, D, H, B = 0, 180, -90, 90
VARIANTES = {
    "2v2": dict(dx=1.85, dy=1.23, cotes=[(G, 9.5, 0, "haute"), (D, 9.5, 1, "haute"), (H, 6.3, None, None), (B, 6.3, None, None)],
                trou=(-1.35, -9.48, 0.36), fleche=-1, panneau=None),
    "1v1v1": dict(dx=0.0, dy=0.0, cotes=[(H, 7.5, 0, "haute"), (30, 7.5, 1, "haute"), (150, 7.5, 2, "haute"),
                                         (-30, 7.5, None, None), (-150, 7.5, None, None), (B, 7.5, None, None)],
                  trou=(-8.2, -6.0, 0.36), fleche=1, panneau=None, place=True, sol=(-9.1, 11.7)),
    "1v1v1v1": dict(dx=0.0, dy=0.0, cotes=[(G, 8.0, 0, "haute"), (B, 8.0, 1, "haute"), (D, 8.0, 2, "haute"), (H, 8.0, 3, "haute"),
                                            (45, 8.0, None, None), (135, 8.0, None, None), (-45, 8.0, None, None), (-135, 8.0, None, None)],
                    trou=(-7.3, -8.2, 0.36), fleche=1, panneau=None, place=True, sol=(-9.1, 11.7)),
}
V = VARIANTES[MODE]
DX, DY = V["dx"], V["dy"]
PLACE = V.get("place", False)
sys.dont_write_bytecode = True
sys.path.insert(0, ICI)
import place         # noqa: E402
sys.path.pop(0)
EQUIPES = ("Bleu", "Rouge", "Vert", "Jaune")
BOMBES = {"Vert": (0.035, 0.52, 0.075), "Jaune": (0.92, 0.56, 0.018)}      # linéaire ; bleu et rouge viennent d'Impasse.blend
BUT, FLANC, BOUCHE, FOND = 1.65, 2.65, 1.005, 2.661                        # demi-ouverture, demi-largeur, profondeurs depuis la ligne
GRAPPES = 0.25                                                             # deux morceaux plus proches que ça = un même objet
RAPPORT = []


def avertir(m):
    RAPPORT.append(m)
    print("[variantes] avertissement :", m)


def direction(a):
    a = math.radians(a)
    return Vector((round(math.cos(a), 9), round(math.sin(a), 9), 0))


class Cote:
    """Un côté du terrain : normale vers l'extérieur n, sens t (de gauche à droite vu du terrain), distance a, demi-longueur h"""

    def __init__(self, angle, a, equipe, cage):
        self.angle, self.a, self.equipe, self.cage = angle, a, equipe, cage
        self.n = direction(angle)
        self.t = Vector((self.n.y, -self.n.x, 0))
        self.h = 0.0

    def repere(self, u=0.0):
        """Local (u, profondeur, z) -> monde"""
        o = self.n * self.a + self.t * u
        return Matrix(((self.t.x, self.n.x, 0, o.x), (self.t.y, self.n.y, 0, o.y), (0, 0, 1, 0), (0, 0, 0, 1)))


COTES = [Cote(*c) for c in V["cotes"]]
for c in COTES:           # longueur du côté : jusqu'aux deux côtés voisins
    bouts = []
    for o in COTES:
        k = c.t.dot(o.n)
        if abs(k) > 1e-6:
            u = (o.a - c.a * c.n.dot(o.n)) / k
            bouts.append((u, k))
    c.h = min(u for u, k in bouts if k > 0)


def bord(x, y):
    """Distance au bord du terrain, positive dedans"""
    return min(c.a - (c.n.x * x + c.n.y * y) for c in COTES)


def interdit(x, y, marge=0.0):
    """Dans le terrain, ses barricades (1.1 m) ou une cage"""
    if bord(x, y) > -1.1 - marge:
        return True
    for c in COTES:
        if c.equipe is not None:
            u, d = c.t.x * x + c.t.y * y, c.n.x * x + c.n.y * y - c.a
            if abs(u) < FLANC + 0.1 + marge and -0.1 < d < FOND + 0.15 + marge:
                return True
    return False


# ------------------------------------------------------------------------------------------------ décor repris d'Impasse.blend
travail = bpy.data.collections["Impasse"]
scene = bpy.context.scene


def objets(coll):
    return set(coll.objects).union(*[objets(k) for k in coll.children])


def deplacement(x, y):
    """La rue s'élargit : tout ce qui est au-delà de 6 m glisse en bloc, le milieu s'étire ; le haut recule derrière la ruelle"""
    return Vector((DX * max(-1, min(1, x / 6.0)), -DY * max(0, min(1, (-1.4 - y) / 1.2)), 0))


def dep_fil(x, y):
    k = max(0, min(1, (x + 6) / 12))         # accroché à la cage de droite d'un bout, au mur de la cour de l'autre
    return Vector((DX * (2 * k - 1), -DY * k, 0))


def grappes(ob, ecart=GRAPPES):
    """Morceaux d'un maillage fusionné, regroupés par objet : listes d'indices de sommets"""
    me, M = ob.data, ob.matrix_world
    pere = list(range(len(me.vertices)))

    def tete(i):
        while pere[i] != i:
            pere[i] = pere[pere[i]]
            i = pere[i]
        return i
    for e in me.edges:
        a, b = (tete(i) for i in e.vertices)
        pere[a] = b
    ilots = {}
    for i in range(len(me.vertices)):
        ilots.setdefault(tete(i), []).append(i)
    boites = []
    for l in ilots.values():
        P = [M @ me.vertices[i].co for i in l]
        boites.append([min(p.x for p in P), max(p.x for p in P), min(p.y for p in P), max(p.y for p in P), l])
    fini = False
    while not fini:
        fini, sortie = True, []
        for b in boites:
            for s in sortie:
                if b[0] < s[1] + ecart and s[0] < b[1] + ecart and b[2] < s[3] + ecart and s[2] < b[3] + ecart:
                    s[:4] = min(s[0], b[0]), max(s[1], b[1]), min(s[2], b[2]), max(s[3], b[3])
                    s[4] = s[4] + b[4]
                    fini = False
                    break
            else:
                sortie.append(b)
        boites = sortie
    return boites


def bouge(ob, f, par_grappe=False):
    """Déplace les sommets d'une copie du maillage (par objet entier si par_grappe) ; renvoie le décalage s'il est le même partout"""
    M, Mi = ob.matrix_world.copy(), ob.matrix_world.to_3x3().inverted()
    if ob.type != "MESH":
        c = M @ (sum((Vector(q) for q in ob.bound_box), Vector()) / 8)
        return f(c.x, c.y)
    if par_grappe:
        dep = [None] * len(ob.data.vertices)
        for x0, x1, y0, y1, l in grappes(ob):
            d = f((x0 + x1) / 2, (y0 + y1) / 2)
            for i in l:
                dep[i] = d
    else:
        dep = [f(p.x, p.y) for p in (M @ v.co for v in ob.data.vertices)]
    if all((d - dep[0]).length < 1e-4 for d in dep):
        return dep[0]
    ob.data = ob.data.copy()
    for v, d in zip(ob.data.vertices, dep):
        v.co += Mi @ d
    return None


def retire(ob, garder):
    """Copie du maillage sans les grappes que garder(x0, x1, y0, y1) refuse ; renvoie le nombre de grappes retirées"""
    morts = set()
    n = 0
    for x0, x1, y0, y1, l in grappes(ob, 0.04 if ob.name.startswith("Herbes") else GRAPPES):
        if not garder(x0, x1, y0, y1):
            morts.update(l)
            n += 1
    if n:
        ob.data = ob.data.copy()
        bm = bmesh.new()
        bm.from_mesh(ob.data)
        bm.verts.ensure_lookup_table()
        bmesh.ops.delete(bm, geom=[bm.verts[i] for i in morts], context="VERTS")
        bm.to_mesh(ob.data)
        bm.free()
    return n


bpy.context.view_layer.update()
BASE = {o.name: o for o in objets(travail) if o.get("repere") is None and o.type in ("MESH", "CURVE", "FONT")}
NOM = f"Impasse_{MODE}"
variante = bpy.data.collections.new(NOM)
scene.collection.children.link(variante)
decor = bpy.data.collections.new("Decor adapte")
variante.children.link(decor)
c_barr = bpy.data.collections["Barricades"]
barricades = objets(c_barr)
a_part = {"Rue", "Goudron_Rapiecages", "Cage_Gauche", "Cage_Droite"} | set(V.get("sans", ()))
REPRIS = []            # (nom, dx, dy, rotation, objet) : objets d'Impasse.fbx repris tels quels


def libre(x0, x1, y0, y1):
    pts = [(x, y) for x in (x0, (x0 + x1) / 2, x1) for y in (y0, (y0 + y1) / 2, y1)]
    return not any(interdit(*p, -0.12) for p in pts)


for nom, o in [] if PLACE else sorted(BASE.items()):
    if o in barricades or nom in a_part:
        continue
    batiment = any(o.name in c.objects for c in bpy.data.collections["Batiments"].children)
    change = False
    if batiment or nom.startswith(("Enseigne", "Lettres", "Panneau_Travaux", "Olivier", "Chaise", "Jardin", "Cour_Mur", "Lierre")):
        b = [o.matrix_world @ Vector(q) for q in o.bound_box]
        cx, cy = (min(p.x for p in b) + max(p.x for p in b)) / 2, (min(p.y for p in b) + max(p.y for p in b)) / 2
        d = Vector((DX * (1 if cx > 0 else -1), -DY if cy < -2.5 else 0, 0)) if nom != "Panneau_Travaux" else deplacement(cx, cy)
        if nom == "Panneau_Travaux" and V["panneau"]:
            d = Vector((V["panneau"][0] - cx, V["panneau"][1] - cy, 0))
    else:
        d = bouge(o, dep_fil if nom == "Fil_Baskets" else deplacement, nom in ("Cones", "Poubelles", "Herbes_Folles", "Barrieres_Rue_Barree"))
        if nom in ("Cones", "Poubelles", "Herbes_Folles"):
            if d is not None:
                o.location += d
                bpy.context.view_layer.update()
            n = retire(o, libre)
            print(f"[variantes] {nom} : {n} retirés du terrain")
            change = n > 0 or d is None
            if not change:
                o.location -= d
        else:
            change = d is None
    if change:
        decor.objects.link(o)
    else:
        REPRIS.append((nom, d.x, d.y, 0, o))
        o.location += d

if PLACE:
    PLAN = place.PLANS[MODE]
    maisons = place.placer(PLAN, next(c.a for c in COTES if c.equipe is not None), BASE)
    kits = place.habillages(sorted({m.code for m in maisons}), BASE, scene)
    c_maisons = bpy.data.collections.new("Maisons " + MODE)
    variante.children.link(c_maisons)

    def reprendre(nom, M):
        """Copie d'un objet d'Impasse.fbx, déplacée par M"""
        ob = BASE[nom].copy()
        ob.matrix_world = M @ BASE[nom].matrix_world
        scene.collection.objects.link(ob)
        REPRIS.append((nom, M.translation.x, M.translation.y, math.degrees(M.to_euler().z), ob))

    for m in maisons:
        racine = place.MAISONS[m.code][0]
        for nom in [n for n in sorted(BASE) if n.startswith(racine + "_")] + list(place.EN_PLUS.get(m.code, ())):
            reprendre(nom, m.M)
        for k in kits[m.code]:
            ob = k.copy()
            ob.matrix_world = m.M @ k.matrix_world
            c_maisons.objects.link(ob)
    # Pas de trottoir sur le terrain, ses barricades ni dans les cages
    bornes = []
    k_ = [Cote(c.angle, c.a + 1.35, None, None) for c in COTES]
    tri_ = sorted(k_, key=lambda c: c.angle % 360)
    for a, b in zip(tri_, tri_[1:] + tri_[:1]):
        det = a.n.x * b.n.y - a.n.y * b.n.x
        bornes.append(((a.a * b.n.y - b.a * a.n.y) / det, (a.n.x * b.a - b.n.x * a.a) / det))
    cages_ = [[c.repere() @ Vector((u, d, 0)) for u, d in ((-FLANC - 0.12, -1), (FLANC + 0.12, -1), (FLANC + 0.12, d_), (-FLANC - 0.12, d_))]
              for c in COTES if c.equipe is not None for d_ in [FOND + 0.04 + (place.RECUL_BAS if c.n.y > 0.9 else 0)]]
    decor.objects.link(place.trottoirs(maisons, [bornes] + cages_, "Trottoirs_" + MODE))

# ------------------------------------------------------------------------------------------------ sol
base_sol = json.load(open(os.path.join(ICI, "sol.json"), encoding="utf-8"))
SX, SY0 = 10.0 + DX, -29.0 - DY
COUPE, SY1 = V.get("sol", (-10.1, 11.0))      # y de la coupure entre les deux images du sol (jamais dans la bouche d'égout)
TROU = V["trou"]
T0 = base_sol["trou"]


def f_xy(x, y):
    d = deplacement(x, y)
    return x + d.x, y + d.y


patchs = []
for x0, x1, y0, y1, age in base_sol["rapiecages"]:
    dedans = abs((x0 + x1) / 2) < 7.65 and abs((y0 + y1) / 2) < 5.07
    if not dedans:
        (x0, y0), (x1, y1) = f_xy(x0, y0), f_xy(x1, y1)
    if x1 - x0 > 0.2 and y1 - y0 > 0.2:
        patchs.append([round(v, 3) for v in (x0, x1, y0, y1)] + [age])
SOL = {"zone": [-SX, SX, SY0, SY1], "coupe": COUPE, "ppm": 4096 / (2 * SX), "mediane": 0.55, "but": BUT, "trou": TROU, "fleche": V["fleche"],
       "cotes": [{"angle": c.angle, "a": c.a, "h": round(c.h, 4), "equipe": c.equipe} for c in COTES],
       "bandes": [c.angle for c in COTES if c.equipe is None],
       "fichiers": {f"Sol_Bas_{MODE}": [-SX, SX, COUPE, SY1], f"Sol_Haut_{MODE}": [-SX, SX, SY0, COUPE]}, "rapiecages": patchs}
if PLACE:                  # le terrain au milieu (détaillé), la bande du haut et les rues de chaque côté
    SX, TX, SY0 = 18.5, 10.35, -14.0
    SOL.update(zone=[-SX, SX, SY0, SY1], ppm=4096 / (2 * TX), place=True,
               fichiers={f"Sol_Bas_{MODE}": [-TX, TX, COUPE, SY1], f"Sol_Haut_{MODE}": [-TX, TX, SY0, COUPE],
                         f"Sol_Gauche_{MODE}": [TX, SX, SY0, SY1], f"Sol_Droite_{MODE}": [-SX, -TX, SY0, SY1]})
SOL_JSON = os.path.join(BLENDS, f"sol_{MODE}.json")
sol_avant = open(SOL_JSON, encoding="utf-8").read() if os.path.exists(SOL_JSON) else ""
with open(SOL_JSON, "w", encoding="utf-8", newline="\n") as f:
    json.dump(SOL, f)


def materiau(nom, modele, couleur=None):
    m = bpy.data.materials.get(nom)
    if m is None:
        m = bpy.data.materials[modele].copy()
        m.name = nom
        if couleur is not None:
            b = m.node_tree.nodes["Principled BSDF"].inputs["Base Color"]
            for l in list(b.links):
                m.node_tree.links.remove(l)
            b.default_value = (*couleur, 1)
            m.diffuse_color = (*couleur, 1)
            m["couleur"] = couleur
    return m


for coul, rvb in BOMBES.items():
    materiau("Bombe_" + coul, "Bombe_Bleu", rvb)
    materiau("D_Bombe__" + coul, "D_Bombe__Bleu", rvb)

CANIVEAUX = [] if PLACE else [(8.75, 9.75, 6.07, 23.37), (-9.95, -8.95, 6.07, 23.37), (6.8, 8.6, -23.37, -6.07), (-7.75, -6.15, -23.37, -6.07)]
CANIVEAUX = [(*(q for q in (f_xy(a, c)[0], f_xy(b, c)[0])), f_xy(a, c)[1], f_xy(a, d)[1]) for a, b, c, d in CANIVEAUX]
h_ = TROU[2] + 0.12
xs = sorted({-48.37, 48.37, -SX, SX, TROU[0] - h_, TROU[0] + h_} | {q for c in CANIVEAUX for q in c[:2]})
if PLACE:
    xs = sorted({*xs, -TX, TX})
HAUT_SOL = SY0 if PLACE else -25.6 - DY
ys = sorted({-46.37, 23.37, SY1, COUPE, HAUT_SOL, TROU[1] - h_, TROU[1] + h_} | {q for c in CANIVEAUX for q in c[2:]})
me = bpy.data.meshes.new("Rue_" + MODE)
for n in ("Goudron_Use", *SOL["fichiers"]):
    me.materials.append(materiau(n, n if n == "Goudron_Use" else "Sol_Bas" if n.startswith("Sol_Bas") else "Sol_Haut"))
bm = bmesh.new()
grille = [[bm.verts.new((x, y, 0)) for y in ys] for x in xs]
for i in range(len(xs) - 1):
    for j in range(len(ys) - 1):
        cx, cy = (xs[i] + xs[i + 1]) / 2, (ys[j] + ys[j + 1]) / 2
        if any(a < cx < b and c < cy < d for a, b, c, d in CANIVEAUX):
            continue
        mi = next((k for k, (a, b, c, d) in enumerate(SOL["fichiers"].values(), 1) if a < cx < b and max(c, HAUT_SOL) < cy < d), 0)
        if abs(cx - TROU[0]) < 0.05 and abs(cy - TROU[1]) < 0.05:         # carreau percé d'un rond
            q = [bm.verts.new((TROU[0] + TROU[2] * math.cos(math.pi * k / 16), TROU[1] + TROU[2] * math.sin(math.pi * k / 16), 0)) for k in range(32)]
            cs = (grille[i + 1][j + 1], grille[i][j + 1], grille[i][j], grille[i + 1][j])
            for n in range(4):
                f = bm.faces.new([cs[n], cs[(n + 1) % 4]] + [q[(4 + 8 * n + k) % 32] for k in range(8, -1, -1)])
                f.material_index = mi
            continue
        f = bm.faces.new((grille[i][j], grille[i + 1][j], grille[i + 1][j + 1], grille[i][j + 1]))
        f.material_index = mi
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
for f in bm.faces:
    if f.normal.z < 0:
        f.normal_flip()
bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
bm.to_mesh(me)
bm.free()
rue = bpy.data.objects.new("Rue_" + MODE, me)
decor.objects.link(rue)
# Rapiéçages en relief, plaques et bouche d'égout : la bouche suit TROU, le reste suit la rue
marques = BASE["Goudron_Rapiecages"]


def dep_marque(x, y):
    if math.hypot(x - T0[0], y - T0[1]) < 0.62:
        return Vector((TROU[0] - T0[0], TROU[1] - T0[1], 0))
    return deplacement(x, y)


grands = {i for x0, x1, y0, y1, l in grappes(marques, -0.001) if x1 - x0 > 1.3 or y1 - y0 > 1.3 for i in l}
marques.data = marques.data.copy()
Mi_ = marques.matrix_world.to_3x3().inverted()
P_ = [marques.matrix_world @ v.co for v in marques.data.vertices]
dep_ = [deplacement(p.x, p.y) for p in P_]
for x0, x1, y0, y1, l in grappes(marques, -0.001):
    if l[0] not in grands:
        d = dep_marque((x0 + x1) / 2, (y0 + y1) / 2)
        for i in l:
            dep_[i] = d
for v, d in zip(marques.data.vertices, dep_):
    v.co += Mi_ @ d
decor.objects.link(marques)

# ------------------------------------------------------------------------------------------------ cages
c_cages = bpy.data.collections.new("Cages " + MODE)
variante.children.link(c_cages)


def recolore(ob, coul):
    ob.data = ob.data.copy()
    for s in ob.material_slots:
        for a in ("Bleu", "Rouge"):
            for p in ("Bombe_", "D_Bombe__"):
                if s.material and s.material.name == p + a:
                    s.material = bpy.data.materials[p + coul]


def ecarter_planches(ob, jeu=0.011):
    """Cage en biais : les joints du plateau, plus fins qu'un pixel, sortiraient en pointillés ; on les ouvre un peu"""
    ilots = {}
    for e in place.morceaux(ob):
        (x0, x1, y0, y1), l, z = e
        if 2.33 < z < 2.36 and 0.15 < y1 - y0 < 0.26 and x1 - x0 > 1:
            ilots[(y0 + y1) / 2] = l
    for m, l in ilots.items():
        for i in l:
            v = ob.data.vertices[i]
            v.co.y += jeu if (ob.matrix_world @ v.co).y < m else -jeu
    return len(ilots)


for c in COTES:
    if c.equipe is None:
        continue
    nom = f"Cage_{EQUIPES[c.equipe]}_{MODE}"
    if PLACE:                                        # la même cage pour tout le monde
        M = Matrix.Translation(c.n * (c.a - 7.65 + (place.RECUL_BAS if c.n.y > 0.9 else 0))) @ Matrix.Rotation(math.radians(c.angle), 4, "Z")
        if EQUIPES[c.equipe] == "Bleu":
            reprendre("Cage_Gauche", M)
        else:
            ob = BASE["Cage_Gauche"].copy()
            ob.name = nom
            recolore(ob, EQUIPES[c.equipe])
            c_cages.objects.link(ob)
            if c.angle % 90:
                print(f"[variantes] {nom} : {ecarter_planches(ob)} planches écartées")
            ob.matrix_world = M @ BASE["Cage_Gauche"].matrix_world
        continue
    source = BASE["Cage_Droite" if c.angle == D else "Cage_Gauche"]
    couleur0 = "Rouge" if c.angle == D else "Bleu"
    if c.angle in (G, D) and EQUIPES[c.equipe] == couleur0:
        source.location += c.n * (c.a - 7.65)
        REPRIS.append((source.name, *(c.n * (c.a - 7.65)).xy, 0, source))
        continue
    ob = source.copy()
    ob.name = nom
    recolore(ob, EQUIPES[c.equipe])
    c_cages.objects.link(ob)
    ob.matrix_world = Matrix.Translation(c.n * (c.a - 7.65)) @ Matrix.Rotation(math.radians(0 if c.angle == D else c.angle), 4, "Z") @ source.matrix_world

# ------------------------------------------------------------------------------------------------ barricades : copies des blocs du 1v1
MURS_1V1 = {"Mur_Haut": ((8.662, -5.071), H), "Mur_Bas": ((-8.662, 5.071), B), "Mur_Gauche_Bas": ((7.652, 5.071), G),
            "Mur_Gauche_Haut": ((7.652, -1.65), G), "Mur_Droite_Haut": ((-7.652, -5.071), D), "Mur_Droite_Bas": ((-7.652, 1.65), D)}


class Bloc:
    pass


def lire_blocs():
    """Les blocs tels qu'ils sont posés (retouches comprises) dans Impasse.blend, dans leur propre repère"""
    out = {}
    for nom, (p0, ang) in MURS_1V1.items():
        mur = bpy.data.collections[nom]
        n = direction(ang)
        t = Vector((n.y, -n.x, 0))
        inv = Matrix(((t.x, n.x, 0, p0[0]), (t.y, n.y, 0, p0[1]), (0, 0, 1, 0), (0, 0, 0, 1))).inverted()
        ici = []
        for c in mur.children:
            if c.name.startswith("Bouche-trous"):
                continue
            b = Bloc()
            b.lettre, b.nom, b.bas = c.name[0], c.name, nom == "Mur_Bas"
            b.objets = [(o, inv @ o.matrix_world) for o in objets(c) if o.type == "MESH"]
            P = [[M @ Vector(q) for q in o.bound_box] for o, M in b.objets]
            devant = [q for q in P if min(p.y for p in q) < 0.45]
            b.u0, b.u1 = min(p.x for q in devant for p in q), max(p.x for q in devant for p in q)
            b.haut = max(p.z for q in P for p in q)
            out[b.lettre] = b
            ici.append(b)
        for c in mur.children:                      # cartons et palettes qui bouchent : au bloc qui est devant
            if c.name.startswith("Bouche-trous"):
                for o in objets(c):
                    M = inv @ o.matrix_world
                    u = sum((M @ Vector(q)).x for q in o.bound_box) / 8
                    for b in ici:
                        if b.u0 + 0.12 < u < b.u1 - 0.12:
                            b.objets.append((o, M))
    for b in out.values():
        b.l = b.u1 - b.u0
    return out


BLOCS = lire_blocs()
HAUTS, BAS = "JEKMCNL", "FQGIBUDR"
COTIERS = "XVPOAZHY"
servi = {}
c_bv = bpy.data.collections.new("Barricades " + MODE)
variante.children.link(c_bv)
c_bv["garder"], c_bv.color_tag = True, "COLOR_03"


def reprises():
    """Barricades déjà composées (et peut-être retouchées à la main) dans Impasse_<mode>.blend : {mur: collection}"""
    f = os.path.join(BLENDS, NOM + ".blend")
    if not os.path.exists(f) or "--recomposer" in args:
        return {}
    mats = set(bpy.data.materials)
    with bpy.data.libraries.load(f, link=False) as (src, dst):
        dst.collections = [c for c in src.collections if c == c_bv.name]
    for m in set(bpy.data.materials) - mats:         # « Beton.001 » venu de l'autre fichier = « Beton » s'il a la même couleur
        base = bpy.data.materials.get(m.name[:-4]) if m.name[-4:-3] == "." and m.name[-3:].isdigit() else None
        if base is not None and list(base.get("couleur", ())) == list(m.get("couleur", ())):
            m.user_remap(base)
    for l in list(bpy.data.libraries):               # tout est local : sans ça, Blender refuse d'enregistrer par-dessus ce fichier
        if os.path.normcase(os.path.realpath(bpy.path.abspath(l.filepath))) == os.path.normcase(os.path.realpath(f)):
            bpy.data.libraries.remove(l)
    if not dst.collections:
        return {}
    v = dst.collections[0]
    murs = {c.name.split(".")[0]: c for c in v.children}
    libres_ = [o for o in v.objects]
    return {**murs, "": libres_}


def choisir(L, reserve, secours, rng):
    """Suite de blocs qui remplit au mieux L mètres, en évitant ceux qui ont déjà servi"""
    mieux = None
    for _ in range(9000):
        suite, reste = [], L
        pool = [k for k in reserve + secours]
        rng.shuffle(pool)
        pool.sort(key=lambda k: servi.get(k, 0) + (0.6 if k in secours else 0) + rng.random() * 1.1)
        for k in pool:
            if BLOCS[k].l <= reste + 0.10:
                suite.append(k)
                reste -= BLOCS[k].l
        if not suite:
            continue
        note = abs(reste) * 3 + sum(servi.get(k, 0) for k in suite) / len(suite) * 1.6 + 0.35 * sum(k in secours for k in suite) / len(suite)
        if mieux is None or note < mieux[0]:
            mieux = note, suite[:], reste
    note, suite, reste = mieux
    rng.shuffle(suite)
    return suite, reste


def copie(o, M, coll):
    n = bpy.data.objects.new(o.name.split(".")[0], o.data)
    coll.objects.link(n)
    n.matrix_world = M
    return n


carton = next(o for o in barricades if o.name.startswith("Carton_Ferme"))


def bouchon(coll, c, u0, u1, z, rng):
    """Carton posé contre le mur, de u0 à u1"""
    q = [v.co for v in carton.data.vertices]
    lo, hi = (Vector([f(p[i] for p in q) for i in range(3)]) for f in (min, max))
    l, p = u1 - u0 + 0.05, rng.uniform(0.26, 0.38)
    me_ = carton.data.copy()
    S = Vector((l / (hi.x - lo.x), p / (hi.y - lo.y), z / (hi.z - lo.z)))
    for v in me_.vertices:
        v.co = Vector(((v.co.x - (lo.x + hi.x) / 2) * S.x, (v.co.y - (lo.y + hi.y) / 2) * S.y, (v.co.z - lo.z) * S.z))
    ob = bpy.data.objects.new("Carton_Bouchon", me_)
    coll.objects.link(ob)
    ob.matrix_world = c.repere((u0 + u1) / 2) @ Matrix.Translation((0, p / 2 + 0.03, 0))


def trous(obs, c, u0, u1, pas=0.03):
    """Passages dans un mur entre u0 et u1 : rien à moins de 55 cm derrière la ligne, à hauteur de palet"""
    bm = bmesh.new()
    inv = c.repere().inverted()
    for o in obs:
        if o.type == "MESH":
            t = bmesh.new()
            t.from_mesh(o.data)
            t.transform(inv @ o.matrix_world)
            m = bpy.data.meshes.new("tmp")
            t.to_mesh(m)
            bm.from_mesh(m)
            t.free()
            bpy.data.meshes.remove(m)
    arbre = BVHTree.FromBMesh(bm)
    bm.free()
    out, debut = [], None
    n = int((u1 - u0) / pas)
    for i in range(n + 1):
        u = u0 + (u1 - u0) * i / n
        ouvert = not any(arbre.ray_cast(Vector((u, -0.05, z)), Vector((0, 1, 0)), 0.60)[0] for z in (0.07, 0.16, 0.30, 0.45))
        if ouvert and debut is None:
            debut = u
        if (not ouvert or i == n) and debut is not None:
            if u - debut > 0.05:
                out.append((debut, u))
            debut = None
    return out


DEJA = reprises()
murs = []
for c in COTES:
    nom = f"Mur_{c.angle}".replace("-", "m")
    droit = any(abs(c.n.dot(o.n)) < 1e-6 and o is not c for o in COTES)            # angle droit : le mur du haut et du bas couvre le coin
    if c.equipe is None:
        r = c.h + (1.01 if droit else 0.0) if len(COTES) == 4 else c.h
        murs.append((nom, c, -r, r))
    else:
        murs += [(nom + "a", c, -c.h, -BUT), (nom + "b", c, BUT, c.h)]
murs.sort(key=lambda m: -(m[3] - m[2]))
for nom, c, u0, u1 in murs:
    if nom in DEJA:
        c_bv.children.link(DEJA[nom])
        print(f"[variantes] {nom} : repris de {NOM}.blend")
        continue
    coll = bpy.data.collections.new(nom)
    c_bv.children.link(coll)
    coll["garder"] = True
    rng = random.Random(MODE + nom)
    L, bas = u1 - u0, c.n.y > 0.3
    if L > 3:
        suite, reste = choisir(L, BAS if bas else HAUTS, "XVPH" if bas else COTIERS, rng)
    else:
        suite, reste = choisir(L, COTIERS, "DBQ" if bas else "KEM", rng)
    jeu = max(0.0, reste) / (len(suite) + 1)
    serre = min(0.0, reste) / max(1, len(suite) - 1)
    u = u0 + jeu
    for k in suite:
        b = BLOCS[k]
        servi[k] = servi.get(k, 0) + 1
        cb = bpy.data.collections.new(b.nom)
        coll.children.link(cb)
        R = c.repere(u) @ Matrix.Translation((-b.u0, 0, 0))
        for o, M in b.objets:
            copie(o, R @ M, cb)
        u += b.l + jeu + serre
    bpy.context.view_layer.update()
    z_ = 0.62
    vides = trous(objets(coll), c, u0 + 0.02, u1 - 0.02)
    if vides:
        cb = bpy.data.collections.new("Bouche-trous " + nom)
        coll.children.link(cb)
        for a, b_ in vides:
            n = max(1, math.ceil((b_ - a) / 0.62))
            for i in range(n):
                bouchon(cb, c, a + (b_ - a) * i / n, a + (b_ - a) * (i + 1) / n, rng.uniform(0.5, 0.72), rng)
    print(f"[variantes] {nom} : {L:.2f} m, blocs {' '.join(suite)}, reste {reste:+.2f}, {len(vides)} trous bouchés")

# Coins ouverts (murs à 45 ou 60 degrés) : un objet debout dans chaque angle
if len(COTES) > 4:
    if "Coins" in DEJA:
        c_bv.children.link(DEJA["Coins"])
    else:
        coins = bpy.data.collections.new("Coins")
        c_bv.children.link(coins)
        coins["garder"] = True
        rng = random.Random("coins" + MODE)
        tri = sorted(COTES, key=lambda c: c.angle % 360)
        pris = ["Fut_Metal", "Cone_75", "Bac_120L", "Fut_Metal", "Poubelle_Metal", "Cone_75", "Bidon_Plastique", "Fut_Metal"]
        for i, (a, b) in enumerate(zip(tri, tri[1:] + tri[:1])):
            s = a.n * a.a + a.t * (-a.h if (a.n * a.a - a.t * a.h - b.n * b.a).dot(b.n) > -1e-3 else a.h)
            e = (a.n + b.n).normalized()
            src = min((o for o in barricades if o.name.split(".")[0] == pris[i % len(pris)]), key=lambda o: o.name)
            q = [v.co for v in src.data.vertices]
            lo, hi = (Vector([f(p[j] for p in q) for j in range(3)]) for f in (min, max))
            ob = copie(src, Matrix.Translation(s + e * 0.70) @ Matrix.Rotation(rng.uniform(0, 6.28), 4, "Z")
                       @ Matrix.Translation((-(lo.x + hi.x) / 2, -(lo.y + hi.y) / 2, -lo.z)), coins)
            if hi.z - lo.z < 0.45 and "Cone" not in ob.name:         # rangé couché dans son repère d'origine : le garder tel que posé
                R = src.matrix_world.to_3x3().to_4x4()
                P = [R @ p for p in q]
                lo, hi = (Vector([f(p[j] for p in P) for j in range(3)]) for f in (min, max))
                ob.matrix_world = Matrix.Translation(s + e * 0.70 - Vector(((lo.x + hi.x) / 2, (lo.y + hi.y) / 2, lo.z))) @ R
# Un bout de chantier en travers de chaque rue de la place, avec des objets du kit
if PLACE:
    if "Rues" in DEJA:
        c_bv.children.link(DEJA["Rues"])
    else:
        rues = bpy.data.collections.new("Rues")
        c_bv.children.link(rues)
        rues["garder"] = True
        modeles = {}
        for b in BLOCS.values():
            for o, M in b.objets:
                modeles.setdefault(o.name.split(".")[0], (o, M))
        for (angle, r), objets_ in zip(PLAN["rues"], place.CHANTIERS):
            e = direction(angle)
            S_ = Matrix(((-e.y, e.x, 0, e.x * r), (e.x, e.y, 0, e.y * r), (0, 0, 1, 0), (0, 0, 0, 1)))       # en travers, le long, haut
            for nom, u, v, rot, *z in objets_:
                if nom not in modeles:
                    avertir(f"{nom} absent des barricades")
                    continue
                o, M = modeles[nom]
                R = M.to_3x3().to_4x4()
                P = [R @ q.co for q in o.data.vertices]
                lo, hi = (Vector([f(p[i] for p in P) for i in range(3)]) for f in (min, max))
                copie(o, S_ @ Matrix.Translation((u, v, z[0] if z else 0)) @ Matrix.Rotation(math.radians(rot), 4, "Z")
                      @ Matrix.Translation((-(lo.x + hi.x) / 2, -(lo.y + hi.y) / 2, -lo.z)) @ R, rues)
bpy.context.view_layer.update()

# ------------------------------------------------------------------------------------------------ contrôles
for o in objets(c_bv):
    if o.type != "MESH":
        continue
    P = [o.matrix_world @ v.co for v in o.data.vertices]
    dep = max(bord(p.x, p.y) for p in P)
    if dep > 0.03:
        avertir(f"{o.name} dépasse de {dep * 100:.0f} cm sur le terrain")
for nom, c, u0, u1 in murs:
    coll = next(k for k in c_bv.children if k.name.split(".")[0] == nom)
    for a, b_ in trous(objets(coll), c, u0 + 0.02, u1 - 0.02):
        if b_ - a > 0.08:
            avertir(f"{nom} : trou de {(b_ - a) * 100:.0f} cm")
for o in objets(decor) | {k[4] for k in REPRIS}:         # rien du décor sur le terrain ni dans un but (le fil passe au-dessus)
    if o.type != "MESH" or o.name.startswith(("Rue", "Goudron", "Caniveaux", "Fil_", "Cage_", "Decalques", "Salissures", "Trottoirs")):
        continue
    P = [o.matrix_world @ v.co for v in o.data.vertices]
    n = sum(1 for p in P if p.z < 2.0 and interdit(p.x, p.y, -0.45))
    if n:
        avertir(f"{o.name} : {n} sommets sur le terrain ou dans une cage")

# ------------------------------------------------------------------------------------------------ textures, fichiers
TEXTURES = os.path.join(RACINE, "Assets", "3D", "fbx", "Maps", "Impasse", "Textures")
if not SORTIE and (sol_avant != json.dumps(SOL) or not all(os.path.exists(os.path.join(TEXTURES, n + ".png")) for n in SOL["fichiers"])):
    subprocess.run(["python", os.path.join(RACINE, "Blender", "Tools", "peindre_textures.py"), "--variante", MODE], check=True)
sys.path.insert(0, os.path.join(RACINE, "Blender", "Tools"))
import habiller      # noqa: E402
sys.path.pop(0)
sols = {n: z for n, z in SOL["fichiers"].items()}
habiller.habiller(variante, TEXTURES, sols)

contexte = bpy.data.collections.new("Contexte (Impasse.blend)")
scene.collection.children.link(contexte)
for *_, o in REPRIS:
    contexte.objects.link(o)
    o.hide_select = True
    if o.name in scene.collection.objects:
        scene.collection.objects.unlink(o)
# Leurs maillages restent dans Impasse.blend (liés) : fichier léger, et une maison retouchée là-bas se met à jour ici
SOURCE = bpy.data.filepath
TEMPORAIRE = os.path.join(tempfile.mkdtemp(prefix="impasse_"), NOM + ".blend")   # Blender refuse de lier depuis le fichier ouvert
bpy.ops.wm.save_as_mainfile(filepath=TEMPORAIRE)
for sorte in ("meshes", "curves"):
    obs = [k[4] for k in REPRIS if k[4].data.id_type == ("MESH" if sorte == "meshes" else "CURVE")]
    noms = sorted({o.data.name for o in obs})
    with bpy.data.libraries.load(SOURCE, link=True) as (src, dst):
        setattr(dst, sorte, [n for n in noms if n in getattr(src, sorte)])
    lies = {d.name: d for d in getattr(dst, sorte) if d is not None}
    for o in obs:
        if o.data.name in lies:
            o.data = lies[o.data.name]
scene.collection.children.unlink(travail)
for c in [travail, *travail.children_recursive]:
    bpy.data.collections.remove(c)
for o in [o for o in bpy.data.objects if not o.users_collection]:
    bpy.data.objects.remove(o)
bpy.data.orphans_purge(do_recursive=True)
with open(os.path.join(FBX, NOM + "_decor.json"), "w", encoding="utf-8", newline="\n") as f:
    json.dump({"base": "Impasse.fbx", "objets": [{"nom": n, "x": round(-x, 4), "z": round(-y, 4), **({"ry": round(-r, 4)} if abs(r) > 1e-4 else {})}
                                                  for n, x, y, r, _ in sorted(REPRIS, key=lambda k: k[:4])]}, f, indent=0, ensure_ascii=False)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(BLENDS, NOM + ".blend"), compress=True, relative_remap=True)
if not SORTIE:                                   # chemin relatif vers Impasse.blend, une fois le fichier à sa place
    for l in bpy.data.libraries:
        l.filepath = "//" + os.path.basename(l.filepath)
    bpy.ops.wm.save_mainfile(compress=True)
shutil.rmtree(os.path.dirname(TEMPORAIRE), ignore_errors=True)
sys.argv = ["blender", "--", "--collection", NOM, "--out", os.path.join(FBX, NOM + ".fbx")]
runpy.run_path(os.path.join(RACINE, "Blender", "Tools", "export_map_fbx.py"))
print(f"[variantes] {MODE} : {len(REPRIS)} objets repris d'Impasse.fbx, {len(objets(variante))} propres à la variante, {len(RAPPORT)} avertissement(s)")

"""
Construit la rue propre de la map Impasse dans Impasse.blend, d'après le brouillon (volumes, emplacements) et
les repérages (rue d'Alméras, rue du Général Chanzy, rue Montcalm à Montpellier).

  blender -b Blender/Maps/Impasse/Impasse.blend --python Blender/Maps/Impasse/build_impasse.py

Ce que fait le script :
  - range les objets du brouillon dans la collection « Brouillon (ancien) », exclue de la vue (rien n'est supprimé),
    y compris les cages et les boules de végétation, remplacées ;
  - reconstruit dans la collection « Impasse » : sol, blocs de chantier calés sur les murs de la référence,
    bâtiments (mêmes emprises et hauteurs que le brouillon) selon trois époques :
      vieux  : maisons anciennes (Moyen Âge, refaites cent fois) : crépi, murs épais, ouvertures rares, petites et
               irrégulières, portes en arc, ouvertures murées, chaînes d'angle qui apparaissent sous l'enduit tombé ;
      1900   : immeubles et ateliers 1900-1950 : enduit crème, hautes fenêtres à encadrement de pierre, persiennes
               repliées dans l'embrasure, balconnets en fer forgé, bandeaux, génoise ;
      1950   : la tour, comme l'immeuble blanc derrière le BAR de la rue du Général Chanzy (volets roulants) ;
    puis le vieillissement (salissures en pied de mur, enduit tombé, tuiles rapiécées), les vieux tuyaux
    (descentes en zinc et dauphins en fonte, gaz jaune, chutes en fonte), les câbles agrafés en façade et quelques
    fils nus en travers de la rue, quatre vieux lampadaires pourris, les panneaux, le chantier ;
  - le sol : dalles de béton et rigole centrale en pavés (une ancienne rue de charrettes), rapiécé au vieux goudron ;
  - la végétation à la place des boules du brouillon (figuier de la cour, lierre sur le mur, herbes folles) ;
  - les cages : conteneurs de chantier ouverts, calés sur les buts de la référence ; les blocs couvrent exactement
    les murs de la référence (hauteur 0.5).
  - pas de texture : des matériaux unis nommés, pour s'y retrouver et texturer plus tard.

Repère : celui de la référence (1 unité = 1 m, sol à z = 0, haut de l'écran en jeu = -Y, gauche de l'écran = +X).
Relancer le script remplace la collection « Impasse » générée : une fois la map retouchée à la main, ne plus le relancer.
"""

import math
import random

import bpy
import bmesh
from mathutils import Vector, noise

random.seed(7)

# --------------------------------------------------------------------------------------------------------------
# Matériaux (couleurs unies, pas de texture)
# --------------------------------------------------------------------------------------------------------------
PALETTE = {
    # Enduits (crème d'Alméras, sable de Chanzy, crépi ocre de Montcalm), pierre, salissures
    "Enduit_Creme": (0.80, 0.75, 0.62), "Enduit_Sable": (0.74, 0.67, 0.53), "Crepi_Ocre": (0.72, 0.60, 0.44),
    "Enduit_Gris": (0.66, 0.64, 0.59), "Enduit_Rose_Passe": (0.76, 0.64, 0.56), "Beton_1950": (0.82, 0.81, 0.77),
    "Enduit_Rapiece": (0.85, 0.82, 0.74), "Pierre": (0.79, 0.73, 0.61), "Pierre_Apparente": (0.60, 0.53, 0.42),
    "Salissure": (0.50, 0.46, 0.39), "Coulure": (0.56, 0.55, 0.51), "Soubassement": (0.52, 0.50, 0.46),
    # Menuiseries
    "Vitre": (0.11, 0.13, 0.15), "Vitre_Sale": (0.30, 0.32, 0.31), "Menuiserie": (0.80, 0.79, 0.74),
    "Bois_Vieux": (0.38, 0.32, 0.26), "Bois_Sombre": (0.25, 0.19, 0.14), "Planche": (0.55, 0.45, 0.32),
    "Volet_Gris_Passe": (0.63, 0.65, 0.63), "Volet_Vert_Passe": (0.47, 0.55, 0.49), "Volet_Bleu_Passe": (0.50, 0.58, 0.63),
    "Volet_Brun_Passe": (0.48, 0.37, 0.30), "Volet_Roulant": (0.74, 0.74, 0.71), "Fer_Forge": (0.10, 0.10, 0.10),
    "Rideau_Fer": (0.47, 0.49, 0.50), "Porte_Metal": (0.30, 0.34, 0.35), "Encadrement": (0.86, 0.85, 0.80),
    # Toits
    "Tuile": (0.70, 0.40, 0.28), "Tuile_Vieille": (0.58, 0.38, 0.29), "Tuile_Delavee": (0.72, 0.53, 0.42),
    "Genoise": (0.70, 0.50, 0.38), "Toit_Plat": (0.50, 0.50, 0.48),
    # Tuyaux, câbles, équipements
    "Zinc": (0.58, 0.60, 0.61), "Fonte": (0.22, 0.22, 0.23), "PVC": (0.78, 0.77, 0.72), "Gaz_Jaune": (0.82, 0.66, 0.18),
    "Fil": (0.04, 0.04, 0.04), "Metal": (0.26, 0.27, 0.29), "Metal_Clair": (0.66, 0.67, 0.68),
    "Coffret": (0.78, 0.77, 0.72), "Clim": (0.80, 0.80, 0.77), "Antenne": (0.50, 0.51, 0.52), "Parabole": (0.82, 0.82, 0.79),
    "Sodium": (1.0, 0.62, 0.25), "Pot": (0.66, 0.36, 0.23), "Plante": (0.27, 0.40, 0.21),
    "Rouille": (0.34, 0.19, 0.11), "Rouille_Claire": (0.50, 0.31, 0.19), "Peinture_Ecaillee": (0.28, 0.32, 0.29),
    "Verre_Lampe": (0.74, 0.71, 0.60), "Ampoule_Morte": (0.36, 0.34, 0.29), "Scotch": (0.20, 0.22, 0.28),
    # Végétation
    "Feuillage": (0.22, 0.33, 0.14), "Feuillage_Sombre": (0.14, 0.23, 0.10), "Feuillage_Clair": (0.33, 0.43, 0.19),
    "Lierre": (0.15, 0.26, 0.12), "Tronc": (0.45, 0.43, 0.38), "Herbe": (0.36, 0.44, 0.20), "Herbe_Seche": (0.58, 0.54, 0.33),
    # Sol
    "Beton_Rue": (0.55, 0.54, 0.50), "Beton_Terrain": (0.59, 0.58, 0.54), "Joint": (0.33, 0.32, 0.30),
    "Fissure": (0.30, 0.29, 0.27), "Tache": (0.45, 0.44, 0.40), "Goudron": (0.16, 0.16, 0.17), "Goudron_Vieux": (0.26, 0.26, 0.26),
    "Pave": (0.50, 0.47, 0.42), "Pave_Clair": (0.60, 0.57, 0.51), "Pave_Sombre": (0.40, 0.38, 0.35),
    "Trottoir": (0.58, 0.56, 0.52), "Bordure": (0.70, 0.68, 0.63),
    "Plaque_Egout": (0.15, 0.15, 0.16), "Trou": (0.02, 0.02, 0.02), "Terre": (0.45, 0.36, 0.27),
    # Chantier, mobilier, signalisation
    "Conteneur": (0.27, 0.38, 0.46), "Conteneur_Interieur": (0.17, 0.21, 0.24), "Conteneur_Rouille": (0.42, 0.24, 0.13),
    "Beton_Bloc": (0.74, 0.73, 0.70), "Beton_Bloc_Sombre": (0.60, 0.59, 0.56),
    "Barriere_Rouge": (0.82, 0.14, 0.11), "Barriere_Blanc": (0.93, 0.93, 0.93), "Cone_Orange": (0.95, 0.42, 0.08),
    "Panneau_Rouge": (0.80, 0.10, 0.10), "Panneau_Blanc": (0.95, 0.95, 0.95), "Panneau_Bleu": (0.10, 0.25, 0.60),
    "Panneau_Jaune": (0.96, 0.76, 0.10), "Echafaudage": (0.62, 0.63, 0.65), "Bache": (0.84, 0.86, 0.88),
    "Poubelle_Vert": (0.20, 0.38, 0.24), "Poubelle_Jaune": (0.90, 0.75, 0.15), "Caoutchouc": (0.08, 0.08, 0.08),
}
EMISSIVE = {"Sodium": 3.0}


def material(name):
    mat = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    c = PALETTE[name]
    mat.diffuse_color = (*c, 1.0)
    bsdf = mat.node_tree.nodes.get("Principled BSDF") if mat.node_tree else None
    if bsdf is not None:
        bsdf.inputs["Base Color"].default_value = (*c, 1.0)
        bsdf.inputs["Roughness"].default_value = 0.35 if name in ("Vitre", "Metal", "Zinc") else 0.9
        if name in EMISSIVE and "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = (*c, 1.0)
            bsdf.inputs["Emission Strength"].default_value = EMISSIVE[name]
    return mat


# --------------------------------------------------------------------------------------------------------------
# Collections
# --------------------------------------------------------------------------------------------------------------
scene = bpy.context.scene
WORK = "Impasse"
DRAFT = "Brouillon (ancien)"
KEEP_COLLS = ()


def ensure_collection(name, parent):
    coll = bpy.data.collections.get(name)
    if coll is None:
        coll = bpy.data.collections.new(name)
    if coll.name not in parent.children:
        parent.children.link(coll)
    return coll


def all_objects(coll):
    objs = set(coll.objects)
    for c in coll.children:
        objs |= all_objects(c)
    return objs


def remove_tree(coll):
    for c in list(coll.children):
        remove_tree(c)
    for o in list(coll.objects):
        if len(o.users_collection) == 1:
            bpy.data.objects.remove(o, do_unlink=True)
        else:
            coll.objects.unlink(o)
    bpy.data.collections.remove(coll)


work = bpy.data.collections.get(WORK)
draft = bpy.data.collections.get(DRAFT)
KEEP = {}

if draft is None:
    # Premier passage : le brouillon part dans sa collection, la collection de travail repart de zéro
    draft = bpy.data.collections.new(DRAFT)
    scene.collection.children.link(draft)
    kept = {}
    for o in list(all_objects(work)) + [o for o in scene.collection.objects if o.type == "MESH"]:
        if o.name in KEEP:
            kept[o.name] = o
            continue
        for c in list(o.users_collection):
            c.objects.unlink(o)
        draft.objects.link(o)
    for c in list(work.children):
        work.children.unlink(c)
    for name, o in kept.items():
        for c in list(o.users_collection):
            c.objects.unlink(o)
        ensure_collection(KEEP[name], work).objects.link(o)
else:
    # Passage suivant : on remplace ce que le script a généré ; les boules de végétation et les cages du brouillon
    # (remplacées par la végétation et les conteneurs) rejoignent le brouillon
    for name in ("Sphere.006", "Cube.023", "Cube.029"):
        o = bpy.data.objects.get(name)
        if o is not None and draft not in o.users_collection:
            for c in list(o.users_collection):
                c.objects.unlink(o)
            draft.objects.link(o)
    for c in list(work.children):
        if c.name not in KEEP_COLLS:
            remove_tree(c)
    for o in list(work.objects):
        bpy.data.objects.remove(o, do_unlink=True)

layer = bpy.context.view_layer.layer_collection.children.get(DRAFT)
if layer is not None:
    layer.exclude = True


# --------------------------------------------------------------------------------------------------------------
# Construction de maillages
# --------------------------------------------------------------------------------------------------------------
class Part:
    """Un objet en construction : bmesh + liste de matériaux"""

    def __init__(self, name, coll):
        self.name, self.coll = name, coll
        self.bm = bmesh.new()
        self.mats = []
        self.cache = {}

    def mi(self, mat):
        if mat not in self.mats:
            self.mats.append(mat)
        return self.mats.index(mat)

    def v(self, co, shared=False):
        if not shared:
            return self.bm.verts.new(co)
        key = (round(co[0], 4), round(co[1], 4), round(co[2], 4))
        vert = self.cache.get(key)
        if vert is None:
            vert = self.cache[key] = self.bm.verts.new(co)
        return vert

    def face(self, verts, mat):
        try:
            f = self.bm.faces.new(verts)
        except ValueError:
            return None
        f.material_index = self.mi(mat)
        return f

    def box(self, mn, mx, mat, bottom=True, bevel=0.0):
        x0, y0, z0 = mn
        x1, y1, z1 = mx
        if x1 < x0: x0, x1 = x1, x0
        if y1 < y0: y0, y1 = y1, y0
        if z1 < z0: z0, z1 = z1, z0
        vs = [self.v(c) for c in ((x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0),
                                   (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1))]
        quads = [(4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]
        if bottom:
            quads.append((0, 3, 2, 1))
        faces = [self.face([vs[i] for i in q], mat) for q in quads]
        if bevel > 0:
            edges = {e for f in faces if f for e in f.edges}
            try:
                bmesh.ops.bevel(self.bm, geom=list(edges), offset=bevel, segments=1, profile=0.5, affect="EDGES")
            except TypeError:
                pass
        return faces

    def prism(self, pts, offset, mat):
        """Polygone (points monde) extrudé de offset : prisme fermé"""
        a = [self.v(Vector(p)) for p in pts]
        b = [self.v(Vector(p) + Vector(offset)) for p in pts]
        self.face(a, mat)
        self.face(list(reversed(b)), mat)
        n = len(pts)
        for i in range(n):
            j = (i + 1) % n
            self.face([a[i], a[j], b[j], b[i]], mat)

    def tube(self, points, r, mat, segs=6, caps=True):
        """Tube le long d'une polyligne (fils, tuyaux, montants)"""
        pts = [Vector(p) for p in points]
        rings = []
        for i, p in enumerate(pts):
            t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
            up = Vector((0, 0, 1)) if abs(t.z) < 0.9 else Vector((1, 0, 0))
            a = t.cross(up).normalized()
            b = t.cross(a).normalized()
            rings.append([self.v(p + (a * math.cos(2 * math.pi * k / segs) + b * math.sin(2 * math.pi * k / segs)) * r)
                          for k in range(segs)])
        for r0, r1 in zip(rings, rings[1:]):
            for k in range(segs):
                self.face([r0[k], r0[(k + 1) % segs], r1[(k + 1) % segs], r1[k]], mat)
        if caps:
            self.face(list(reversed(rings[0])), mat)
            self.face(rings[-1], mat)

    def cyl(self, p0, p1, r, mat, segs=8, r1=None, caps=True):
        """Cylindre (ou cône si r1) de p0 à p1"""
        p0, p1 = Vector(p0), Vector(p1)
        t = (p1 - p0).normalized()
        up = Vector((0, 0, 1)) if abs(t.z) < 0.9 else Vector((1, 0, 0))
        a = t.cross(up).normalized()
        b = t.cross(a).normalized()
        r1 = r if r1 is None else r1
        ring0 = [self.v(p0 + (a * math.cos(2 * math.pi * k / segs) + b * math.sin(2 * math.pi * k / segs)) * r) for k in range(segs)]
        if r1 <= 0:
            tip = self.v(p1)
            for k in range(segs):
                self.face([ring0[k], ring0[(k + 1) % segs], tip], mat)
        else:
            ring1 = [self.v(p1 + (a * math.cos(2 * math.pi * k / segs) + b * math.sin(2 * math.pi * k / segs)) * r1) for k in range(segs)]
            for k in range(segs):
                self.face([ring0[k], ring0[(k + 1) % segs], ring1[(k + 1) % segs], ring1[k]], mat)
            if caps:
                self.face(ring1, mat)
        if caps:
            self.face(list(reversed(ring0)), mat)

    def blob(self, c, r, mat, sub=1, jitter=0.3, squash=(1, 1, 1), seed=0.0):
        """Masse bosselée (feuillage) : icosphère déformée par un bruit doux"""
        tmp = bmesh.new()
        bmesh.ops.create_icosphere(tmp, subdivisions=sub, radius=1.0)
        off = Vector((seed * 37.0, seed * 11.0, seed * 23.0))
        vm = {}
        for vt in tmp.verts:
            d = vt.co.normalized()
            k = r * (1 + jitter * noise.noise(d * 1.7 + off))
            vm[vt] = self.v(Vector(c) + Vector((d.x * squash[0], d.y * squash[1], d.z * squash[2])) * k)
        for f in tmp.faces:
            self.face([vm[vt] for vt in f.verts], mat)
        tmp.free()

    def finish(self):
        if len(self.bm.faces) == 0:
            self.bm.free()
            return None
        bmesh.ops.recalc_face_normals(self.bm, faces=list(self.bm.faces))
        mesh = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(mesh)
        self.bm.free()
        for m in self.mats:
            mesh.materials.append(material(m))
        obj = bpy.data.objects.new(self.name, mesh)
        self.coll.objects.link(obj)
        return obj


def catenary(p0, p1, sag, n=14):
    p0, p1 = Vector(p0), Vector(p1)
    return [p0.lerp(p1, i / n) - Vector((0, 0, sag * 4 * (i / n) * (1 - i / n))) for i in range(n + 1)]


# --------------------------------------------------------------------------------------------------------------
# Repère d'une façade : u le long du mur (sens anti-horaire vu de dessus), z vers le haut, d vers l'extérieur
# --------------------------------------------------------------------------------------------------------------
SIDES = ("-y", "+x", "+y", "-x")


def side_frame(b, side):
    x0, x1, y0, y1 = b["x0"], b["x1"], b["y0"], b["y1"]
    if side == "-y":
        return Vector((x0, y0, 0)), Vector((1, 0, 0)), Vector((0, -1, 0)), x1 - x0
    if side == "+x":
        return Vector((x1, y0, 0)), Vector((0, 1, 0)), Vector((1, 0, 0)), y1 - y0
    if side == "+y":
        return Vector((x1, y1, 0)), Vector((-1, 0, 0)), Vector((0, 1, 0)), x1 - x0
    return Vector((x0, y1, 0)), Vector((0, -1, 0)), Vector((-1, 0, 0)), y1 - y0


def sp(b, side, u, z, d=0.0):
    o, t, n, _ = side_frame(b, side)
    return o + t * u + n * d + Vector((0, 0, z))


def side_box(part, b, side, u0, u1, z0, z1, d0, d1, mat, bottom=True):
    a, c = sp(b, side, u0, z0, d0), sp(b, side, u1, z1, d1)
    part.box((min(a.x, c.x), min(a.y, c.y), min(a.z, c.z)), (max(a.x, c.x), max(a.y, c.y), max(a.z, c.z)), mat, bottom)


def side_prism(part, b, side, pts_uz, d0, d1, mat):
    """Polygone dessiné dans le plan de la façade (u, z), épaisseur de d0 à d1"""
    _, _, n, _ = side_frame(b, side)
    part.prism([sp(b, side, u, z, d0) for u, z in pts_uz], n * (d1 - d0), mat)


def u_at(b, side, coord):
    """Abscisse u sur un côté à partir d'une coordonnée monde (x ou y selon le côté)"""
    o, t, _, _ = side_frame(b, side)
    return (coord - o.x) * t.x if abs(t.x) > 0 else (coord - o.y) * t.y


def side_len(b, side):
    return side_frame(b, side)[3]


# --------------------------------------------------------------------------------------------------------------
# Ouvertures
# --------------------------------------------------------------------------------------------------------------
def op(kind, side, u0, u1, z0, z1, **kw):
    return dict(kind=kind, side=side, u0=u0, u1=u1, z0=z0, z1=z1, **kw)


def free(ops, side, u0, u1, z0, z1, margin=0.3):
    for o in ops:
        if o["side"] == side and u0 < o["u1"] + margin and u1 > o["u0"] - margin and z0 < o["z1"] + margin and z1 > o["z0"] - margin:
            return False
    return True


def floors_of(b):
    """Hauteur du plancher de chaque niveau habitable"""
    st, e = b["style"], b["eave"]
    if st == "vieux":
        out, z = [0.0], 3.0
        while z + 2.0 < e - 0.2:
            out.append(z)
            z += 2.75
    elif st == "1900":
        out, z = [0.0], 3.3 if e > 8 else 3.0
        while z + 2.35 < e - 0.25:
            out.append(z)
            z += 2.95
    else:
        out = [0.0] + [3.6 + 3.1 * i for i in range(int((e - 3.6 - 2.3) / 3.1) + 1)]
    return out


def gen_vieux(b, rng):
    ops = b["openings"]
    fl = floors_of(b)
    for side in SIDES:
        L = side_len(b, side)
        main = side in b["main"]
        if main and not any(o["side"] == side and o["z0"] < 1.0 for o in ops) and L > 3:
            # Rez-de-chaussée par défaut : porte en arc + une petite fenêtre grillagée
            u = rng.uniform(1.0, L - 2.2)
            ops.append(op("door", side, u, u + 1.15, 0.0, 2.55, arch=True))
            for _ in range(6):
                u = rng.uniform(0.6, L - 1.4)
                if free(ops, side, u, u + 0.7, 0.9, 1.8):
                    ops.append(op("window", side, u, u + 0.7, 0.95, 1.8, grille=True))
                    break
        for fz in fl[1:]:
            if main:
                slots = max(1, int(L / 2.7))
                step = L / slots
                for i in range(slots):
                    if rng.random() < 0.28:
                        continue
                    tall = fz > 0 and rng.random() < 0.18
                    w = rng.uniform(0.6, 0.95) if not tall else rng.uniform(0.8, 0.95)
                    h = rng.uniform(0.85, 1.35) if not tall else 1.95
                    u = (i + 0.5) * step - w / 2 + rng.uniform(-0.3, 0.3) * step * 0.5
                    z0 = fz + (rng.uniform(0.75, 1.05) if not tall else 0.08)
                    u = max(0.45, min(L - 0.45 - w, u))
                    if z0 + h > b["eave"] - 0.45 or not free(ops, side, u, u + w, z0, z0 + h):
                        continue
                    ops.append(op("window", side, u, u + w, z0, z0 + h, balconnet=tall))
            elif L > 3 and rng.random() < 0.3:
                w = rng.uniform(0.5, 0.7)
                u = rng.uniform(0.8, L - 0.8 - w)
                z0 = fz + rng.uniform(0.9, 1.2)
                if z0 + 0.8 < b["eave"] - 0.45 and free(ops, side, u, u + w, z0, z0 + 0.8):
                    ops.append(op("window", side, u, u + w, z0, z0 + 0.8))
        # Une ancienne ouverture murée par côté principal, une fois sur deux
        if main and L > 4 and rng.random() < 0.5:
            for _ in range(8):
                w = rng.uniform(0.8, 1.6)
                u = rng.uniform(0.5, L - 0.5 - w)
                z0 = rng.choice(fl)
                z0, z1 = (0.0, 2.2) if z0 == 0 else (z0 + 0.6, z0 + 1.9)
                if z1 < b["eave"] - 0.4 and free(ops, side, u, u + w, z0, z1, 0.25):
                    ops.append(op("muree", side, u, u + w, z0, z1, arch=(z0 == 0 and rng.random() < 0.5)))
                    break
    for o in ops:
        o.setdefault("depth", {"window": 0.34, "door": 0.34, "muree": 0.05}.get(o["kind"], 0.22))
        if o["kind"] == "window":
            r = rng.random()
            o.setdefault("etat", "planches" if r < 0.1 else "volets_bois" if r < 0.3 else "vitre")


def gen_1900(b, rng):
    ops = b["openings"]
    fl = floors_of(b)
    shutter = b.get("shutter", "Volet_Gris_Passe")
    for side in SIDES:
        L = side_len(b, side)
        main = side in b["main"]
        if main:
            n = max(1, int((L - 0.8) / 2.35))
            us = [(L / n) * (i + 0.5) for i in range(n)]
            for k, fz in enumerate(fl[1:]):
                for i, uc in enumerate(us):
                    if b.get("atelier") and k == 0:
                        continue
                    o = op("window", side, uc - 0.47, uc + 0.47, fz + 0.08, fz + 2.15, balconnet=True)
                    if free(ops, side, o["u0"], o["u1"], o["z0"], o["z1"], 0.2):
                        ops.append(o)
                if k == 0 and n >= 3 and not b.get("atelier") and b.get("balcon", True):
                    b.setdefault("balcons", []).append((side, us[0] - 0.75, us[-1] + 0.75, fz))
            top = fl[-1] + 2.15 + (0.0 if len(fl) > 1 else 3.0)
            if len(fl) > 1 and b["eave"] - top > 1.25:  # fenêtres d'attique, basses
                for uc in us:
                    z0 = top + 0.35
                    ops.append(op("window", side, uc - 0.42, uc + 0.42, z0, min(z0 + 0.6, b["eave"] - 0.45)))
        else:
            n = int(L / 3.6)
            for fz in fl[1:]:
                for i in range(n):
                    if rng.random() < 0.5:
                        continue
                    uc = (L / n) * (i + 0.5)
                    o = op("window", side, uc - 0.42, uc + 0.42, fz + 0.9, fz + 2.3)
                    if o["z1"] < b["eave"] - 0.4 and free(ops, side, o["u0"], o["u1"], o["z0"], o["z1"]):
                        ops.append(o)
    for o in ops:
        o.setdefault("depth", 0.26)
        if o["kind"] == "window":
            r = rng.random()
            o.setdefault("etat", "fermees" if r < 0.25 else "mi" if r < 0.4 else "repliees")
            o.setdefault("shutter", shutter)


def gen_1950(b, rng):
    ops = b["openings"]
    for side in SIDES:
        L = side_len(b, side)
        n = int((L - 1.0) / 2.6)
        for fz in floors_of(b)[1:]:
            for i in range(n):
                uc = (L / n) * (i + 0.5)
                ops.append(op("window", side, uc - 0.72, uc + 0.72, fz + 0.9, fz + 2.25, roulant=rng.choice((0.0, 0.2, 0.5, 0.5, 0.8, 1.0))))
    for o in ops:
        o.setdefault("depth", 0.22)


# --------------------------------------------------------------------------------------------------------------
# Murs
# --------------------------------------------------------------------------------------------------------------
BACK = {"window": "Vitre", "door": "Bois_Vieux", "shop": "Rideau_Fer", "garage": "Bois_Vieux", "muree": "Enduit_Rapiece",
        "atelier": "Vitre_Sale"}


def reveal_mat(b, o):
    if o["kind"] in ("shop", "garage"):
        return b["facade"] if b["style"] == "vieux" else "Soubassement"
    return {"vieux": b["facade"], "1900": "Pierre", "1950": "Encadrement"}[b["style"]]


def build_body(b, coll):
    """Murs : grille propre par façade, ouvertures en retrait, pignons, dessus fermé si toit plat ou à un pan"""
    part = Part(f"{b['name']}_Murs", coll)
    fac, base, eave = b["facade"], -0.2, b["eave"]
    plinth = b.get("plinth")
    ops = b["openings"]
    zs = {base, eave} | ({plinth} if plinth else set())
    for o in ops:
        zs |= {o["z0"], o["z1"]}
    zs = sorted(z for z in zs if base <= z <= eave)
    opening_faces = []
    for side in SIDES:
        _, _, n, L = side_frame(b, side)
        side_ops = [o for o in ops if o["side"] == side]
        us = sorted({0.0, L} | {max(0.0, o["u0"]) for o in side_ops} | {min(L, o["u1"]) for o in side_ops})
        grid = [[part.v(sp(b, side, u, z), shared=True) for z in zs] for u in us]
        for i in range(len(us) - 1):
            for j in range(len(zs) - 1):
                um, zm = (us[i] + us[i + 1]) / 2, (zs[j] + zs[j + 1]) / 2
                inside = next((o for o in side_ops if o["u0"] <= um <= o["u1"] and o["z0"] <= zm <= o["z1"]), None)
                mat = b.get("plinth_mat", "Soubassement") if plinth and zm < plinth and inside is None else fac
                f = part.face([grid[i][j], grid[i + 1][j], grid[i + 1][j + 1], grid[i][j + 1]], mat)
                if inside is not None and f is not None:
                    opening_faces.append((inside, f, n))
        if b["roof"][0] == "gable" and side in ("-y", "+y"):
            top = [grid[i][-1] for i in range(len(us))]
            apex = part.v(sp(b, side, L / 2, b["roof"][1]), shared=True)
            part.face(top + [apex], fac)
    if b["roof"][0] != "gable":
        perim = []
        for side in SIDES:
            L = side_len(b, side)
            side_ops = [o for o in ops if o["side"] == side]
            us = sorted({0.0, L} | {max(0.0, o["u0"]) for o in side_ops} | {min(L, o["u1"]) for o in side_ops})
            for u in us[:-1]:
                perim.append(part.v(sp(b, side, u, eave), shared=True))
        part.face(perim, "Toit_Plat")

    by_opening = {}
    for o, f, n in opening_faces:
        by_opening.setdefault(id(o), (o, n, []))[2].append(f)
    for o, n, faces in by_opening.values():
        ret = bmesh.ops.extrude_face_region(part.bm, geom=faces)
        new_faces = [g for g in ret["geom"] if isinstance(g, bmesh.types.BMFace)]
        new_verts = [g for g in ret["geom"] if isinstance(g, bmesh.types.BMVert)]
        bmesh.ops.translate(part.bm, verts=new_verts, vec=-n * o["depth"])
        bmesh.ops.delete(part.bm, geom=faces, context="FACES")
        moved = set(new_verts)
        back = o.get("back", BACK[o["kind"]])
        rv = reveal_mat(b, o)
        for f in new_faces:
            f.material_index = part.mi(back if all(v in moved for v in f.verts) else rv)
    return part.finish()


# --------------------------------------------------------------------------------------------------------------
# Détails des ouvertures
# --------------------------------------------------------------------------------------------------------------
def arch_parts(part, b, o, fill_mat, stone=True):
    """Arc en plein cintre dans le haut d'une ouverture : écoinçons pleins + claveaux et piédroits en pierre"""
    side, u0, u1, z1, depth = o["side"], o["u0"], o["u1"], o["z1"], o["depth"]
    r = (u1 - u0) / 2
    uc, zs = (u0 + u1) / 2, z1 - r
    arc_l = [(uc + r * math.cos(a), zs + r * math.sin(a)) for a in [math.pi - (math.pi / 2) * k / 6 for k in range(1, 7)]]
    arc_r = [(uc + r * math.cos(a), zs + r * math.sin(a)) for a in [math.pi / 2 - (math.pi / 2) * k / 6 for k in range(1, 7)]]
    side_prism(part, b, side, [(u0, z1), (u0, zs)] + arc_l, -depth + 0.004, 0.0, fill_mat)
    side_prism(part, b, side, [(u1, z1), (uc, z1)] + arc_r[:-1] + [(u1, zs)], -depth + 0.004, 0.0, fill_mat)
    if not stone:
        return
    n = 9
    for k in range(n):
        a0, a1 = math.pi * k / n + 0.012, math.pi * (k + 1) / n - 0.012
        ro = r + (0.27 if k % 2 == 0 else 0.22)
        pts = [(uc + r * math.cos(a0), zs + r * math.sin(a0)), (uc + ro * math.cos(a0), zs + ro * math.sin(a0)),
               (uc + ro * math.cos(a1), zs + ro * math.sin(a1)), (uc + r * math.cos(a1), zs + r * math.sin(a1))]
        side_prism(part, b, side, pts, 0.0, 0.018, "Pierre")
    z, k = 0.0, 0
    while z + 0.3 < zs:
        w = 0.3 if k % 2 == 0 else 0.19
        side_box(part, b, side, u0 - w, u0 - 0.005, z, z + 0.3, 0.0, 0.018, "Pierre")
        side_box(part, b, side, u1 + 0.005, u1 + w, z, z + 0.3, 0.0, 0.018, "Pierre")
        z += 0.32
        k += 1


def planks(part, b, side, u0, u1, z0, z1, d, mat, width=0.13, vertical=True):
    if vertical:
        u = u0
        while u < u1 - 0.02:
            side_box(part, b, side, u + 0.008, min(u + width, u1) - 0.008, z0, z1, d, d + 0.022, mat)
            u += width
    else:
        z = z0
        while z < z1 - 0.02:
            side_box(part, b, side, u0, u1, z + 0.008, min(z + width, z1) - 0.008, d, d + 0.022, mat)
            z += width


def railing(part, b, side, u0, u1, z0, d, h=0.95, step=0.11):
    side_box(part, b, side, u0, u1, z0 + h - 0.035, z0 + h, d, d + 0.035, "Fer_Forge")
    side_box(part, b, side, u0, u1, z0 + 0.06, z0 + 0.09, d, d + 0.025, "Fer_Forge")
    side_box(part, b, side, u0, u1, z0 + h * 0.62, z0 + h * 0.62 + 0.025, d, d + 0.025, "Fer_Forge")
    n = max(2, int((u1 - u0) / step))
    for i in range(n + 1):
        uu = u0 + (u1 - u0 - 0.018) * i / n
        side_box(part, b, side, uu, uu + 0.018, z0 + 0.06, z0 + h, d + 0.004, d + 0.022, "Fer_Forge")


def window_details(part, b, o, rng):
    side, u0, u1, z0, z1, depth = o["side"], o["u0"], o["u1"], o["z0"], o["z1"], o["depth"]
    w, h, st = u1 - u0, z1 - z0, b["style"]
    back = -depth + 0.005
    if st == "vieux":
        side_box(part, b, side, u0 - 0.07, u1 + 0.07, z0 - 0.08, z0 + 0.005, -0.03, 0.05, "Pierre")
        etat = o.get("etat", "vitre")
        if etat == "planches":
            planks(part, b, side, u0 + 0.02, u1 - 0.02, z0, z1, -0.12, "Planche", 0.16, vertical=False)
        else:
            side_box(part, b, side, u0, u1, z1 - 0.05, z1, back, back + 0.05, "Bois_Vieux")
            side_box(part, b, side, (u0 + u1) / 2 - 0.025, (u0 + u1) / 2 + 0.025, z0, z1, back, back + 0.05, "Bois_Vieux")
            side_box(part, b, side, u0, u1, z0 + h * 0.6, z0 + h * 0.6 + 0.04, back, back + 0.05, "Bois_Vieux")
            if etat == "volets_bois":
                planks(part, b, side, u0 + 0.01, u1 - 0.01, z0, z1, -depth + 0.07, "Volet_Brun_Passe", 0.12)
        if o.get("grille"):
            for i in range(1, int(w / 0.11) + 1):
                uu = u0 + i * w / (int(w / 0.11) + 1)
                side_box(part, b, side, uu - 0.012, uu + 0.012, z0, z1, -0.1, -0.075, "Fer_Forge")
            for zz in (z0 + 0.12, z1 - 0.12):
                side_box(part, b, side, u0, u1, zz - 0.015, zz + 0.015, -0.1, -0.07, "Fer_Forge")
        if o.get("balconnet"):
            railing(part, b, side, u0 - 0.05, u1 + 0.05, z0, 0.02)
    elif st == "1900":
        sh = o.get("shutter", "Volet_Gris_Passe")
        fr = 0.13
        side_box(part, b, side, u0 - fr, u0, z0, z1, 0.0, 0.035, "Pierre")
        side_box(part, b, side, u1, u1 + fr, z0, z1, 0.0, 0.035, "Pierre")
        side_box(part, b, side, u0 - fr, u1 + fr, z1, z1 + 0.2, 0.0, 0.035, "Pierre")
        side_box(part, b, side, (u0 + u1) / 2 - 0.1, (u0 + u1) / 2 + 0.1, z1 - 0.03, z1 + 0.24, 0.0, 0.06, "Pierre")
        side_box(part, b, side, u0 - fr - 0.03, u1 + fr + 0.03, z0 - 0.09, z0, -0.02, 0.07, "Pierre")
        # Menuiserie à petits bois
        side_box(part, b, side, (u0 + u1) / 2 - 0.025, (u0 + u1) / 2 + 0.025, z0, z1, back, back + 0.05, "Menuiserie")
        for f in (0.34, 0.67):
            side_box(part, b, side, u0, u1, z0 + h * f, z0 + h * f + 0.03, back, back + 0.04, "Menuiserie")
        etat = o.get("etat", "repliees")
        if etat in ("repliees", "mi"):
            side_box(part, b, side, u0 + 0.005, u0 + 0.06, z0 + 0.02, z1 - 0.02, -0.2, -0.02, sh)
            if etat == "repliees":
                side_box(part, b, side, u1 - 0.06, u1 - 0.005, z0 + 0.02, z1 - 0.02, -0.2, -0.02, sh)
        if etat in ("fermees", "mi"):
            ua = u0 if etat == "fermees" else (u0 + u1) / 2
            side_box(part, b, side, ua, u1, z0 + 0.02, z1 - 0.02, -0.08, -0.05, sh)
            z = z0 + 0.06
            while z < z1 - 0.06:
                side_box(part, b, side, ua + 0.03, u1 - 0.03, z, z + 0.025, -0.05, -0.035, sh)
                z += 0.085
        if o.get("balconnet"):
            railing(part, b, side, u0 - 0.04, u1 + 0.04, z0, 0.035)
    else:
        side_box(part, b, side, u0 - 0.05, u1 + 0.05, z0 - 0.06, z0, -0.02, 0.06, "Encadrement")
        side_box(part, b, side, (u0 + u1) / 2 - 0.02, (u0 + u1) / 2 + 0.02, z0, z1, back, back + 0.04, "Menuiserie")
        side_box(part, b, side, u0, u1, z1 - 0.25, z1, -0.2, -0.03, "Volet_Roulant")
        f = o.get("roulant", 0.0)
        if f > 0:
            zb = z1 - 0.25 - f * (h - 0.25)
            side_box(part, b, side, u0 + 0.01, u1 - 0.01, zb, z1 - 0.25, -0.1, -0.08, "Volet_Roulant")
            side_box(part, b, side, u0 + 0.01, u1 - 0.01, zb, zb + 0.04, -0.08, -0.06, "Metal")


def door_details(part, b, o, rng):
    side, u0, u1, z1, depth = o["side"], o["u0"], o["u1"], o["z1"], o["depth"]
    back = -depth + 0.005
    if o.get("arch"):
        planks(part, b, side, u0, u1, 0.0, z1, back, "Bois_Sombre", 0.14)
        arch_parts(part, b, o, b["facade"])
    elif b["style"] == "1900" and o.get("imposte", True):
        fr = 0.15
        side_box(part, b, side, u0 - fr, u0, 0.0, z1, 0.0, 0.04, "Pierre")
        side_box(part, b, side, u1, u1 + fr, 0.0, z1, 0.0, 0.04, "Pierre")
        side_box(part, b, side, u0 - fr, u1 + fr, z1, z1 + 0.25, 0.0, 0.04, "Pierre")
        zi = z1 - 0.6
        side_box(part, b, side, u0, u1, zi - 0.06, zi, back, back + 0.06, "Bois_Sombre")
        side_box(part, b, side, u0, u1, zi, z1, back, back + 0.01, "Vitre")
        for i in range(1, 6):
            uu = u0 + i * (u1 - u0) / 6
            side_box(part, b, side, uu - 0.012, uu + 0.012, zi, z1, back + 0.01, back + 0.03, "Fer_Forge")
        for (a, c) in ((u0 + 0.06, (u0 + u1) / 2 - 0.04), ((u0 + u1) / 2 + 0.04, u1 - 0.06)):
            side_box(part, b, side, a, c, 0.15, 1.0, back, back + 0.03, "Bois_Sombre")
            side_box(part, b, side, a, c, 1.15, zi - 0.15, back, back + 0.03, "Bois_Sombre")
    else:
        planks(part, b, side, u0, u1, 0.0, z1, back, o.get("door_mat", "Bois_Vieux"), 0.16)
        side_box(part, b, side, u0 - 0.06, u1 + 0.06, z1, z1 + 0.18, 0.0, 0.03, "Pierre")
    side_box(part, b, side, u0 - 0.05, u1 + 0.05, -0.1, 0.17, -depth, 0.22, "Pierre")  # seuil


def shop_details(part, b, o, rng):
    side, u0, u1, z0, z1, depth = o["side"], o["u0"], o["u1"], o["z0"], o["z1"], o["depth"]
    n = int((z1 - z0) / 0.16)
    for i in range(1, n):
        zz = z0 + i * (z1 - z0) / n
        side_box(part, b, side, u0, u1, zz, zz + 0.025, -depth, -depth + 0.02, "Metal_Clair")
    side_box(part, b, side, u0 - 0.04, u1 + 0.04, z1, z1 + 0.3, 0.0, 0.16, "Rideau_Fer")
    side_box(part, b, side, u0 - 0.06, u0, z0, z1, 0.0, 0.05, "Metal")
    side_box(part, b, side, u1, u1 + 0.06, z0, z1, 0.0, 0.05, "Metal")


def garage_details(part, b, o, rng):
    side, u0, u1, z0, z1, depth = o["side"], o["u0"], o["u1"], o["z0"], o["z1"], o["depth"]
    planks(part, b, side, u0, u1, z0, z1, -depth + 0.005, "Bois_Vieux", 0.17)
    m = (u0 + u1) / 2
    side_box(part, b, side, m - 0.02, m + 0.02, z0, z1, -depth + 0.03, -depth + 0.06, "Bois_Sombre")
    for zz in (z0 + 0.35, z1 - 0.45):
        side_box(part, b, side, u0 + 0.05, u1 - 0.05, zz, zz + 0.12, -depth + 0.03, -depth + 0.05, "Bois_Sombre")
    side_box(part, b, side, u0 - 0.1, u1 + 0.1, z1, z1 + 0.22, 0.0, 0.03, "Pierre" if b["style"] != "vieux" else "Bois_Sombre")


def atelier_details(part, b, o, rng):
    """Verrière d'atelier 1930 : petits carreaux sur cadre métallique, quelques carreaux bouchés"""
    side, u0, u1, z0, z1, depth = o["side"], o["u0"], o["u1"], o["z0"], o["z1"], o["depth"]
    d = -depth + 0.005
    nu, nz = max(2, round((u1 - u0) / 0.42)), max(2, round((z1 - z0) / 0.42))
    for i in range(nu + 1):
        uu = u0 + (u1 - u0) * i / nu
        side_box(part, b, side, uu - 0.022, uu + 0.022, z0, z1, d, d + 0.04, "Fer_Forge")
    for j in range(nz + 1):
        zz = z0 + (z1 - z0) * j / nz
        side_box(part, b, side, u0, u1, zz - 0.022, zz + 0.022, d, d + 0.04, "Fer_Forge")
    for i in range(nu):
        for j in range(nz):
            r = rng.random()
            if r < 0.12:
                mat = "Planche"
            elif r < 0.3:
                mat = "Vitre"
            else:
                continue
            side_box(part, b, side, u0 + (u1 - u0) * i / nu + 0.02, u0 + (u1 - u0) * (i + 1) / nu - 0.02,
                     z0 + (z1 - z0) * j / nz + 0.02, z0 + (z1 - z0) * (j + 1) / nz - 0.02, d, d + 0.01, mat)
    side_box(part, b, side, u0 - 0.06, u1 + 0.06, z0 - 0.08, z0, -0.02, 0.06, "Pierre" if b["style"] != "1950" else "Encadrement")


def facade_aging(part, b, rng):
    """Salissures en pied de mur, enduit tombé (pierre apparente) ou rapiécé, chaînes d'angle des maisons anciennes"""
    st = b["style"]
    for side in SIDES:
        L = side_len(b, side)
        if L < 1.0:
            continue
        side_ops = [o for o in b["openings"] if o["side"] == side]
        visible = side in b["main"] or side in b.get("visible", ())
        # Salissures : bande dentelée, interrompue par les ouvertures qui descendent au sol
        if st != "1950" or side in b["main"]:
            cuts = sorted((o["u0"], o["u1"]) for o in side_ops if o["z0"] < 0.5)
            spans, a = [], 0.0
            for c0, c1 in cuts:
                if c0 - a > 0.3:
                    spans.append((a, c0))
                a = max(a, c1)
            if L - a > 0.3:
                spans.append((a, L))
            lo, hi = (0.35, 1.0) if st == "vieux" else (0.25, 0.6)
            for s0, s1 in spans:
                n = max(1, int((s1 - s0) / 0.3))
                us = [s0 + (s1 - s0) * i / n for i in range(n + 1)]
                hs, h = [], rng.uniform(lo, hi)
                for _ in us:  # marche aléatoire lente : une remontée d'humidité, pas des dents de scie
                    h = min(hi, max(lo, h + rng.uniform(-0.06, 0.06)))
                    hs.append(h)
                for i in range(n):
                    side_prism(part, b, side, [(us[i], 0.0), (us[i + 1], 0.0), (us[i + 1], hs[i + 1]), (us[i], hs[i])],
                               0.0, 0.006, "Salissure")
        if not visible:
            continue
        # Coulures sous les appuis de fenêtre et sous l'égout
        for o in side_ops:
            if o["kind"] in ("window", "atelier") and o["z0"] > 1.5 and rng.random() < (0.6 if st == "1950" else 0.35):
                ln = rng.uniform(0.5, 1.6 if st == "1950" else 1.0)
                a, c = o["u0"] + rng.uniform(0.0, 0.2), o["u1"] - rng.uniform(0.0, 0.2)
                zt = o["z0"] - 0.1
                side_prism(part, b, side, [(a, zt), (c, zt), (c - 0.15, zt - ln), (a + 0.15, zt - ln)], 0.0, 0.005, "Coulure")
        for _ in range(int(L / 2.5) if st != "vieux" else 0):
            uu, ln = rng.uniform(0.3, L - 0.5), rng.uniform(0.8, 2.5)
            w = rng.uniform(0.12, 0.35)
            zt = b["eave"] - 0.05
            if free(side_ops, side, uu, uu + w, zt - ln, zt, 0.05):
                side_prism(part, b, side, [(uu, zt), (uu + w, zt), (uu + w * 0.7, zt - ln), (uu + w * 0.3, zt - ln)], 0.0, 0.005, "Coulure")
        # Enduit tombé / rapiécé
        count = {"vieux": rng.randint(4, 8), "1900": rng.randint(2, 4), "1950": rng.randint(0, 2)}[st]
        for _ in range(count * 3):
            if count <= 0:
                break
            rx, rz = rng.uniform(0.25, 0.85), rng.uniform(0.18, 0.5)
            uc, zc = rng.uniform(0.3 + rx, max(0.31 + rx, L - 0.3 - rx)), rng.uniform(0.9 + rz, max(0.91 + rz, b["eave"] - 0.6 - rz))
            if not free(side_ops, side, uc - rx, uc + rx, zc - rz, zc + rz, 0.12):
                continue
            k = rng.randint(6, 9)
            pts = [(uc + rx * rng.uniform(0.6, 1.0) * math.cos(2 * math.pi * i / k), zc + rz * rng.uniform(0.6, 1.0) * math.sin(2 * math.pi * i / k))
                   for i in range(k)]
            mat = "Pierre_Apparente" if (st == "vieux" and rng.random() < 0.7) else "Enduit_Rapiece"
            side_prism(part, b, side, pts, 0.0, 0.007, mat)
            count -= 1
        # Chaînes d'angle (vieux) : pierres en harpe qui apparaissent sur une partie de la hauteur
        if st == "vieux":
            for u_edge, sgn in ((0.0, 1), (L, -1)):
                if rng.random() < 0.5:
                    continue
                z, k, ztop = rng.uniform(0.0, 0.8), 0, rng.uniform(1.6, b["eave"] - 0.3)
                while z + 0.3 < ztop:
                    w = 0.42 if k % 2 == 0 else 0.26
                    ua, ub = (u_edge, u_edge + w) if sgn > 0 else (u_edge - w, u_edge)
                    if free(side_ops, side, ua, ub, z, z + 0.3, 0.05):
                        side_box(part, b, side, ua, ub, z, z + 0.3, 0.0, 0.012, "Pierre_Apparente")
                    z += 0.33
                    k += 1


def build_details(b, coll):
    part = Part(f"{b['name']}_Details", coll)
    rng = random.Random(b["name"] + "/details")
    for o in b["openings"]:
        k = o["kind"]
        if k == "window":
            window_details(part, b, o, rng)
        elif k == "door":
            door_details(part, b, o, rng)
        elif k == "shop":
            shop_details(part, b, o, rng)
        elif k == "garage":
            garage_details(part, b, o, rng)
        elif k == "atelier":
            atelier_details(part, b, o, rng)
        elif k == "muree" and o.get("arch"):
            arch_parts(part, b, o, "Enduit_Rapiece")
        elif k == "muree":
            side_box(part, b, o["side"], o["u0"] - 0.08, o["u1"] + 0.08, o["z1"], o["z1"] + 0.2, -0.0, 0.015, "Pierre_Apparente")
    # Balcons filants 1900 (étage noble) sur consoles, quelques pots
    for side, u0, u1, fz in b.get("balcons", []):
        side_box(part, b, side, u0, u1, fz - 0.14, fz + 0.03, 0.0, 0.72, "Pierre")
        n = max(2, int((u1 - u0) / 1.2))
        for i in range(n + 1):
            uu = u0 + 0.12 + (u1 - u0 - 0.36) * i / n
            side_box(part, b, side, uu, uu + 0.12, fz - 0.48, fz - 0.14, 0.0, 0.5, "Pierre")
        railing(part, b, side, u0 + 0.03, u1 - 0.03, fz + 0.03, 0.66)
        for (ua, ub) in ((u0 + 0.03, u0 + 0.06), (u1 - 0.06, u1 - 0.03)):
            side_box(part, b, side, ua, ub, fz + 0.03, fz + 0.98, 0.0, 0.69, "Fer_Forge")
        for _ in range(rng.randint(1, 3)):
            uu = rng.uniform(u0 + 0.3, u1 - 0.3)
            p = sp(b, side, uu, fz + 0.03, 0.45)
            part.cyl(p, p + Vector((0, 0, 0.28)), 0.13, "Pot", segs=8, r1=0.16)
            part.cyl(p + Vector((0, 0, 0.28)), p + Vector((0, 0, 0.62)), 0.22, "Plante", segs=7, r1=0.08)
    # Bandeaux 1900 entre les étages, soubassement
    if b["style"] == "1900":
        for side in b["main"]:
            L = side_len(b, side)
            for fz in floors_of(b)[1:]:
                side_box(part, b, side, -0.02, L + 0.02, fz - 0.24, fz - 0.08, 0.0, 0.05, "Pierre")
    if b["style"] == "1950":
        for side in SIDES:
            L = side_len(b, side)
            for fz in floors_of(b)[1:]:
                side_box(part, b, side, -0.02, L + 0.02, fz - 0.05, fz + 0.12, 0.0, 0.03, "Encadrement")
    facade_aging(part, b, rng)
    return part.finish()


# --------------------------------------------------------------------------------------------------------------
# Toits
# --------------------------------------------------------------------------------------------------------------
def eave_trim(part, b, rng, wall_pt, out_dir, along, L, eave, under_z, style):
    """Génoise (rangs de tuiles en encorbellement) ou chevrons de bois sous l'égout"""
    def abox(p, q, mat):
        part.box((min(p.x, q.x), min(p.y, q.y), min(p.z, q.z)), (max(p.x, q.x), max(p.y, q.y), max(p.z, q.z)), mat)
    if style == "chevrons":
        u = 0.15
        while u < L - 0.1:
            p = wall_pt + along * u
            abox(p + along * -0.045 + Vector((0, 0, eave - 0.14)), p + along * 0.045 + out_dir * 0.42 + Vector((0, 0, eave + 0.02)), "Bois_Sombre")
            u += 0.55
        abox(wall_pt + along * -0.05 + out_dir * 0.42 + Vector((0, 0, under_z - 0.1)),
             wall_pt + along * (L + 0.05) + out_dir * 0.45 + Vector((0, 0, under_z + 0.04)), "Bois_Sombre")
    else:
        rows = 3 if style == "genoise3" else 2
        for k in range(rows):
            out = 0.1 * (k + 1)
            z0, z1 = eave - 0.13 * (rows - k), eave - 0.13 * (rows - k - 1) - 0.01
            abox(wall_pt + along * -0.02 + Vector((0, 0, z0)), wall_pt + along * (L + 0.02) + out_dir * out + Vector((0, 0, z1)), "Genoise")


def tile_patches(part, rng, surface, n, mat_choices):
    """Tuiles rapiécées : petits carrés posés sur le pan (surface(s, t) -> point du dessus du toit, s et t dans [0, 1])"""
    for _ in range(n):
        s, t = rng.uniform(0.1, 0.8), rng.uniform(0.05, 0.85)
        ds, dt = rng.uniform(0.06, 0.15), rng.uniform(0.04, 0.12)
        pts = [surface(s, t), surface(s + ds, t), surface(s + ds, t + dt), surface(s, t + dt)]
        part.prism([p + Vector((0, 0, 0.075)) for p in pts], (0, 0, -0.03), rng.choice(mat_choices))


def build_gable_roof(b, coll):
    """Deux pans (faîtage selon Y), tuiles canal, faîtière, génoise ou chevrons, gouttières pendantes"""
    part = Part(f"{b['name']}_Toit", coll)
    rng = random.Random(b["name"] + "/toit")
    x0, x1, y0, y1, eave, ridge = b["x0"], b["x1"], b["y0"], b["y1"], b["eave"], b["roof"][1]
    tile = b.get("tuile", "Tuile")
    ov, ovg, t = (0.45 if b.get("eaves") == "chevrons" else 0.35), 0.25, 0.16
    xc = (x0 + x1) / 2
    s = (ridge - eave) / (xc - x0)
    lift = t * math.sqrt(1 + s * s)

    def zu(x):
        return eave + s * (xc - abs(x - xc) - x0)

    ya, yb = y0 - ovg, y1 + ovg
    for sign in (-1, 1):
        xe = xc + sign * (xc - x0 + ov)
        bottom = [Vector((xe, ya, zu(xe))), Vector((xc, ya, ridge)), Vector((xc, yb, ridge)), Vector((xe, yb, zu(xe)))]
        top = [p + Vector((0, 0, lift)) for p in bottom]
        vb, vt = [part.v(p) for p in bottom], [part.v(p) for p in top]
        part.face(vt, tile)
        part.face(list(reversed(vb)), "Genoise")
        for i in range(4):
            j = (i + 1) % 4
            part.face([vb[i], vb[j], vt[j], vt[i]], tile)
        n = int((yb - ya) / 0.24)
        for k in range(n):
            yy = ya + (k + 0.5) * (yb - ya) / n
            xa = xc + sign * 0.08
            za = zu(xa) + lift - 0.005
            part.prism([(xa, yy - 0.08, za), (xa, yy + 0.08, za), (xa, yy, za + 0.065)], (xe - xa, 0, zu(xe) - zu(xa)), tile)
        xw = x0 if sign < 0 else x1
        eave_trim(part, b, rng, Vector((xw, y0, 0)), Vector((sign, 0, 0)), Vector((0, 1, 0)), y1 - y0, eave, zu(xe),
                  b.get("eaves", "genoise3"))
        # Gouttière en zinc (absente sur les maisons anciennes : l'eau tombe de la génoise)
        if b["style"] != "vieux":
            part.cyl((xe - sign * 0.06, ya, zu(xe) - 0.05), (xe - sign * 0.06, yb, zu(xe) - 0.05), 0.065, "Zinc", segs=6)
        surf = (lambda sg, xe_: (lambda s_, t_: Vector((xc + (xe_ - xc) * s_, ya + (yb - ya) * t_, zu(xc + (xe_ - xc) * s_) + lift))))(sign, xe)
        tile_patches(part, rng, surf, rng.randint(3, 7), ("Tuile_Vieille", "Tuile_Delavee"))
    part.cyl((xc, ya - 0.02, ridge + lift + 0.02), (xc, yb + 0.02, ridge + lift + 0.02), 0.13, tile, segs=8)
    if b.get("chimney"):
        cx, cy = b["chimney"]
        zb = zu(cx)
        part.box((cx - 0.33, cy - 0.42, zb), (cx + 0.33, cy + 0.42, ridge + 0.9), b["facade"])
        part.box((cx - 0.4, cy - 0.5, ridge + 0.9), (cx + 0.4, cy + 0.5, ridge + 0.98), "Pierre")
        for dy in (-0.2, 0.2):  # deux tuiles posées en chapeau
            part.box((cx - 0.3, cy + dy - 0.09, ridge + 0.98), (cx + 0.3, cy + dy + 0.09, ridge + 1.15), tile)
    return part.finish()


def build_shed_roof(b, coll):
    """Toit à un pan (appentis), bas côté `low`, monte de `rise` ; remplit les pignons et le haut du mur arrière"""
    part = Part(f"{b['name']}_Toit", coll)
    rng = random.Random(b["name"] + "/toit")
    _, low, rise = b["roof"]
    tile = b.get("tuile", "Tuile")
    o, t, n, L = side_frame(b, low)
    D = (b["y1"] - b["y0"]) if low in ("-y", "+y") else (b["x1"] - b["x0"])
    inward = -n
    e = b["eave"]
    s = rise / D
    ov, ovs, th = (0.45 if b.get("eaves") == "chevrons" else 0.38), 0.18, 0.16
    lift = th * math.sqrt(1 + s * s)

    def P(u, v, dz=0.0):
        return o + t * u + inward * v + Vector((0, 0, e + s * v + dz))

    bot = [P(-ovs, -ov), P(L + ovs, -ov), P(L + ovs, D + 0.12), P(-ovs, D + 0.12)]
    part.prism(bot, (0, 0, lift), tile)
    n_r = int((L + 2 * ovs) / 0.24)
    for k in range(n_r):
        u = -ovs + (k + 0.5) * (L + 2 * ovs) / n_r
        part.prism([P(u - 0.08, -ov, lift - 0.005), P(u + 0.08, -ov, lift - 0.005), P(u, -ov, lift + 0.06)],
                   P(u, D, 0) - P(u, -ov, 0), tile)
    # Pignons latéraux et haut du mur arrière, à l'enduit de la façade
    wall = 0.25
    for u, du in ((0.0, wall), (L, -wall)):
        part.prism([P(u, 0, -s * 0) - Vector((0, 0, 0)), P(u, D, 0), P(u, D, 0) - Vector((0, 0, rise))], t * du, b["facade"])
    hb = [o + t * 0 + inward * D + Vector((0, 0, e)), o + t * L + inward * D + Vector((0, 0, e)),
          o + t * L + inward * D + Vector((0, 0, e + rise)), o + t * 0 + inward * D + Vector((0, 0, e + rise))]
    part.prism(hb, inward * -wall, b["facade"])
    eave_trim(part, b, rng, o, n, t, L, e, e - s * ov, b.get("eaves", "genoise2"))
    if b["style"] != "vieux":
        g = P(0, -ov + 0.06, -0.05)
        part.cyl(g - t * ovs, g + t * (L + ovs), 0.065, "Zinc", segs=6)
    tile_patches(part, rng, lambda s_, t_: P(-ovs + (L + 2 * ovs) * t_, -ov + (D + ov) * s_, lift), rng.randint(2, 6),
                 ("Tuile_Vieille", "Tuile_Delavee"))
    return part.finish()


# --------------------------------------------------------------------------------------------------------------
# Les bâtiments (emprises et hauteurs du brouillon ; +X = gauche de l'écran, -Y = haut de l'écran)
#   main : façades sur rue ou sur le terrain (les autres sont presque aveugles, souvent cachées par les voisins)
# --------------------------------------------------------------------------------------------------------------
BUILDINGS = []


def bldg(name, x0, x1, y0, y1, eave, style, facade, main, roof, ground=(), **kw):
    b = dict(name=name, x0=x0, x1=x1, y0=y0, y1=y1, eave=eave, style=style, facade=facade, main=main, roof=roof,
             openings=[dict(g) for g in ground], **kw)
    if style == "1900":
        b.setdefault("plinth", 0.6)
        b.setdefault("plinth_mat", "Soubassement")
        b.setdefault("eaves", "genoise3")
    elif style == "1950":
        b.setdefault("plinth", 0.8)
    else:
        b.setdefault("eaves", random.Random(name).choice(("genoise2", "chevrons")))
    b.setdefault("tuile", random.Random(name + "t").choice(("Tuile", "Tuile_Vieille", "Tuile_Delavee")))
    BUILDINGS.append(b)
    return b


W, D_, S, G, M, A = "window", "door", "shop", "garage", "muree", "atelier"

# Côté caméra (bas de l'écran)
bldg("Maison_BasGauche", 9.61, 21.16, 4.77, 16.32, 5.82, "1900", "Enduit_Creme", ["-x"], ("gable", 7.05),
     ground=[op(W, "-x", 1.4, 2.3, 0.9, 2.45, grille=True), op(W, "-x", 3.0, 3.9, 0.9, 2.45, grille=True),
             op(D_, "-x", 5.0, 6.2, 0.0, 2.75), op(G, "-x", 7.6, 10.2, 0.0, 2.55)],
     shutter="Volet_Bleu_Passe", chimney=(18.4, 13.5), balcon=False)
bldg("Maison_BasDroite", -21.04, -9.86, 5.31, 16.86, 5.82, "vieux", "Enduit_Sable", ["+x"], ("gable", 6.9),
     ground=[op(W, "+x", 1.5, 2.2, 1.0, 1.85, grille=True), op(D_, "+x", 3.8, 4.95, 0.0, 2.6, arch=True),
             op(M, "+x", 7.0, 8.5, 0.0, 2.3), op(W, "+x", 9.6, 10.25, 1.05, 1.85, grille=True)],
     chimney=(-18.2, 8.2))
# Rue du haut (chantier)
bldg("Maison_HautGauche", 8.45, 19.63, -23.38, -11.84, 5.82, "vieux", "Crepi_Ocre", ["-x", "-y"], ("gable", 6.9),
     ground=[op(W, "-x", 1.8, 2.5, 1.0, 1.85, grille=True), op(D_, "-x", 4.9, 6.05, 0.0, 2.6, arch=True),
             op(W, "-x", 7.8, 8.5, 1.0, 1.85, grille=True), op(M, "-x", 9.5, 10.6, 0.0, 2.2),
             op(G, "-y", 1.4, 3.9, 0.0, 2.5), op(W, "-y", 6.4, 7.1, 1.0, 1.85, grille=True)],
     chimney=(16.5, -20.5))
bldg("Immeuble_Gauche", 16.60, 27.78, -13.43, -1.88, 10.18, "1900", "Enduit_Rose_Passe", ["-x"], ("gable", 12.2),
     ground=[op(W, "-x", 1.3, 2.2, 0.9, 2.7, grille=True), op(W, "-x", 3.0, 3.9, 0.9, 2.7, grille=True),
             op(D_, "-x", 5.15, 6.4, 0.0, 3.0), op(W, "-x", 7.6, 8.5, 0.9, 2.7, grille=True),
             op(W, "-x", 9.3, 10.2, 0.9, 2.7, grille=True)],
     shutter="Volet_Vert_Passe", chimney=(25.0, -4.5))
bldg("Bar_Droite", -11.99, -7.66, -13.32, -6.12, 3.72, "vieux", "Enduit_Sable", ["+x"], ("gable", 4.4),
     ground=[op(S, "+x", 0.8, 2.6, 0.0, 2.35), op(D_, "+x", 3.15, 4.05, 0.0, 2.3), op(W, "+x", 5.6, 6.5, 1.0, 2.0, grille=True)],
     eaves="genoise2")
bldg("Boutique_ButDroite", -11.99, -8.70, -5.99, -2.70, 3.64, "vieux", "Enduit_Gris", ["+x"], ("shed", "+x", 0.8),
     ground=[op(S, "+x", 0.4, 2.9, 0.0, 2.68)], cote_terrain=True)
bldg("Atelier_Droite", -16.92, -12.12, -13.71, -5.74, 3.93, "vieux", "Crepi_Ocre", ["-x"], ("shed", "-x", 0.9),
     ground=[op(G, "-x", 2.0, 5.0, 0.0, 2.6), op(W, "-x", 6.0, 6.7, 1.1, 1.9, grille=True)])
bldg("Entrepot_Droite", -18.10, -12.05, -6.84, -0.80, 5.19, "1900", "Enduit_Gris", ["-x"], ("shed", "-x", 0.9),
     ground=[op(G, "-x", 1.0, 3.6, 0.0, 2.8), op(D_, "-x", 4.3, 5.2, 0.0, 2.3, imposte=False)],
     openings_extra=[op(A, "-x", 0.8, 5.2, 3.0, 4.6)], atelier=True)
# Derrière les buts : ateliers à verrière (le brouillon avait une grande fenêtre côté terrain)
bldg("Bat_ButDroite", -19.08, -10.36, -1.39, 4.65, 5.19, "1900", "Enduit_Rose_Passe", ["+x"], ("shed", "+x", 1.0),
     ground=[op(A, "+x", 0.81, 5.32, 2.4, 4.15)], atelier=True)   # pas de porte côté cage (conteneur de chantier)
bldg("Bat_ButGauche", 10.36, 26.15, -1.39, 4.65, 5.19, "1900", "Enduit_Creme", ["-x", "-y"], ("shed", "-x", 1.0),
     ground=[op(A, "-x", 0.58, 5.47, 2.4, 4.17),
             op(D_, "-y", 3.0, 3.95, 0.0, 2.4, imposte=False), op(W, "-y", 5.0, 5.8, 0.9, 2.2, grille=True)],
     atelier=True, shutter="Volet_Vert_Passe")
# Tour années 50
bldg("Tour_Droite", -17.82, -7.02, -24.48, -13.68, 22.27, "1950", "Beton_1950", ["+x", "-y", "+y", "-x"], ("flat",),
     ground=[op(S, "+x", 0.8, 3.8, 0.0, 2.7), op(D_, "+x", 4.6, 6.0, 0.0, 2.6, door_mat="Porte_Metal"),
             op(S, "+x", 7.3, 10.2, 0.0, 2.7), op(S, "-y", 1.0, 4.5, 0.0, 2.7), op(G, "-y", 6.0, 9.0, 0.0, 2.5)],
     visible=("+y",))
# Rangée du fond, de l'autre côté de la rue transversale (tuiles, pente vers la rue)
for i, (x0, x1, y0, y1, h, st, fac) in enumerate(((-6.21, 6.21, -57.52, -45.1, 6.21, "vieux", "Crepi_Ocre"),
                                                  (-19.51, -7.1, -57.52, -45.1, 9.12, "1900", "Enduit_Creme"),
                                                  (-35.74, -20.88, -58.74, -43.88, 10.34, "1900", "Enduit_Rose_Passe"),
                                                  (6.72, 21.58, -58.74, -43.88, 10.34, "vieux", "Enduit_Sable"),
                                                  (22.95, 35.36, -57.52, -45.1, 9.12, "1900", "Enduit_Gris"))):
    L = x1 - x0
    ground = [op(S, "+y", 0.8, L / 2 - 1.0, 0.0, 2.6), op(D_, "+y", L / 2 + 0.2, L / 2 + 1.35, 0.0, 2.6, arch=(st == "vieux")),
              op(G if st == "vieux" else S, "+y", L / 2 + 2.2, L - 0.8, 0.0, 2.5)]
    bldg(f"Fond_{i + 1}", x0, x1, y0, y1, h, st, fac, ["+y"], ("shed", "+y", 1.2), ground=ground,
         shutter=random.Random(i).choice(("Volet_Gris_Passe", "Volet_Vert_Passe", "Volet_Bleu_Passe")))

for b in BUILDINGS:
    b["openings"] += b.pop("openings_extra", [])
    rng = random.Random(b["name"])
    {"vieux": gen_vieux, "1900": gen_1900, "1950": gen_1950}[b["style"]](b, rng)
B = {b["name"]: b for b in BUILDINGS}

c_bat = ensure_collection("Batiments", work)
for b in BUILDINGS:
    coll = ensure_collection(b["name"], c_bat)
    build_body(b, coll)
    build_details(b, coll)
    if b["roof"][0] == "gable":
        build_gable_roof(b, coll)
    elif b["roof"][0] == "shed":
        build_shed_roof(b, coll)

# Toit-terrasse de la tour : acrotère, édicule d'ascenseur, ventilations
tour = B["Tour_Droite"]
part = Part("Tour_Droite_Toit", ensure_collection("Tour_Droite", c_bat))
e = tour["eave"]
for mn, mx in (((-17.82, -24.48, e), (-7.02, -24.28, e + 0.6)), ((-17.82, -13.88, e), (-7.02, -13.68, e + 0.6)),
               ((-17.82, -24.28, e), (-17.62, -13.88, e + 0.6)), ((-7.22, -24.28, e), (-7.02, -13.88, e + 0.6))):
    part.box(mn, mx, "Beton_1950", bottom=False)
part.box((-17.9, -24.56, e + 0.6), (-6.94, -13.6, e + 0.66), "Encadrement")
part.box((-17.62, -24.28, e + 0.6), (-7.22, -13.88, e + 0.61), "Encadrement")  # recouvre la couvertine intérieure
part.box((-15.2, -22.2, e), (-11.6, -18.4, e + 2.6), "Beton_1950")
part.box((-15.3, -22.3, e + 2.6), (-11.5, -18.3, e + 2.7), "Encadrement")
part.box((-12.9, -18.42, e), (-12.1, -18.38, e + 2.1), "Porte_Metal")
for cx, cy in ((-9.0, -16.0), (-16.5, -15.2), (-9.4, -22.6)):
    part.cyl((cx, cy, e), (cx, cy, e + 0.8), 0.1, "Zinc", segs=8)
    part.cyl((cx, cy, e + 0.8), (cx, cy, e + 0.95), 0.18, "Zinc", segs=8, r1=0.04)
part.finish()

# --------------------------------------------------------------------------------------------------------------
# Vieux tuyaux : descentes en zinc avec colliers et dauphin en fonte, chutes en fonte, gaz jaune
# --------------------------------------------------------------------------------------------------------------
c_tu = ensure_collection("Tuyaux_Cables", work)
tu = Part("Tuyaux", c_tu)


def downpipe(b, side, u, ztop, mat="Zinc"):
    d = 0.1
    p_d = sp(b, side, u, 1.0, d)
    tu.cyl(sp(b, side, u, 0.95, d), sp(b, side, u, ztop - 0.35, d), 0.048, mat, segs=8)
    z = 1.6
    while z < ztop - 0.5:
        tu.cyl(sp(b, side, u, z, d), sp(b, side, u, z + 0.05, d), 0.062, mat, segs=8)
        side_box(tu, b, side, u - 0.012, u + 0.012, z, z + 0.05, 0.0, d, "Metal")
        z += 1.5
    # Dauphin en fonte, le pied coudé vers la rue
    _, _, n, _ = side_frame(b, side)
    foot = sp(b, side, u, 0.12, d + 0.14)
    tu.tube([sp(b, side, u, 1.05, d), sp(b, side, u, 0.4, d), sp(b, side, u, 0.22, d + 0.05), foot], 0.06, "Fonte", segs=8)
    tu.cyl(sp(b, side, u, 0.92, d), sp(b, side, u, 1.0, d), 0.072, "Fonte", segs=8)
    # Cuvette et col de cygne vers l'égout
    tu.cyl(sp(b, side, u, ztop - 0.35, d), sp(b, side, u, ztop - 0.1, d), 0.05, mat, segs=8, r1=0.11)


def chute_fonte(b, side, u, ztop):
    tu.cyl(sp(b, side, u, -0.1, 0.09), sp(b, side, u, ztop, 0.09), 0.065, "Fonte", segs=8)
    z = 0.5
    while z < ztop - 0.2:
        tu.cyl(sp(b, side, u, z, 0.09), sp(b, side, u, z + 0.1, 0.09), 0.08, "Fonte", segs=8)
        z += 1.2
    # Branchement d'une fenêtre (évacuation ajoutée après coup)
    tu.tube([sp(b, side, u, ztop - 0.6, 0.09), sp(b, side, u + 0.35, ztop - 0.45, 0.09), sp(b, side, u + 0.6, ztop - 0.45, 0.01)], 0.035, "PVC", segs=6)


def gas(b, side, u0, u1, z=0.4):
    tu.tube([sp(b, side, u0, -0.05, 0.06), sp(b, side, u0, z, 0.06), sp(b, side, u1, z, 0.06), sp(b, side, u1, z + 0.35, 0.06)],
            0.028, "Gaz_Jaune", segs=6)
    side_box(tu, b, side, u1 - 0.25, u1 + 0.25, z + 0.35, z + 0.95, 0.0, 0.22, "Coffret")
    side_box(tu, b, side, u1 - 0.18, u1 + 0.18, z + 0.85, z + 0.88, 0.22, 0.225, "Gaz_Jaune")
    u = u0 + 0.6
    while u < u1 - 0.3:
        side_box(tu, b, side, u - 0.015, u + 0.015, z - 0.04, z + 0.04, 0.0, 0.09, "Metal")
        u += 0.8


for b in BUILDINGS:
    roof = b["roof"]
    if roof[0] == "gable":
        for side in ("-x", "+x"):
            if side in b["main"] or b["style"] == "1900":
                L = side_len(b, side)
                downpipe(b, side, 0.3, b["eave"], "Zinc" if b["style"] == "1900" else "PVC")
                if L > 9 and b["style"] == "1900":
                    downpipe(b, side, L - 0.3, b["eave"])
    elif roof[0] == "shed" and roof[1] in b["main"] and not b.get("cote_terrain"):
        downpipe(b, roof[1], side_len(b, roof[1]) - 0.3, b["eave"], "Zinc" if b["style"] == "1900" else "PVC")
downpipe(tour, "+x", 10.5, tour["eave"] + 0.3, "Zinc")
chute_fonte(B["Maison_HautGauche"], "-y", 9.2, 5.0)
chute_fonte(B["Bat_ButGauche"], "-y", 6.4, 4.6)
chute_fonte(B["Immeuble_Gauche"], "-x", 2.6, 9.4)
gas(B["Maison_BasGauche"], "-x", 0.6, 4.4)
gas(B["Maison_BasDroite"], "+x", 11.0, 5.4)
gas(B["Tour_Droite"], "+x", 0.4, 4.25)
gas(B["Bar_Droite"], "+x", 6.9, 4.5)
tu.finish()

# --------------------------------------------------------------------------------------------------------------
# Câbles : faisceaux agrafés le long des façades (avec une boucle de surplus) et quelques fils nus qui traversent
# --------------------------------------------------------------------------------------------------------------
cab = Part("Cables", c_tu)
R = 0.011


def facade_cables(b, side, z, u0, u1, rng, n=2, drop=None, coil=True):
    clips = []
    u = u0
    while u < u1:
        clips.append(u)
        u += rng.uniform(0.45, 0.7)
    clips.append(u1)
    for k in range(n):
        zz, dd = z - 0.045 * k, 0.035 + 0.012 * k
        pts = []
        for a, c in zip(clips, clips[1:]):
            for i in range(4):
                f = i / 4
                pts.append(sp(b, side, a + (c - a) * f, zz - 0.007 * 4 * f * (1 - f) * (1 + k), dd))
        pts.append(sp(b, side, clips[-1], zz, dd))
        cab.tube(pts, R, "Fil", segs=4)
    for c in clips:
        side_box(cab, b, side, c - 0.012, c + 0.012, z - 0.045 * n, z + 0.03, 0.0, 0.06, "Metal")
    if coil:  # boucle de surplus pendue au faisceau
        uc = rng.uniform(u0 + 0.5, u1 - 0.5)
        ring = [sp(b, side, uc + 0.16 * math.sin(2 * math.pi * i / 12), z - 0.2 + 0.18 * math.cos(2 * math.pi * i / 12), 0.07) for i in range(13)]
        cab.tube(ring, R * 1.2, "Fil", segs=4)
    if drop is not None:  # descente vers un coffret
        ud, zb = drop
        cab.tube([sp(b, side, ud, z, 0.04), sp(b, side, ud, zb + 0.5, 0.04)], R, "Fil", segs=4)
        side_box(cab, b, side, ud - 0.18, ud + 0.18, zb, zb + 0.5, 0.0, 0.16, "Coffret")


rngc = random.Random("cables")
facade_cables(B["Maison_HautGauche"], "-x", 3.05, 0.15, 11.4, rngc, drop=(3.5, 1.4))
facade_cables(B["Maison_HautGauche"], "-y", 3.0, 0.15, 11.0, rngc, n=1)
facade_cables(B["Bar_Droite"], "+x", 2.95, 0.1, 7.1, rngc, n=3, drop=(0.35, 1.3))
facade_cables(B["Tour_Droite"], "+x", 3.25, 0.1, 10.7, rngc, drop=(10.2, 1.2))
facade_cables(B["Tour_Droite"], "-y", 3.25, 0.1, 10.7, rngc, n=1, coil=False)
facade_cables(B["Boutique_ButDroite"], "+x", 3.1, 0.1, 4.25, rngc, n=2)
facade_cables(B["Maison_BasGauche"], "-x", 2.98, 0.2, 11.4, rngc, drop=(10.5, 1.3))
facade_cables(B["Maison_BasDroite"], "+x", 3.05, 0.2, 11.4, rngc, n=3)
facade_cables(B["Immeuble_Gauche"], "-x", 3.15, 0.2, 11.4, rngc, n=1)
for b in BUILDINGS:
    if b["name"].startswith("Fond_"):
        facade_cables(b, "+y", 3.0, 0.2, side_len(b, "+y") - 0.2, rngc, n=2)

# Fils nus en travers (téléphone, internet) : peu, fins, bien pendus
for p0, p1, sag in (((8.45 + 0.04, -15.4, 5.2), (-7.02 - 0.04, -16.2, 6.4), 0.55),
                    ((8.45 + 0.04, -21.2, 4.7), (-7.02 - 0.04, -20.6, 3.4), 0.4),
                    ((9.61 + 0.04, 13.6, 5.3), (-9.86 - 0.04, 12.6, 5.0), 0.75)):
    cab.tube(catenary(p0, p1, sag, n=18), 0.008, "Fil", segs=4)
cab.finish()

# --------------------------------------------------------------------------------------------------------------
# Signalisation : enseigne BAR, plaques, panneaux fixés aux murs
# --------------------------------------------------------------------------------------------------------------
c_sig = ensure_collection("Signalisation", work)
enseigne = Part("Enseigne_BAR", c_sig)
ex, ey, ez = -7.66, -8.1, 2.75
enseigne.box((ex, ey - 0.03, ez + 0.35), (ex + 0.25, ey + 0.03, ez + 0.42), "Metal")
enseigne.box((ex + 0.2, ey - 0.06, ez - 0.35), (ex + 1.05, ey + 0.06, ez + 0.7), "Panneau_Blanc")
enseigne.finish()


def text_mesh(body, size, loc, rot, coll, mat, name):
    curve = bpy.data.curves.new(name, "FONT")
    curve.body = body
    curve.size = size
    curve.extrude = 0.015
    curve.align_x = "CENTER"
    curve.align_y = "CENTER"
    tmp = bpy.data.objects.new(name + "_tmp", curve)
    scene.collection.objects.link(tmp)
    tmp.location, tmp.rotation_euler = loc, rot
    bpy.context.view_layer.update()
    mesh = bpy.data.meshes.new_from_object(tmp.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    obj = bpy.data.objects.new(name, mesh)
    obj.matrix_world = tmp.matrix_world
    mesh.materials.clear()
    mesh.materials.append(material(mat))
    coll.objects.link(obj)
    bpy.data.objects.remove(tmp, do_unlink=True)
    bpy.data.curves.remove(curve)
    return obj


for sgn, name in ((-1, "Lettres_BAR_A"), (1, "Lettres_BAR_B")):
    text_mesh("BAR", 0.62, (ex + 0.625, ey + sgn * 0.075, ez + 0.17), (math.radians(90), 0, 0 if sgn < 0 else math.pi), c_sig, "Panneau_Bleu", name)

pan = Part("Panneaux", c_sig)


def plaque(b, side, u, z, w=0.8):
    side_box(pan, b, side, u - w / 2, u + w / 2, z, z + 0.25, 0.0, 0.02, "Panneau_Bleu")
    side_box(pan, b, side, u - w / 2 + 0.03, u + w / 2 - 0.03, z + 0.03, z + 0.22, 0.02, 0.024, "Panneau_Blanc")
    side_box(pan, b, side, u - w / 2 + 0.06, u + w / 2 - 0.06, z + 0.06, z + 0.19, 0.024, 0.028, "Panneau_Bleu")


plaque(B["Maison_HautGauche"], "-x", 11.0, 2.9)
plaque(B["Tour_Droite"], "-y", 10.0, 2.75)
plaque(B["Maison_BasGauche"], "-x", 11.0, 2.3)
for b in BUILDINGS:  # numéros émaillés à côté des portes
    for o in b["openings"]:
        if o["kind"] == "door" and o["side"] in b["main"]:
            side_box(pan, b, o["side"], o["u1"] + 0.22, o["u1"] + 0.4, o["z1"] - 0.25, o["z1"] - 0.08, 0.0, 0.015, "Panneau_Bleu")
            side_box(pan, b, o["side"], o["u1"] + 0.24, o["u1"] + 0.38, o["z1"] - 0.23, o["z1"] - 0.1, 0.015, 0.018, "Panneau_Blanc")
# « Impasse » et sens interdit à l'entrée de la rue, vissés au mur
t_b = B["Tour_Droite"]
side_box(pan, t_b, "+x", 0.35, 0.95, 3.8, 4.4, 0.03, 0.06, "Panneau_Bleu")
side_box(pan, t_b, "+x", 0.58, 0.72, 3.85, 4.2, 0.06, 0.065, "Panneau_Blanc")
side_box(pan, t_b, "+x", 0.47, 0.83, 4.2, 4.32, 0.06, 0.065, "Panneau_Rouge")
m_b = B["Maison_HautGauche"]
p = sp(m_b, "-x", 9.0, 2.6, 0.03)
pan.cyl(p, p + Vector((-0.03, 0, 0)), 0.32, "Panneau_Rouge", segs=20)
side_box(pan, m_b, "-x", 8.78, 9.22, 2.55, 2.65, 0.06, 0.065, "Panneau_Blanc")
pan.finish()

def place(b, side, u, z0, z1, w):
    """Abscisse libre la plus proche de u pour un objet de largeur w entre z0 et z1"""
    L = side_len(b, side)
    for k in range(40):
        for uu in (u + 0.15 * k, u - 0.15 * k):
            if w / 2 + 0.1 < uu < L - w / 2 - 0.1 and free(b["openings"], side, uu - w / 2, uu + w / 2, z0, z1, 0.15):
                return uu
    return u


# --------------------------------------------------------------------------------------------------------------
# Antennes râteau, une parabole, deux clims : rares et vieilles
# --------------------------------------------------------------------------------------------------------------
eq = Part("Antennes_Clims", c_tu)


def antenna(x, y, z0, h=2.0, lean=(0.08, 0.05)):
    top = Vector((x + lean[0], y + lean[1], z0 + h))
    eq.cyl((x, y, z0), top, 0.022, "Antenne", segs=6)
    for k, dz in enumerate((-0.12, -0.5)):
        c = Vector((x, y, z0)).lerp(top, (h + dz) / h)
        L = 1.1 - 0.3 * k
        eq.cyl(c - Vector((L / 2, 0, 0)), c + Vector((L / 2, 0, 0)), 0.01, "Antenne", segs=4)
        for i in range(6):
            xx = c.x - L / 2 + L * i / 5
            eq.cyl((xx, c.y - 0.22 + 0.025 * i, c.z - 0.02 * i), (xx, c.y + 0.22 - 0.025 * i, c.z - 0.02 * i), 0.007, "Antenne", segs=4)
    eq.tube([top - (top - Vector((x, y, z0))) * 0.2, Vector((x + 0.6, y + 0.3, z0 - 0.4)), Vector((x + 1.2, y + 0.5, z0 - 1.2))], 0.008, "Fil", segs=4)


def clim(b, side, u, z):
    u = place(b, side, u, z - 0.15, z + 0.6, 1.0)
    side_box(eq, b, side, u - 0.42, u + 0.42, z, z + 0.58, 0.05, 0.36, "Clim")
    p = sp(b, side, u, z + 0.29, 0.37)
    _, _, n, _ = side_frame(b, side)
    eq.cyl(p, p + n * 0.01, 0.2, "Metal", segs=12)
    for du in (-0.4, 0.36):
        side_box(eq, b, side, u + du, u + du + 0.04, z - 0.12, z, 0.0, 0.38, "Metal")
    eq.tube([sp(b, side, u + 0.42, z + 0.1, 0.2), sp(b, side, u + 0.6, z - 0.1, 0.05), sp(b, side, u + 0.6, z - 1.2, 0.05)], 0.012, "PVC", segs=4)


antenna(15.385, 9.5, 7.2)
antenna(-15.45, 13.2, 7.05, lean=(-0.15, 0.1))
antenna(14.04, -15.5, 7.05, lean=(0.2, -0.05))
antenna(22.19, -9.0, 12.4, h=2.4)
antenna(-13.4, -20.6, e + 2.7, h=2.6)
c = Vector((-8.2, -14.6, e + 0.9))
f = Vector((0.6, 1, 0.5)).normalized()
eq.cyl(c, c + f * 0.18, 0.4, "Parabole", segs=14, r1=0.06)
eq.cyl(c, Vector((-8.2, -14.6, e)), 0.03, "Metal", segs=6)
clim(B["Tour_Droite"], "+x", 2.3, 9.98)
clim(B["Immeuble_Gauche"], "-x", 8.65, 7.0)
eq.finish()

# --------------------------------------------------------------------------------------------------------------
# Sol : vieille rue de charrettes : dalles de béton, rigole centrale en pavés, rapiécée au vieux goudron
# --------------------------------------------------------------------------------------------------------------
c_sol = ensure_collection("Sol", work)
FX, FY = 7.65, 5.07          # demi-dimensions du sol de la référence (terrain)
X_MIN, X_MAX, Y_MIN, Y_MAX = -48.37, 48.37, -46.37, 23.37
RW, RD = 0.32, 0.05          # demi-largeur et profondeur de la rigole
RY = -32.0                   # axe de la rigole de la rue transversale

sol = Part("Rue", c_sol)
xs = [X_MIN, -FX, -RW, RW, FX, X_MAX]
ys = [Y_MIN, RY - RW, RY + RW, -FY, FY, Y_MAX]
grid = [[sol.v((x, y, 0.0), shared=True) for y in ys] for x in xs]
for i in range(5):
    for j in range(5):
        if j == 1 or (i == 2 and j >= 2):
            continue   # rigoles
        mat = "Beton_Terrain" if i in (1, 3) and j == 3 else "Beton_Rue"
        sol.face([grid[i][j], grid[i + 1][j], grid[i + 1][j + 1], grid[i][j + 1]], mat)
# Rigoles en V
for (x0, x1), (y0, y1), along_y in (((-RW, RW), (RY + RW, Y_MAX), True), ((X_MIN, X_MAX), (RY - RW, RY + RW), False)):
    if along_y:
        a, b_ = [sol.v((x0, y, 0.0), shared=True) for y in (y0, y1)], [sol.v((x1, y, 0.0), shared=True) for y in (y0, y1)]
        m = [sol.v((0.0, y, -RD), shared=True) for y in (y0, y1)]
    else:
        a, b_ = [sol.v((x, y0, 0.0), shared=True) for x in (x0, x1)], [sol.v((x, y1, 0.0), shared=True) for x in (x0, x1)]
        m = [sol.v((x, RY, -RD), shared=True) for x in (x0, x1)]
    sol.face([a[0], a[1], m[1], m[0]], "Joint")
    sol.face([m[0], m[1], b_[1], b_[0]], "Joint")
sol.face([sol.v((-RW, RY + RW, 0.0), shared=True), sol.v((0.0, RY + RW, -RD), shared=True), sol.v((RW, RY + RW, 0.0), shared=True)], "Joint")
sol.finish()

# Pavés de la rigole : deux rangs, posés sur les pentes du V
pav = Part("Rigole_Paves", c_sol)
rngp = random.Random("paves")


def paves_line(start, end, side_dir):
    """Rang de pavés de start à end (le long de la rigole), côté side_dir (vecteur unitaire vers le bord)"""
    start, end = Vector(start), Vector(end)
    L = (end - start).length
    t = (end - start).normalized()
    s = 0.0
    while s < L - 0.1:
        l = rngp.uniform(0.17, 0.25)
        if s + l > L:
            break
        mat = rngp.choice(("Pave", "Pave", "Pave_Clair", "Pave_Sombre"))
        lift = rngp.uniform(0.008, 0.02)
        pts = []
        for ds, dw in ((0.008, 0.015), (l - 0.008, 0.015), (l - 0.008, RW - 0.015), (0.008, RW - 0.015)):
            p = start + t * (s + ds) + side_dir * dw
            pts.append(Vector((p.x, p.y, -RD * (1 - dw / RW) + lift)))
        pav.prism(pts, (0, 0, -0.04), mat)
        s += l + rngp.uniform(0.012, 0.025)


for sd in (Vector((1, 0, 0)), Vector((-1, 0, 0))):
    paves_line((0, Y_MAX, 0), (0, RY + RW, 0), sd)
for sd in (Vector((0, 1, 0)), Vector((0, -1, 0))):
    paves_line((X_MIN, RY, 0), (X_MAX, RY, 0), sd)
pav.finish()

walk = Part("Trottoirs", c_sol)
H = 0.15
SIDEWALKS = []


def sidewalk(x0, x1, y0, y1, curb_sides):
    SIDEWALKS.append((x0, x1, y0, y1))
    walk.box((x0, y0, -0.05), (x1, y1, H), "Trottoir", bottom=False)
    cw = 0.2
    for s in curb_sides:
        if s == "-x":
            walk.box((x0 - 0.01, y0, -0.05), (x0 + cw, y1, H + 0.01), "Bordure", bottom=False)
        if s == "+x":
            walk.box((x1 - cw, y0, -0.05), (x1 + 0.01, y1, H + 0.01), "Bordure", bottom=False)
        if s == "-y":
            walk.box((x0, y0 - 0.01, -0.05), (x1, y0 + cw, H + 0.01), "Bordure", bottom=False)
        if s == "+y":
            walk.box((x0, y1 - cw, -0.05), (x1, y1 + 0.01, H + 0.01), "Bordure", bottom=False)


def ground_z(x, y):
    return H if any(x0 <= x <= x1 and y0 <= y <= y1 for x0, x1, y0, y1 in SIDEWALKS) else 0.0


sidewalk(8.75, 9.75, 6.07, Y_MAX, ["-x"])            # rue côté caméra (étroite, comme rue d'Alméras)
sidewalk(-9.95, -8.95, 6.07, Y_MAX, ["+x"])
sidewalk(6.8, 8.6, -23.37, -6.07, ["-x"])            # rue du haut : cour et échafaudage
sidewalk(-7.75, -6.15, -23.37, -6.07, ["+x"])        # rue du haut : bar et tour
sidewalk(X_MIN, -6.15, -25.6, -23.37, ["-y"])        # rue transversale
sidewalk(6.8, X_MAX, -25.6, -23.37, ["-y"])
sidewalk(X_MIN, X_MAX, Y_MIN, -38.37, ["+y"])
walk.finish()


def street_span(y):
    """Bords de la chaussée (hors trottoirs) de la rue en impasse à l'ordonnée y"""
    if y < -6.07:
        return -6.15, 6.8
    if y > 6.07:
        return -8.95, 8.75
    return -FX, FX


# Joints des dalles, fissures, taches, rustines de vieux goudron, plaques d'égout
marks = Part("Joints_Fissures_Goudron", c_sol)
rngs = random.Random("sol")
y = -24.6
while y < Y_MAX - 0.5:
    if abs(y) > FY + 0.3 or abs(y) < FY - 0.3:
        x0, x1 = street_span(y)
        for a, c in ((x0, -RW), (RW, x1)):
            marks.box((a, y - 0.012, 0.0), (c, y + 0.012, 0.002), "Joint", bottom=False)
    y += rngs.uniform(3.6, 4.4)
x = X_MIN + 2.0
while x < X_MAX - 1.0:
    for a, c in ((-38.37, RY - RW), (RY + RW, -25.6)):
        marks.box((x - 0.012, a, 0.0), (x + 0.012, c, 0.002), "Joint", bottom=False)
    x += rngs.uniform(3.6, 4.4)
for x in (-3.4, 3.4):  # joints longitudinaux de la rue en impasse
    marks.box((x - 0.012, -25.6, 0.0), (x + 0.012, Y_MAX, 0.002), "Joint", bottom=False)


def crack(x, y, n, rng):
    ang = rng.uniform(0, 2 * math.pi)
    p = Vector((x, y, 0.003))
    for _ in range(n):
        ang += rng.uniform(-0.7, 0.7)
        q = p + Vector((math.cos(ang), math.sin(ang), 0)) * rng.uniform(0.2, 0.5)
        w = rng.uniform(0.006, 0.014)
        nn = Vector((-(q - p).y, (q - p).x, 0)).normalized() * w
        marks.face([marks.v(p - nn), marks.v(q - nn), marks.v(q + nn), marks.v(p + nn)], "Fissure")
        if rng.random() < 0.25:
            crack(q.x, q.y, 2, rng)
        p = q


def blotch(cx, cy, rx, ry, mat, z, rng):
    k = rng.randint(8, 12)
    off = rng.uniform(0, 10)
    pts = []
    for i in range(k):
        a = 2 * math.pi * i / k
        f = 1 + 0.35 * noise.noise(Vector((math.cos(a) * 1.3 + off, math.sin(a) * 1.3, off)))
        pts.append((cx + rx * f * math.cos(a), cy + ry * f * math.sin(a), 0.0))
    marks.prism(pts, (0, 0, z), mat)


def on_street(x, y, margin):
    if abs(x) < RW + margin or abs(y - RY) < RW + margin:
        return False
    if y > -25.6 + margin:
        x0, x1 = street_span(y)
        return x0 + margin < x < x1 - margin
    return -38.37 + margin < y < -25.6 - margin


for _ in range(45):
    x, y = rngs.uniform(-9, 9), rngs.uniform(-38, 23)
    if on_street(x, y, 0.3) and x * x + y * y > 1.0:
        crack(x, y, rngs.randint(3, 7), rngs)
for _ in range(22):
    x, y = rngs.uniform(-30, 30), rngs.uniform(-37, -27)
    if on_street(x, y, 0.3):
        crack(x, y, rngs.randint(3, 7), rngs)
# Vieux goudron : rustines par-dessus le béton, tranchées rebouchées
for cx, cy, rx, ry, mat in ((-3.6, -10.0, 1.3, 0.8, "Goudron"), (3.9, -19.5, 0.9, 1.6, "Goudron_Vieux"),
                            (2.6, 10.5, 1.6, 0.9, "Goudron_Vieux"), (-5.2, 19.0, 1.1, 0.8, "Goudron"),
                            (-4.6, 2.9, 0.9, 0.6, "Goudron_Vieux"), (5.1, -3.2, 0.7, 0.5, "Goudron"),
                            (-30.0, -29.0, 2.2, 1.0, "Goudron"), (26.0, -35.0, 1.6, 1.2, "Goudron_Vieux"),
                            (-12.0, -35.5, 1.2, 0.9, "Goudron"), (12.5, -28.6, 2.6, 1.1, "Goudron_Vieux"),
                            (-2.8, -21.8, 1.0, 0.7, "Goudron_Vieux"), (4.6, 17.0, 1.2, 1.4, "Goudron")):
    blotch(cx, cy, rx, ry, mat, rngs.uniform(0.008, 0.014), rngs)
marks.box((RW + 0.05, -16.6, 0.0), (6.8, -15.9, 0.012), "Goudron")                 # tranchée en travers
marks.box((-6.15, -16.45, 0.0), (-RW - 0.05, -15.95, 0.012), "Goudron_Vieux")
marks.box((2.0, 6.3, 0.0), (2.7, Y_MAX, 0.012), "Goudron")                           # tranchée le long de la rue
marks.box((-48.0, -30.9, 0.0), (-6.4, -30.3, 0.012), "Goudron_Vieux")
for cx, cy, rx, ry in ((7.0, 9.0, 0.6, 0.4), (-6.5, 7.8, 0.5, 0.6), (-4.0, -14.2, 0.7, 0.4), (5.5, -8.6, 0.4, 0.3)):
    blotch(cx, cy, rx, ry, "Tache", 0.004, rngs)
for cx, cy, r in ((3.2, -15.0, 0.33), (-3.0, 14.0, 0.33), (-22.0, -34.2, 0.33), (18.0, -35.0, 0.33), (-2.0, -29.0, 0.33)):
    marks.cyl((cx, cy, 0.0), (cx, cy, 0.012), r, "Plaque_Egout", segs=16)
# Le trou d'où vient le palet : une grille d'égout dans la rigole
marks.box((-0.36, -0.36, -RD), (0.36, 0.36, 0.008), "Metal")
marks.cyl((0.0, 0.0, 0.0), (0.0, 0.0, 0.010), 0.24, "Trou", segs=20)
marks.finish()

# --------------------------------------------------------------------------------------------------------------
# Éclairage : quatre vieux lampadaires bien pourris (deux crosses murales, deux poteaux), dont un mort
# --------------------------------------------------------------------------------------------------------------
c_lum = ensure_collection("Eclairage", work)
lum = Part("Lampadaires", c_lum)
rngl = random.Random("lampadaires")


def lamp_head(h, lean, etat):
    """Vieille tête de lampadaire : bol en tôle rouillée, penché ; vasque fêlée, absente ou ampoule morte"""
    down = (Vector((0, 0, -1)) + lean).normalized()
    lum.cyl(h - down * 0.08, h + down * 0.06, 0.07, "Rouille", segs=8, r1=0.26)          # bol
    lum.cyl(h - down * 0.1, h - down * 0.16, 0.05, "Rouille_Claire", segs=6, r1=0.02)    # chapeau
    if etat == "ok":
        lum.cyl(h + down * 0.06, h + down * 0.2, 0.22, "Verre_Lampe", segs=8, r1=0.12)
        lum.cyl(h + down * 0.05, h + down * 0.14, 0.07, "Sodium", segs=6, r1=0.04)
    elif etat == "fele":   # vasque cassée : il en reste la moitié
        lum.cyl(h + down * 0.05, h + down * 0.13, 0.07, "Sodium", segs=6, r1=0.04)
        a = down.orthogonal().normalized()
        for k in range(4):
            ang = math.pi * k / 4
            p = h + down * 0.12 + (a * math.cos(ang) + down.cross(a) * math.sin(ang)) * 0.18
            lum.prism([p, p + down * 0.08 + a * 0.02, p + down * 0.05 - a * 0.04], down.cross(a) * 0.01, "Verre_Lampe")
    else:                  # morte : ampoule nue, éteinte, toile d'araignée de câbles
        lum.cyl(h + down * 0.05, h + down * 0.15, 0.045, "Ampoule_Morte", segs=6, r1=0.03)


def sagging_cable(p0, p1, sag, r=0.009):
    lum.tube(catenary(p0, p1, sag, n=8), r, "Fil", segs=4, caps=False)


def crosse_pourrie(b, side, u, z, etat, droop=0.12):
    u = place(b, side, u, z - 0.5, z + 0.6, 0.4)
    _, t, n, _ = side_frame(b, side)
    p = sp(b, side, u, z, 0.0)
    side_box(lum, b, side, u - 0.1, u + 0.1, z - 0.32, z + 0.12, 0.0, 0.035, "Rouille")       # platine
    for dz in (-0.25, 0.05):
        lum.cyl(sp(b, side, u - 0.06, z + dz, 0.035), sp(b, side, u - 0.06, z + dz, 0.05), 0.015, "Rouille_Claire", segs=6)
    a0 = p + n * 0.03
    a1 = p + n * 0.25 + Vector((0, 0, 0.3))
    a2 = p + n * 0.55 + t * 0.04 + Vector((0, 0, 0.42))
    a3 = p + n * 0.9 + t * 0.08 + Vector((0, 0, 0.42 - droop))                                 # le bras s'affaisse
    lum.tube([a0, a1, a2, a3], 0.026, "Peinture_Ecaillee", segs=6)
    for f in (0.3, 0.75):                                                                     # rouille par plaques
        c = a1.lerp(a2, f) if f < 0.5 else a2.lerp(a3, f)
        lum.cyl(c - (a3 - a1).normalized() * 0.06, c + (a3 - a1).normalized() * 0.06, 0.03, "Rouille", segs=6)
    lamp_head(a3 + n * 0.1 - Vector((0, 0, 0.05)), n * 0.25 + t * 0.12, etat)
    # Câble d'alimentation qui pend du bras au mur, rafistolé au scotch
    c0 = a2 + Vector((0, 0, -0.03))
    c1 = sp(b, side, u + 0.35, z - 0.55, 0.02)
    sagging_cable(c0, c1, 0.18)
    lum.cyl(c0.lerp(c1, 0.35) - Vector((0, 0, 0.1)), c0.lerp(c1, 0.35) - Vector((0, 0, 0.16)), 0.016, "Scotch", segs=6)
    side_box(lum, b, side, u + 0.22, u + 0.48, z - 0.95, z - 0.55, 0.0, 0.1, "Coffret")


def poteau_pourri(x, y, lean, arm, etat, h=5.2):
    """Vieux poteau en fonte peinte écaillée, penché, bras de crosse, socle rongé, autocollants, câble qui pend"""
    z0 = ground_z(x, y)
    base = Vector((x, y, z0))
    lv = Vector((lean[0], lean[1], 0.0))
    top = base + Vector((0, 0, h)) + lv
    lum.cyl(base, base + Vector((0, 0, 0.55)) + lv * 0.1, 0.13, "Rouille", segs=8, r1=0.09)        # socle évasé
    lum.cyl(base + Vector((0, 0, 0.5)), top, 0.075, "Peinture_Ecaillee", segs=8, r1=0.05)            # fût
    for zz in (0.75, 1.6, 2.9, 4.1):                                                                  # écailles de rouille
        c = base.lerp(top, zz / h)
        lum.cyl(c, c + (top - base).normalized() * rngl.uniform(0.08, 0.3), 0.072 - 0.025 * zz / h, "Rouille", segs=8)
    a = Vector((arm[0], arm[1], 0)).normalized()
    p1 = top + a * 0.35 + Vector((0, 0, 0.25))
    p2 = top + a * 0.9 + Vector((0, 0, 0.22))
    p3 = top + a * 1.25 + Vector((0, 0, 0.05))
    lum.tube([top - Vector((0, 0, 0.1)), top + Vector((0, 0, 0.1)), p1, p2, p3], 0.035, "Peinture_Ecaillee", segs=6)
    lum.tube([top - Vector((0, 0, 0.55)) + lv * -0.1, top - Vector((0, 0, 0.2)) + a * 0.35, p1 + Vector((0, 0, -0.05))],
             0.014, "Rouille", segs=5)                                                                # petite console
    lamp_head(p3 + a * 0.08 - Vector((0, 0, 0.06)), a * 0.2 + lv * 0.5, etat)
    # Autocollants arrachés, trappe de visite tordue, câble qui pend
    for zz, col in ((1.3, "Panneau_Blanc"), (1.45, "Panneau_Jaune"), (1.85, "Panneau_Blanc")):
        c = base.lerp(top, zz / h)
        lum.box(c + Vector((-0.07, -0.08, -0.06)), c + Vector((0.07, -0.072, 0.06)), col)
    c = base + Vector((0, 0, 0.75))
    lum.box(c + Vector((-0.06, 0.07, -0.12)), c + Vector((0.07, 0.1, 0.12)), "Rouille_Claire")
    sagging_cable(top - Vector((0, 0, 0.3)), base + Vector((0.1, 0.1, 2.0)), 0.35)


crosse_pourrie(B["Maison_BasGauche"], "-x", 9.0, 4.3, "ok")
crosse_pourrie(B["Maison_HautGauche"], "-y", 5.0, 4.4, "fele", droop=0.2)
poteau_pourri(-6.55, -20.15, (0.12, 0.05), (1, 0), "morte")       # rue du haut, devant la tour : éteint
poteau_pourri(-9.4, 12.0, (0.05, -0.16), (1, 0.15), "ok")          # rue côté caméra
lum.finish()

# --------------------------------------------------------------------------------------------------------------
# Chantier : blocs béton calés sur les murs de la référence, barrières qui ferment la rue, cônes, échafaudage
# --------------------------------------------------------------------------------------------------------------
c_ch = ensure_collection("Chantier", work)
blocks = Part("Blocs_Terrain", c_ch)
BH = 0.5    # hauteur des murs de la référence (joueur : 0.35)
rngb = random.Random("blocs")


def block(x0, x1, y0, y1, along_x):
    mat = rngb.choice(("Beton_Bloc", "Beton_Bloc", "Beton_Bloc_Sombre"))
    h = BH + rngb.uniform(-0.02, 0.02)
    blocks.box((x0, y0, 0.0), (x1, y1, h), mat, bottom=False, bevel=0.035)
    L = (x1 - x0) if along_x else (y1 - y0)
    n = max(1, round(L / 0.95))
    for k in range(n):
        t = (k + 0.5) / n
        cx = x0 + (x1 - x0) * t if along_x else (x0 + x1) / 2
        cy = (y0 + y1) / 2 if along_x else y0 + (y1 - y0) * t
        for off in (-0.22, 0.22):
            px, py = (cx, cy + off) if along_x else (cx + off, cy)
            blocks.cyl((px, py, h), (px, py, h + 0.07), 0.13, mat, segs=10)


def block_row(a0, a1, b0, b1, along_x, n):
    gap = 0.03
    step = (a1 - a0) / n
    for k in range(n):
        s0, s1 = a0 + k * step + gap / 2, a0 + (k + 1) * step - gap / 2
        if along_x:
            block(s0, s1, b0, b1, True)
        else:
            block(b0, b1, s0, s1, False)


# Exactement sur les murs de la référence (les angles sont pris par les murs du haut et du bas)
block_row(-8.662, 8.662, -6.071, -5.071, True, 9)     # mur du haut (Mur 4)
block_row(-8.662, 8.662, 5.071, 6.071, True, 9)       # mur du bas (Mur 2)
for x0, x1 in ((7.652, 8.652), (-8.652, -7.652)):     # côtés des buts (Murs 1a, 1b, 3a, 3b)
    block_row(1.65, 5.071, x0, x1, False, 2)
    block_row(-5.071, -1.65, x0, x1, False, 2)
block(-6.25, -4.35, -7.95, -6.95, True)           # blocs en attente, hors du terrain
blocks.box((-6.2, -7.9, BH + 0.07), (-4.3, -7.0, 2 * BH + 0.07), "Beton_Bloc_Sombre", bottom=False, bevel=0.035)
block(4.0, 5.9, -8.1, -7.1, True)
block(-9.8, -8.8, 6.6, 8.5, False)
blocks.finish()

barr = Part("Barrieres_Rue_Barree", c_ch)
x, k = -6.1, 0
while x + 1.2 <= 6.8:
    mat = "Barriere_Rouge" if k % 2 == 0 else "Barriere_Blanc"
    y0, y1 = -23.2, -22.75
    pts = [(x, y0, 0.0), (x, y1, 0.0), (x, y1 - 0.12, 0.95), (x, y0 + 0.12, 0.95)]
    barr.prism(pts, (1.18, 0, 0), mat)
    x += 1.2
    k += 1
barr.box((-1.2, -23.0, 0.95), (1.2, -22.94, 1.55), "Panneau_Rouge")
for i in range(4):
    barr.box((-1.05 + i * 0.6, -23.06, 1.0), (-0.8 + i * 0.6, -23.0, 1.5), "Panneau_Blanc")
for px in (-1.1, 1.05):
    barr.box((px, -22.98, 0.0), (px + 0.06, -22.92, 1.55), "Metal")
barr.finish()

cones = Part("Cones", c_ch)
for cx, cy in ((-5.6, -22.4), (5.7, -22.3), (3.0, -6.8), (-2.2, -6.9), (7.6, 7.0), (-5.6, -9.4), (5.9, -11.5)):
    z0 = ground_z(cx, cy)
    cones.box((cx - 0.2, cy - 0.2, z0), (cx + 0.2, cy + 0.2, z0 + 0.04), "Caoutchouc")
    cones.cyl((cx, cy, z0 + 0.04), (cx, cy, z0 + 0.30), 0.15, "Cone_Orange", segs=10, r1=0.10)
    cones.cyl((cx, cy, z0 + 0.30), (cx, cy, z0 + 0.40), 0.10, "Barriere_Blanc", segs=10, r1=0.075)
    cones.cyl((cx, cy, z0 + 0.40), (cx, cy, z0 + 0.62), 0.075, "Cone_Orange", segs=10, r1=0.025)
cones.finish()

sign = Part("Panneau_Travaux", c_ch)
tx, ty = -4.6, -8.6
sign.prism([(tx - 0.45, ty, 0.55), (tx + 0.45, ty, 0.55), (tx, ty, 1.33)], (0, 0.02, 0), "Panneau_Rouge")
sign.prism([(tx - 0.3, ty - 0.01, 0.64), (tx + 0.3, ty - 0.01, 0.64), (tx, ty - 0.01, 1.16)], (0, 0.01, 0), "Panneau_Jaune")
sign.cyl((tx - 0.35, ty + 0.05, 0.0), (tx - 0.3, ty, 0.6), 0.02, "Metal", segs=6)
sign.cyl((tx + 0.35, ty + 0.05, 0.0), (tx + 0.3, ty, 0.6), 0.02, "Metal", segs=6)
sign.cyl((tx, ty + 0.4, 0.0), (tx, ty + 0.02, 1.1), 0.02, "Metal", segs=6)
sign.finish()

# Échafaudage sur la façade rue de la maison du haut à gauche (rue Montcalm)
sc_ = Part("Echafaudage", c_ch)
xi, xo = 8.12, 7.07
ys_ = [-12.5 - 2.1 * i for i in range(6)]
levels = [0.0, 2.0, 4.0, 6.0]
for y in ys_:
    for xx in (xi, xo):
        sc_.cyl((xx, y, H), (xx, y, 7.0), 0.025, "Echafaudage", segs=6)
        sc_.box((xx - 0.08, y - 0.08, H), (xx + 0.08, y + 0.08, H + 0.02), "Metal")
for z in levels[1:]:
    for xx in (xi, xo):
        sc_.cyl((xx, ys_[0], z), (xx, ys_[-1], z), 0.025, "Echafaudage", segs=6)
        if xx == xo:  # garde-corps
            sc_.cyl((xx, ys_[0], z + 1.0), (xx, ys_[-1], z + 1.0), 0.02, "Echafaudage", segs=6)
    for y in ys_:
        sc_.cyl((xi, y, z), (xo, y, z), 0.025, "Echafaudage", segs=6)
    if z < 6.0:
        for i in range(4):
            sc_.box((xo + 0.02 + i * 0.25, ys_[-1], z + 0.03), (xo + 0.24 + i * 0.25, ys_[0], z + 0.07), "Planche")
for a, c in zip(ys_[:-1], ys_[1:]):
    sc_.cyl((xo, a, H + 0.05), (xo, c, 2.0), 0.02, "Echafaudage", segs=6)
    sc_.cyl((xo, c, 2.0), (xo, a, 4.0), 0.02, "Echafaudage", segs=6)
bache = [sc_.v((xo - 0.06, ys_[1] - 0.05, 4.15)), sc_.v((xo - 0.06, ys_[1] - 0.05, 6.95)),
         sc_.v((xo - 0.06, ys_[3] + 0.05, 6.95)), sc_.v((xo - 0.06, ys_[3] + 0.05, 4.4))]
sc_.face(bache, "Bache")
sc_.face(list(reversed(bache)), "Bache")
sc_.finish()

# --------------------------------------------------------------------------------------------------------------
# Cour (à gauche du haut du terrain) : vieux murs de pierre crépis, chaperon de tuiles, portail ; la végétation est conservée
# --------------------------------------------------------------------------------------------------------------
c_cour = ensure_collection("Cour_Gauche", c_bat)
cour = Part("Cour_Gauche_Murs", c_cour)
WX, WT, WH = 8.70, 0.6, 2.6
for mn, mx in (((WX, -11.93, 0.0), (16.6, -11.33, WH)), ((WX, -3.30, 0.0), (16.6, -2.70, WH)),
               ((WX, -11.33, 0.0), (WX + WT, -9.6, WH)), ((WX, -8.0, 0.0), (WX + WT, -3.30, WH))):
    cour.box(mn, mx, "Crepi_Ocre")
for mn, mx in (((WX - 0.05, -11.98, WH), (16.6, -11.28, WH + 0.12)), ((WX - 0.05, -3.35, WH), (16.6, -2.65, WH + 0.12)),
               ((WX - 0.05, -11.28, WH), (WX + WT + 0.05, -9.6, WH + 0.12)), ((WX - 0.05, -8.0, WH), (WX + WT + 0.05, -3.35, WH + 0.12))):
    cour.box(mn, mx, "Tuile_Vieille")
rngw = random.Random("cour")
for _ in range(9):  # enduit tombé côté rue : la pierre apparaît
    y, z = rngw.uniform(-11.0, -3.5), rngw.uniform(0.5, 2.1)
    if -9.8 < y < -7.8:
        continue
    rx, rz = rngw.uniform(0.25, 0.6), rngw.uniform(0.15, 0.35)
    pts = [(WX - 0.006, y + rx * math.cos(2 * math.pi * i / 7) * rngw.uniform(0.6, 1), z + rz * math.sin(2 * math.pi * i / 7) * rngw.uniform(0.6, 1)) for i in range(7)]
    cour.prism(pts, (0.006, 0, 0), "Pierre_Apparente")
for y0, y1 in ((-11.33, -9.6), (-8.0, -3.30)):
    cour.box((WX - 0.006, y0, 0.0), (WX, y1, rngw.uniform(0.45, 0.8)), "Salissure")
cour.box((WX + 0.6, -11.33, 0.0), (16.6, -3.30, 0.1), "Terre", bottom=False)
cour.box((WX + 0.25, -9.6, 0.0), (WX + 0.3, -8.0, 0.08), "Fer_Forge")
cour.box((WX + 0.25, -9.6, 1.9), (WX + 0.3, -8.0, 1.96), "Fer_Forge")
for i in range(12):
    yy = -9.55 + i * 1.5 / 11
    cour.box((WX + 0.26, yy, 0.0), (WX + 0.29, yy + 0.03, 1.96), "Fer_Forge")
cour.finish()

# --------------------------------------------------------------------------------------------------------------
# Végétation (à la place des boules du brouillon) : figuier de la cour qui déborde sur la rue, lierre qui
# retombe du mur, herbes folles en pied de mur et dans les fissures
# --------------------------------------------------------------------------------------------------------------
c_veg = ensure_collection("Vegetation", work)
veg = Part("Figuier_Cour", c_veg)
rngv = random.Random("vegetation")
LEAVES = ("Feuillage", "Feuillage", "Feuillage_Sombre", "Feuillage_Clair")

# Troncs gris du figuier : plusieurs tiges qui partent du même pied et penchent vers la rue
foot = Vector((10.6, -6.9, 0.1))
canopy = [  # (centre, rayon) : reprend les boules du brouillon (au-dessus du mur, côté rue) + le houppier dans la cour
    ((8.63, -4.3, 3.45), 0.84), ((9.6, -7.49, 3.13), 0.55), ((9.6, -6.24, 3.13), 0.84), ((9.9, -9.68, 3.13), 0.84),
    ((9.29, -8.6, 3.13), 0.55), ((8.33, -6.28, 3.45), 0.55), ((8.94, -7.37, 3.45), 0.84), ((8.63, -5.17, 3.45), 0.55),
    ((9.6, -5.0, 4.1), 1.0), ((10.3, -7.6, 4.5), 1.15), ((9.4, -8.9, 3.9), 0.9), ((11.4, -6.0, 4.3), 0.95),
    ((11.2, -8.8, 3.8), 0.85), ((10.4, -4.0, 3.6), 0.75)]
for (c, r) in canopy:
    c = Vector(c)
    mid = foot.lerp(c, 0.45) + Vector((0, 0, 0.6)) + Vector((rngv.uniform(-0.3, 0.3), rngv.uniform(-0.3, 0.3), 0))
    veg.tube([foot + Vector((rngv.uniform(-0.12, 0.12), rngv.uniform(-0.12, 0.12), 0)), foot.lerp(mid, 0.5) + Vector((0, 0, 0.3)),
              mid, c.lerp(mid, 0.3)], 0.07 + 0.03 * r, "Tronc", segs=6)
veg.cyl(foot - Vector((0, 0, 0.1)), foot + Vector((0, 0, 0.5)), 0.32, "Tronc", segs=7, r1=0.2)
for (c, r) in canopy:   # chaque masse : plusieurs grappes de feuilles bosselées, pas une boule lisse
    c = Vector(c)
    for k in range(7):
        off = Vector((rngv.uniform(-1, 1), rngv.uniform(-1, 1), rngv.uniform(-0.5, 0.5))) * r * 0.7
        veg.blob(c + off, r * rngv.uniform(0.4, 0.62), rngv.choice(LEAVES), sub=2, jitter=0.4, squash=(1, 1, 0.75),
                 seed=rngv.random())
veg.finish()

# Lierre sur la face côté rue du mur de la cour : il retombe du chaperon en rideau irrégulier
ivy = Part("Lierre_Mur", c_veg)
WALL_X, TOP = 8.70, 2.72
for y0, y1 in ((-8.0, -3.4), (-11.2, -9.75)):
    y = y0
    hang = rngv.uniform(0.4, 1.0)
    while y < y1:
        hang = min(2.2, max(0.2, hang + rngv.uniform(-0.45, 0.45)))
        z = TOP + 0.05
        while z > TOP - hang:
            r = rngv.uniform(0.2, 0.36) * (0.6 if z < TOP - hang + 0.4 else 1.0)   # plus fin en bout de rideau
            ivy.blob((WALL_X - rngv.uniform(0.02, 0.07), y + rngv.uniform(-0.14, 0.14), z), r,
                     rngv.choice(("Lierre", "Lierre", "Feuillage", "Feuillage_Sombre")),
                     sub=1, jitter=0.45, squash=(0.28, 1.1, 0.8), seed=rngv.random())
            z -= r * rngv.uniform(0.7, 1.0)
        y += rngv.uniform(0.22, 0.38)
    # sur le chaperon
    y = y0
    while y < y1:
        ivy.blob((WALL_X + rngv.uniform(0.15, 0.45), y, TOP + 0.12), rngv.uniform(0.28, 0.42), rngv.choice(("Lierre", "Feuillage")),
                 sub=1, jitter=0.45, squash=(1.1, 1.2, 0.45), seed=rngv.random())
        y += rngv.uniform(0.3, 0.5)
ivy.finish()

# Herbes folles : pied des murs de la rue en impasse, fissures, rigole, gouttières
grass = Part("Herbes_Folles", c_veg)


def tuft(x, y, z, size=1.0):
    mat = rngv.choice(("Herbe", "Herbe", "Herbe_Seche"))
    for _ in range(rngv.randint(4, 7)):
        a = rngv.uniform(0, 2 * math.pi)
        h = rngv.uniform(0.12, 0.35) * size
        base = Vector((x + math.cos(a) * 0.03, y + math.sin(a) * 0.03, z))
        tip = base + Vector((math.cos(a) * h * 0.5, math.sin(a) * h * 0.5, h))
        grass.cyl(base, tip, 0.018 * size, mat, segs=3, r1=0.0)


for _ in range(16):   # pied du mur de la cour, du bar, de la tour, de la maison du haut
    tuft(WALL_X - 0.08, rngv.uniform(-11.2, -3.4), 0.0, rngv.uniform(0.8, 1.4))
for _ in range(10):
    tuft(-7.62 + 0.05, rngv.uniform(-13.2, -6.2), H, rngv.uniform(0.7, 1.2))
for _ in range(10):
    tuft(8.4, rngv.uniform(-23.0, -12.0), H, rngv.uniform(0.7, 1.2))
for _ in range(14):   # dans la rigole
    tuft(rngv.uniform(-0.15, 0.15), rngv.uniform(-25.0, 22.0), -0.03, rngv.uniform(0.5, 0.9))
for _ in range(10):   # côté caméra, au pied des façades
    tuft(rngv.choice((9.55, -9.8)), rngv.uniform(6.5, 22.0), H, rngv.uniform(0.6, 1.1))
for x, y, z in ((-9.9, -9.5, 3.72), (-11.2, -6.4, 3.72), (17.0, -13.4, 5.82), (-7.7, -4.0, 3.64)):   # sur les génoises
    tuft(x, y, z, 1.3)
grass.finish()

# --------------------------------------------------------------------------------------------------------------
# Cages : conteneurs de chantier ouverts côté terrain, calés au centimètre sur les buts de la référence
# (fond et côtés des buts = parois intérieures ; portes rabattues contre les flancs)
# --------------------------------------------------------------------------------------------------------------
c_cage = ensure_collection("Cages", work)
G_MOUTH, G_SIDE_OUT, G_BACK, G_BACK_OUT = 8.655, 9.321, 9.311, 10.311   # profondeurs (|x|) de la référence
G_HALF, G_HALF_OUT, HC = 1.65, 2.65, 2.3                                # demi-largeurs (|y|), hauteur du conteneur
rngc2 = random.Random("cages")
for s, name in ((1, "Cage_Gauche"), (-1, "Cage_Droite")):
    cg = Part(name, c_cage)

    def cbox(d0, d1, y0, y1, z0, z1, mat, bevel=0.0):
        cg.box((s * d0, y0, z0), (s * d1, y1, z1), mat, bevel=bevel)

    cbox(G_BACK, G_BACK_OUT, -G_HALF_OUT, G_HALF_OUT, 0.0, HC, "Conteneur_Interieur")             # fond
    for sy in (-1, 1):                                                                         # flancs
        a, b_ = sorted((sy * G_HALF, sy * G_HALF_OUT))
        cbox(G_MOUTH, G_SIDE_OUT, a, b_, 0.0, HC, "Conteneur_Interieur")
        # Façade des flancs (vue au-dessus des blocs) : nervures verticales
        for k in range(4):
            yy = sy * (G_HALF + 0.12 + k * 0.24)
            cbox(G_MOUTH - 0.035, G_MOUTH, yy - 0.06, yy + 0.06, 0.6, HC - 0.15, "Conteneur")
        cbox(G_MOUTH - 0.01, G_MOUTH, a, b_, 0.6, HC - 0.02, "Conteneur")
        # Portes ouvertes, rabattues contre les flancs, barres de fermeture
        y_out = sy * G_HALF_OUT
        cg.box((s * (G_MOUTH + 0.05), y_out, 0.08), (s * (G_MOUTH + 1.6), y_out + sy * 0.04, HC - 0.1), "Conteneur")
        for k in range(5):
            dd = G_MOUTH + 0.25 + k * 0.28
            cg.box((s * (dd - 0.05), y_out + sy * 0.04, 0.12), (s * (dd + 0.05), y_out + sy * 0.07, HC - 0.14), "Conteneur")
        for dd in (G_MOUTH + 0.45, G_MOUTH + 1.15):
            cg.cyl((s * dd, y_out + sy * 0.1, 0.15), (s * dd, y_out + sy * 0.1, HC - 0.15), 0.02, "Metal", segs=6)
        cg.box((s * (G_MOUTH + 0.6), y_out + sy * 0.04, 0.35), (s * (G_MOUTH + 1.4), y_out + sy * 0.072, 0.9), "Conteneur_Rouille")
        # Coins en fonte
        for z0 in (0.0, HC - 0.16):
            for d0 in (G_MOUTH - 0.04, G_BACK_OUT - 0.16):
                cbox(d0, d0 + 0.16, sy * G_HALF_OUT - 0.08 * (1 + sy), sy * G_HALF_OUT + 0.08 * (1 - sy), z0, z0 + 0.16, "Metal")
    # Linteau au-dessus de l'ouverture, toit nervuré
    cbox(G_MOUTH - 0.05, G_MOUTH + 0.12, -G_HALF_OUT, G_HALF_OUT, HC - 0.3, HC, "Conteneur")
    cbox(G_MOUTH - 0.05, G_BACK_OUT, -G_HALF_OUT - 0.05, G_HALF_OUT + 0.05, HC, HC + 0.06, "Conteneur")
    y = -G_HALF_OUT + 0.15
    while y < G_HALF_OUT - 0.1:
        cbox(G_MOUTH, G_BACK_OUT - 0.05, y - 0.05, y + 0.05, HC + 0.06, HC + 0.1, "Conteneur")
        y += 0.3
    for _ in range(4):   # rouille et rustines sur le toit
        yy, dd = rngc2.uniform(-2.2, 2.0), rngc2.uniform(G_MOUTH + 0.2, G_BACK_OUT - 0.7)
        cbox(dd, dd + rngc2.uniform(0.25, 0.6), yy, yy + rngc2.uniform(0.2, 0.6), HC + 0.1, HC + 0.105, "Conteneur_Rouille")
    # Plancher de tôle (au ras du sol, le palet roule dessus) et bande de danger sur le linteau
    cbox(G_MOUTH, G_BACK, -G_HALF, G_HALF, 0.0, 0.004, "Conteneur_Interieur")
    for k in range(8):
        yy = -G_HALF_OUT + 0.2 + k * 0.66
        cbox(G_MOUTH - 0.07, G_MOUTH - 0.05, yy, yy + 0.33, HC - 0.25, HC - 0.05, "Panneau_Jaune")
    cg.finish()

# --------------------------------------------------------------------------------------------------------------
# Mobilier : poubelles
# --------------------------------------------------------------------------------------------------------------
c_mob = ensure_collection("Mobilier", work)
mob = Part("Poubelles", c_mob)
for cx, cy, lid in ((7.3, -10.5, "Poubelle_Vert"), (7.3, -11.3, "Poubelle_Jaune"), (-6.9, 7.6, "Poubelle_Vert"), (6.95, 9.0, "Poubelle_Vert")):
    z0 = ground_z(cx, cy)
    mob.box((cx - 0.3, cy - 0.33, z0 + 0.1), (cx + 0.3, cy + 0.33, z0 + 1.0), "Poubelle_Vert")
    mob.box((cx - 0.34, cy - 0.37, z0 + 1.0), (cx + 0.34, cy + 0.37, z0 + 1.08), lid)
    for sy in (-0.25, 0.25):
        mob.cyl((cx + 0.3, cy + sy, z0 + 0.1), (cx + 0.36, cy + sy, z0 + 0.1), 0.1, "Caoutchouc", segs=8)
mob.finish()

# --------------------------------------------------------------------------------------------------------------
print("[build_impasse] objets :", len(all_objects(work)), "faces :",
      sum(len(o.data.polygons) for o in all_objects(work) if o.type == "MESH"))
bpy.ops.wm.save_mainfile()

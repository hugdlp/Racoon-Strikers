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
    puis le vieillissement (salissures en pied de mur, enduit tombé), les vieux tuyaux
    (descentes en zinc et dauphins en fonte, gaz jaune, chutes en fonte), les câbles agrafés en façade et quelques
    fils nus en travers de la rue, quatre vieux lampadaires pourris, les panneaux, le chantier ;
  - les toits en tuile canal (rangs de tuiles bombées en relief, génoise, faîtage et rives au mortier, tuiles de
    toutes les teintes, lichen, tuiles neuves des réparations, châssis de toit, bâche tenue par des sacs de gravats) ;
  - le sol : goudron usé et rafistolé sur toute la largeur (rapiéçages rectangulaires d'âges différents, tranchées,
    regards, fissures), bordures en calcaire le long des murs en caniveau (cf. docs/DA/Bible_DA.md) ;
  - la végétation à la place des boules du brouillon (cour du papé : olivier, gravier, chaise ; lierre sur les murs, herbes folles) ;
  - les cages : conteneurs de chantier ouverts, calés sur les buts de la référence ; les blocs couvrent exactement
    les murs de la référence (hauteur 0.5).
  - pas de texture : des matériaux unis nommés, pour s'y retrouver et texturer plus tard.

Repère : celui de la référence (1 unité = 1 m, sol à z = 0, haut de l'écran en jeu = -Y, gauche de l'écran = +X).
Relancer le script remplace la collection « Impasse » générée : une fois la map retouchée à la main, ne plus le relancer.
"""

import json
import os
import math
import random

import bpy
import bmesh
from mathutils import Matrix, Vector, noise
from mathutils.bvhtree import BVHTree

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
    "Tuile_Sombre": (0.46, 0.31, 0.25), "Tuile_Neuve": (0.80, 0.33, 0.19), "Tuile_Lichen": (0.52, 0.50, 0.42),
    "Tuile_Courant": (0.40, 0.26, 0.20), "Mortier": (0.76, 0.74, 0.68), "Velux_Cadre": (0.24, 0.25, 0.27),
    "Bache_Noire": (0.06, 0.07, 0.09), "Sac_Gravats": (0.86, 0.85, 0.81), "Sac_Bande": (0.85, 0.80, 0.18),
    # Tuyaux, câbles, équipements
    "Zinc": (0.58, 0.60, 0.61), "Fonte": (0.22, 0.22, 0.23), "PVC": (0.78, 0.77, 0.72), "Gaz_Jaune": (0.82, 0.66, 0.18),
    "Fil": (0.04, 0.04, 0.04), "Metal": (0.26, 0.27, 0.29), "Metal_Clair": (0.66, 0.67, 0.68),
    "Coffret": (0.78, 0.77, 0.72), "Clim": (0.80, 0.80, 0.77), "Antenne": (0.50, 0.51, 0.52), "Parabole": (0.82, 0.82, 0.79),
    "Sodium": (0.92, 0.56, 0.22), "Pot": (0.66, 0.36, 0.23), "Plante": (0.27, 0.40, 0.21),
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
    "Goudron_Use": (0.29, 0.29, 0.28), "Goudron_Terrain": (0.39, 0.385, 0.37), "Goudron_Gris": (0.345, 0.345, 0.33),
    "Gravillon": (0.66, 0.65, 0.61), "Calcaire": (0.74, 0.72, 0.66), "Calcaire_Use": (0.64, 0.62, 0.57),
    "Calcaire_Sombre": (0.53, 0.51, 0.47),
    # Chantier, mobilier, signalisation
    "Conteneur": (0.27, 0.38, 0.46), "Conteneur_Interieur": (0.17, 0.21, 0.24), "Conteneur_Rouille": (0.42, 0.24, 0.13),
    "Beton_Bloc": (0.74, 0.73, 0.70), "Beton_Bloc_Sombre": (0.60, 0.59, 0.56),
    "Barriere_Rouge": (0.82, 0.14, 0.11), "Barriere_Blanc": (0.93, 0.93, 0.93), "Cone_Orange": (0.95, 0.42, 0.08),
    "Panneau_Rouge": (0.80, 0.10, 0.10), "Panneau_Blanc": (0.95, 0.95, 0.95), "Panneau_Bleu": (0.10, 0.25, 0.60),
    "Panneau_Jaune": (0.96, 0.76, 0.10), "Echafaudage": (0.62, 0.63, 0.65), "Bache": (0.84, 0.86, 0.88),
    "Poubelle_Vert": (0.20, 0.38, 0.24), "Poubelle_Jaune": (0.90, 0.75, 0.15), "Caoutchouc": (0.08, 0.08, 0.08),
}
# Murs en relief (cf. Bible DA, « Murs : jamais unis ») et câbles
PALETTE.update({
    "Enduit_Casse": (0.88, 0.86, 0.80), "Mortier_Vieux": (0.50, 0.47, 0.41), "Moellon": (0.63, 0.57, 0.47),
    "Moellon_Sombre": (0.47, 0.42, 0.35), "Brique": (0.62, 0.33, 0.23), "Brique_Sombre": (0.47, 0.25, 0.18),
    "Ciment": (0.60, 0.60, 0.58), "Salpetre": (0.90, 0.89, 0.84), "Frottement": (0.40, 0.38, 0.35),
    "Fer": (0.19, 0.18, 0.17), "Fil_Blanc": (0.80, 0.80, 0.78), "Gaine": (0.07, 0.07, 0.07), "Cuivre": (0.72, 0.42, 0.22),
    "Basket_Blanc": (0.92, 0.92, 0.90), "Basket_Rouge": (0.75, 0.12, 0.12), "Semelle": (0.82, 0.79, 0.72),
    # Cages en échafaudage fermées au contreplaqué, gouttières, enseigne, projecteur bricolé
    "Contreplaque": (0.80, 0.66, 0.46), "Contreplaque_Gris": (0.58, 0.55, 0.50), "Contreplaque_Chant": (0.55, 0.42, 0.27),
    "Planche_Echaf": (0.56, 0.45, 0.31), "Collier": (0.36, 0.37, 0.38), "Tag_Orange": (0.96, 0.42, 0.08),
    "Tag_Bleu": (0.12, 0.35, 0.80), "Zinc_Vieux": (0.43, 0.45, 0.45), "Isolateur": (0.90, 0.88, 0.82),
    "Caisson_Enseigne": (0.20, 0.21, 0.22), "Projecteur": (0.10, 0.10, 0.11), "Halogene": (1.0, 0.93, 0.78),
    "Rallonge": (0.95, 0.45, 0.08), "Rilsan": (0.90, 0.90, 0.88),
    # Barricades (palettes, fûts, scotch) et poubelles
    "Palette": (0.74, 0.62, 0.44), "Palette_Grise": (0.55, 0.52, 0.47), "Palette_Bleue": (0.16, 0.34, 0.62),
    "Fut_Bleu": (0.13, 0.27, 0.52), "Scotch_Gris": (0.58, 0.59, 0.60), "Bac_Vert": (0.13, 0.26, 0.17),
    "Bac_Gris": (0.30, 0.31, 0.31), "Couvercle_Jaune": (0.92, 0.73, 0.10), "Fond_Bac": (0.04, 0.04, 0.04),
    "Sac_Poubelle": (0.05, 0.05, 0.06), "Sac_Bleu": (0.18, 0.34, 0.66), "Carton": (0.62, 0.48, 0.32),
    "Crasse": (0.20, 0.17, 0.13), "Flaque": (0.09, 0.09, 0.10), "Autocollant": (0.93, 0.93, 0.90),
    "Tag_Noir": (0.06, 0.06, 0.07), "Tag_Rose": (0.90, 0.30, 0.60),
})
# Cour du papé : olivier, lierre, gravier, chaise
PALETTE.update({
    "Olivier": (0.42, 0.50, 0.30), "Olivier_Clair": (0.56, 0.62, 0.42), "Olivier_Sombre": (0.32, 0.40, 0.23),
    "Olivier_Revers": (0.60, 0.64, 0.53), "Olivier_Ombre": (0.29, 0.36, 0.20), "Ecorce_Olivier": (0.47, 0.43, 0.37),
    "Ecorce_Creux": (0.07, 0.06, 0.05), "Lierre_Clair": (0.31, 0.44, 0.18), "Lierre_Sombre": (0.10, 0.19, 0.10),
    "Lierre_Ombre": (0.06, 0.10, 0.06), "Lierre_Tige": (0.33, 0.26, 0.19),
    "Gravier_Fond": (0.55, 0.52, 0.46), "Gravier": (0.67, 0.64, 0.57), "Gravier_Clair": (0.80, 0.77, 0.70),
    "Gravier_Sombre": (0.48, 0.46, 0.42), "Gravier_Ocre": (0.68, 0.57, 0.43),
    "Terre_Battue": (0.56, 0.45, 0.33), "Terre_Sombre": (0.33, 0.25, 0.18), "Plastique_Jauni": (0.80, 0.76, 0.62),
})
# Bas de façade repeint à moitié, d'une teinte qui ne se raccorde pas (photo mur_enduit_trous)
for _k in ("Enduit_Creme", "Enduit_Sable", "Crepi_Ocre", "Enduit_Gris", "Enduit_Rose_Passe", "Beton_1950"):
    _c = PALETTE[_k]
    PALETTE[_k + "_Repeint"] = tuple(round(min(1.0, 0.8 * v + 0.2 * w + 0.03), 3) for v, w in zip(_c, (0.86, 0.80, 0.66)))
# Décalques transparents (peindre_textures.py) : la partie après « __ » n'est qu'une teinte
PALETTE.update({"D_Coulure_Large": (1, 1, 1), "D_Salissure": (1, 1, 1),
                "Bombe_Bleu": (0.022, 0.171, 0.890), "Bombe_Rouge": (0.847, 0.033, 0.022),      # vives : c'est la peinture des ratons
                "D_Bombe__Bleu": (0.022, 0.171, 0.890), "D_Bombe__Rouge": (0.847, 0.033, 0.022),
                "D_Coulure_Fine__Noire": (0.10, 0.095, 0.085), "D_Coulure_Fine__Rouille": (0.30, 0.15, 0.08),
                "D_Coulure_Fine__Blanche": (0.80, 0.78, 0.72), "Sol_Bas": (1, 1, 1), "Sol_Haut": (1, 1, 1)})
EMISSIVE = {"Sodium": 1.6, "Halogene": 2.2}   # lumière sale et faible (« trop stylé » sinon)


def material(name):
    mat = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    c = PALETTE[name]
    mat.diffuse_color = (*c, 1.0)
    bsdf = mat.node_tree.nodes.get("Principled BSDF") if mat.node_tree else None
    if bsdf is not None:
        bsdf.inputs["Base Color"].default_value = (*c, 1.0)
        bsdf.inputs["Roughness"].default_value = 0.35 if name in ("Vitre", "Metal", "Zinc", "Flaque", "Sac_Poubelle") else 0.9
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
    # Les repères (boîtes en fil de fer des bâtiments et des ouvertures) sont gardés : c'est toi qui les modifies
    # et les barricades aussi (collections marquées « garder »)
    def wipe(coll):
        for c in list(coll.children):
            if c.get("garder"):
                continue
            wipe(c)
            if not c.objects and not c.children:
                bpy.data.collections.remove(c)
        for o in list(coll.objects):
            if o.get("repere") is None:
                bpy.data.objects.remove(o, do_unlink=True)
    wipe(work)
    hc = bpy.data.collections.get("Hors champ (pas exporté)")
    if hc is not None:
        remove_tree(hc)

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

    def face(self, verts, mat, smooth=False):
        try:
            f = self.bm.faces.new(verts)
        except ValueError:
            return None
        f.material_index = self.mi(mat)
        f.smooth = smooth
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
        rings, a = [], None
        for i, p in enumerate(pts):
            t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
            if a is not None:                  # repère transporté d'un anneau à l'autre : la section ne vrille pas dans les coudes
                a = a - t * a.dot(t)
            if a is None or a.length < 1e-4:
                a = t.cross(Vector((0, 0, 1)) if abs(t.z) < 0.9 else Vector((1, 0, 0)))
            a = a.normalized()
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

    def blob(self, c, r, mat, sub=1, jitter=0.3, squash=(1, 1, 1), seed=0.0, smooth=False):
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
            self.face([vm[vt] for vt in f.verts], mat, smooth=smooth)
        tmp.free()

    def finish(self, recalc=True):
        """recalc=False : faces déjà orientées (coques ouvertes comme les tuiles, que le recalcul retournerait)"""
        if len(self.bm.faces) == 0:
            self.bm.free()
            return None
        if recalc:
            bmesh.ops.recalc_face_normals(self.bm, faces=list(self.bm.faces))
        mesh = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(mesh)
        self.bm.free()
        for m in self.mats:
            mesh.materials.append(material(m))
        obj = bpy.data.objects.new(self.name, mesh)
        self.coll.objects.link(obj)
        return obj


DEC = Part("Decalques", ensure_collection("Decalques", work))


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


def quad_uv(pts, uvs, mat):
    """Face transparente collée devant une surface, avec ses propres UV (décalque)"""
    f = DEC.face([DEC.v(p) for p in pts], mat)
    couche = DEC.bm.loops.layers.uv.verify()
    for l, uv in zip(f.loops, uvs):
        l[couche].uv = uv


def decal(b, side, u0, u1, z0, z1, mat, case=None, d=0.006):
    """Décalque sur une façade. case (i, n) : colonne i d'une planche de n ; sinon la texture défile (mètres)"""
    if b.get("hors_champ"):
        return
    larg = {"D_Coulure_Large": 5.0, "D_Salissure": 4.0}.get(mat, 1.0)
    a, c = (case[0] / case[1], (case[0] + 1) / case[1]) if case else (u0 / larg + b["x0"] * 0.37, u1 / larg + b["x0"] * 0.37)
    quad_uv([sp(b, side, u, z, d) for u, z in ((u0, z0), (u1, z0), (u1, z1), (u0, z1))], [(a, 0), (c, 0), (c, 1), (a, 1)], mat)


def spans_libres(ops, L, z0, z1, mini=0.3):
    """Morceaux de façade sans ouverture entre z0 et z1"""
    out, a = [], 0.0
    for o in sorted((o for o in ops if o["z0"] < z1 and o["z1"] > z0), key=lambda o: o["u0"]):
        if o["u0"] - a > mini:
            out.append((a, o["u0"]))
        a = max(a, o["u1"])
    if L - a > mini:
        out.append((a, L))
    return out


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
    zs = {base, eave} | ({plinth} if plinth else set()) | set(b.get("repeint", {}).values())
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
                if mat == fac and zm < b.get("repeint", {}).get(side, -1.0) and fac + "_Repeint" in PALETTE:
                    mat = fac + "_Repeint"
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
# Murs en relief (Bible DA, « Murs : jamais unis ») : seulement sur les façades que la caméra voit (rue, terrain),
# jusqu'à RELIEF_ZMAX (au-dessus, aucun profil de caméra ne voit les façades). L'enduit tombe par plaques : creux de
# quelques centimètres aux bords biseautés (l'encrage les dessine), pierres ou briques au fond ; trous ; angles
# écornés ; rafistolages au ciment en saillie ; bas de façade repeint d'une autre teinte.
# --------------------------------------------------------------------------------------------------------------
RELIEF_ZMAX = 6.5


def relief_sides(b):
    if b.get("hors_champ"):
        return []
    return [s for s in SIDES if (s in b["main"] or s in b.get("visible", ())) and s not in b.get("mitoyen", {})
            and side_len(b, s) > 1.5]


def pocket_poly(rng, uc, zc, rx, rz):
    k = rng.randint(7, 11)
    pts = []
    for i in range(k):
        a = 2 * math.pi * i / k + rng.uniform(-0.18, 0.18)
        r = rng.uniform(0.62, 1.0)
        pts.append((uc + rx * r * math.cos(a), zc + rz * r * math.sin(a)))
    return pts


def inside_poly(pts, u, z):
    hit = False
    for (u0, z0), (u1, z1) in zip(pts, pts[1:] + pts[:1]):
        if (z0 > z) != (z1 > z) and u < u0 + (z - z0) * (u1 - u0) / (z1 - z0):
            hit = not hit
    return hit


def plan_relief(b):
    """Tire les creux, trous, angles écornés et rafistolages de chaque façade vue (b["reliefs"]) et la bande repeinte"""
    rng = random.Random(b["name"] + "/relief")
    st = b["style"]
    b["repeint"], b["reliefs"] = {}, []
    dirt_top = {"vieux": 1.05, "1900": 0.7, "1950": 0.7}[st]
    for side in relief_sides(b):
        L = side_len(b, side)
        k = max(0.5, L / 8.0)
        zmax = min(b["eave"] - 0.45, RELIEF_ZMAX)
        occupied = [o for o in b["openings"] if o["side"] == side]
        if st != "1950" and rng.random() < 0.45:
            b["repeint"][side] = round(rng.uniform(2.0, 3.1), 3)

        def place_pocket(kind, n, rx_r, rz_r, zlo, depth, chamfer, margin):
            tries = 0
            while n > 0 and tries < 40:
                tries += 1
                rx, rz = rng.uniform(*rx_r), rng.uniform(*rz_r)
                if L - 0.6 < 2 * rx or zmax - zlo < 2 * rz:
                    continue
                uc, zc = rng.uniform(0.3 + rx, L - 0.3 - rx), rng.uniform(zlo + rz, zmax - rz)
                r = dict(side=side, kind=kind, u0=uc - rx - chamfer, u1=uc + rx + chamfer, z0=zc - rz - chamfer,
                         z1=zc + rz + chamfer, depth=depth, chamfer=chamfer)
                if not free(occupied, side, r["u0"], r["u1"], r["z0"], r["z1"], margin):
                    continue
                r["pts"] = pocket_poly(rng, uc, zc, rx, rz)
                b["reliefs"].append(r)
                occupied.append(r)
                n -= 1

        counts = {"vieux": (3, 6, 1, 3, 1, 3), "1900": (1, 3, 0, 2, 1, 2), "1950": (0, 1, 0, 1, 0, 1)}[st]
        place_pocket("decrepi", round(rng.randint(counts[0], counts[1]) * k), (0.25, 0.85), (0.15, 0.5), dirt_top, 0.035, 0.04, 0.22)
        place_pocket("trou", round(rng.randint(counts[2], counts[3]) * k), (0.05, 0.12), (0.04, 0.1), 0.4, 0.09, 0.012, 0.15)
        place_pocket("ciment", round(rng.randint(counts[4], counts[5]) * k), (0.2, 0.6), (0.15, 0.4), 0.3, 0.0, 0.02, 0.15)
        # Angles écornés : la pierre apparaît sur l'arête, du côté où le coin est dégagé
        if st != "1950":
            for u_edge, other in ((0.0, SIDES[SIDES.index(side) - 1]), (L, SIDES[(SIDES.index(side) + 1) % 4])):
                if other in b.get("mitoyen", {}) or rng.random() > (0.6 if st == "vieux" else 0.35):
                    continue
                z0 = rng.uniform(0.15, max(0.2, zmax - 1.2))
                z1 = z0 + rng.uniform(0.3, 0.9)
                ua, ub = (0.0, 0.18) if u_edge == 0.0 else (L - 0.18, L)
                if free(occupied, side, ua, ub, z0, z1, 0.05):
                    r = dict(side=side, kind="angle", u0=ua, u1=ub, z0=z0, z1=z1, u_edge=u_edge, depth=rng.uniform(0.05, 0.1))
                    b["reliefs"].append(r)
                    occupied.append(r)


def relief_cutter(cut, b, r):
    side = r["side"]
    if r["kind"] == "angle":
        # Prisme vertical autour de l'arête : entaille les deux faces du coin
        ue, rr = r["u_edge"], r["depth"]
        sgn = 1.0 if ue == 0.0 else -1.0
        ring = []
        for i in range(7):
            a = math.pi * 2 * i / 7
            ring.append((ue + sgn * 0.02 + rr * 1.2 * math.cos(a), rr * math.sin(a)))
        lo = [cut.v(sp(b, side, u, r["z0"], d)) for u, d in ring]
        hi = [cut.v(sp(b, side, u, r["z1"], d)) for u, d in ring]
        cut.face(lo, "Moellon")
        cut.face(list(reversed(hi)), "Moellon")
        for i in range(7):
            j = (i + 1) % 7
            cut.face([lo[i], lo[j], hi[j], hi[i]], "Moellon")
        return
    pts, depth, ch = r["pts"], r["depth"], r["chamfer"]
    cu = sum(p[0] for p in pts) / len(pts)
    cz = sum(p[1] for p in pts) / len(pts)

    def off(p, k):
        du, dz = p[0] - cu, p[1] - cz
        ln = max(1e-4, math.hypot(du, dz))
        return (p[0] + du / ln * k, p[1] + dz / ln * k)

    floor = {"decrepi": {"vieux": "Mortier_Vieux", "1900": "Brique", "1950": "Ciment"}[b["style"]], "trou": "Trou"}[r["kind"]]
    wall = "Enduit_Casse" if r["kind"] == "decrepi" else "Moellon_Sombre"
    inner = [cut.v(sp(b, side, u, z, -depth)) for u, z in pts]
    mid = [cut.v(sp(b, side, *off(p, ch), 0.0)) for p in pts]
    outer = [cut.v(sp(b, side, *off(p, ch * (1 + 0.06 / depth)), 0.06)) for p in pts]
    n = len(pts)
    cut.face(inner, floor)
    cut.face(outer, wall)
    for ra, rb in ((inner, mid), (mid, outer)):
        for i in range(n):
            j = (i + 1) % n
            cut.face([ra[i], ra[j], rb[j], rb[i]], wall)


def apply_relief(b, wall):
    """Creuse les murs (booléen exact appliqué) aux emplacements tirés par plan_relief"""
    cuts = [r for r in b.get("reliefs", []) if r["kind"] in ("decrepi", "trou", "angle")]
    if wall is None or not cuts:
        return
    cut = Part(f"{b['name']}_Creux_tmp", wall.users_collection[0])
    for r in cuts:
        relief_cutter(cut, b, r)
    cobj = cut.finish()
    mod = wall.modifiers.new("decrepi", "BOOLEAN")
    mod.operation, mod.solver, mod.object = "DIFFERENCE", "EXACT", cobj
    mod.use_hole_tolerant = True
    mod.material_mode = "TRANSFER"
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(wall.evaluated_get(dg))
    old = wall.data
    wall.modifiers.clear()
    wall.data = me
    bpy.data.meshes.remove(old)
    cmesh = cobj.data
    bpy.data.objects.remove(cobj, do_unlink=True)
    bpy.data.meshes.remove(cmesh)


def relief_details(part, b, rng):
    """Pierres ou briques au fond des creux, rafistolages au ciment en saillie aux bords biseautés"""
    for r in b.get("reliefs", []):
        side = r["side"]
        if r["kind"] == "ciment":
            pts = r["pts"]
            cu = sum(p[0] for p in pts) / len(pts)
            cz = sum(p[1] for p in pts) / len(pts)
            top = [(cu + (u - cu) * 0.86, cz + (z - cz) * 0.86) for u, z in pts]
            lo = [part.v(sp(b, side, u, z, 0.0)) for u, z in pts]
            hi = [part.v(sp(b, side, u, z, 0.016)) for u, z in top]
            mat = rng.choice(("Ciment", "Ciment", "Enduit_Rapiece"))
            part.face(list(reversed(lo)), mat)
            part.face(hi, mat)
            for i in range(len(pts)):
                j = (i + 1) % len(pts)
                part.face([lo[i], lo[j], hi[j], hi[i]], mat)
        elif r["kind"] == "decrepi" and b["style"] in ("vieux", "1900"):
            pts, d0 = r["pts"], -r["depth"]
            us, zs_ = [p[0] for p in pts], [p[1] for p in pts]
            if b["style"] == "vieux":      # moellons irréguliers dans le mortier
                z = min(zs_) + 0.06
                while z < max(zs_) - 0.04:
                    u = min(us) + rng.uniform(0.03, 0.09)
                    while u < max(us) - 0.04:
                        ru, rz = rng.uniform(0.05, 0.085), rng.uniform(0.035, 0.055)
                        if all(inside_poly(pts, u + du, z + dz) for du, dz in ((ru, 0), (-ru, 0), (0, rz), (0, -rz))):
                            k = 6
                            st_ = [(u + ru * rng.uniform(0.75, 1.0) * math.cos(2 * math.pi * i / k + 0.3),
                                    z + rz * rng.uniform(0.75, 1.0) * math.sin(2 * math.pi * i / k + 0.3)) for i in range(k)]
                            side_prism(part, b, side, st_, d0 + 0.001, d0 + 0.012,
                                       rng.choice(("Moellon", "Moellon", "Moellon_Sombre", "Pierre_Apparente")))
                        u += 2 * ru + rng.uniform(0.02, 0.05)
                    z += 0.11
            else:                          # briques en rangs décalés
                row, z = 0, min(zs_) + 0.01
                while z + 0.065 < max(zs_):
                    u = min(us) - (0.1175 if row % 2 else 0.0)
                    while u + 0.22 < max(us):
                        corners = ((u, z), (u + 0.22, z), (u, z + 0.065), (u + 0.22, z + 0.065))
                        if all(inside_poly(pts, cu_, cz_) for cu_, cz_ in corners):
                            side_box(part, b, side, u, u + 0.22, z, z + 0.065, d0 + 0.001, d0 + 0.01,
                                     "Brique_Sombre" if rng.random() < 0.25 else "Brique")
                        u += 0.235
                    z += 0.077
                    row += 1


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


def crack_strip(part, b, side, p, direction, length, rng, w=0.014):
    """Fissure en zigzag dans le plan de la façade (u, z)"""
    du, dz = direction
    nrm = math.hypot(du, dz)
    du, dz = du / nrm, dz / nrm
    done = 0.0
    while done < length:
        seg = rng.uniform(0.1, 0.25)
        a = rng.uniform(-0.45, 0.45)
        q = (p[0] + (du * math.cos(a) - dz * math.sin(a)) * seg, p[1] + (du * math.sin(a) + dz * math.cos(a)) * seg)
        nu, nz = -(q[1] - p[1]), q[0] - p[0]
        ln = max(1e-4, math.hypot(nu, nz))
        ww = w * (1 - 0.6 * done / length)
        nu, nz = nu / ln * ww / 2, nz / ln * ww / 2
        side_prism(part, b, side, [(p[0] - nu, p[1] - nz), (q[0] - nu, q[1] - nz), (q[0] + nu, q[1] + nz), (p[0] + nu, p[1] + nz)],
                   0.0, 0.003, "Fissure")
        p = q
        done += seg


def wall_marks(part, b, side, occ, rng):
    """Façade vue : fissures depuis les angles des ouvertures, rangée de trous de fixation, frottements en pied de
    mur, salpêtre au-dessus de l'humidité"""
    L = side_len(b, side)
    zmax = min(b["eave"] - 0.3, RELIEF_ZMAX)
    ops = [o for o in occ if o.get("kind") in ("window", "door", "shop", "garage", "atelier", "muree")]
    for o in ops:
        if rng.random() > 0.45:
            continue
        top = rng.random() < 0.6
        corner_u = o["u0"] if rng.random() < 0.5 else o["u1"]
        sgn = -1 if corner_u == o["u0"] else 1
        z = o["z1"] + 0.03 if top else o["z0"] - 0.03
        ln = rng.uniform(0.4, 1.3)
        end = (corner_u + sgn * ln * 0.7, z + (ln * 0.7 if top else -ln * 0.7))
        if 0.1 < end[0] < L - 0.1 and 0.1 < end[1] < zmax and free([q for q in occ if q is not o], side, min(corner_u, end[0]),
                                                                    max(corner_u, end[0]), min(z, end[1]), max(z, end[1]), 0.02):
            crack_strip(part, b, side, (corner_u + sgn * 0.02, z), (sgn, 1 if top else -1), ln, rng)
    # Rangée de petits trous : anciennes fixations retirées, rouille qui a coulé dessous
    if rng.random() < 0.5 and L > 3:
        z = rng.uniform(2.3, min(3.8, zmax - 0.2))
        u = rng.uniform(0.4, L / 2)
        u_end = min(L - 0.4, u + rng.uniform(1.5, 4.0))
        step = rng.uniform(0.35, 0.6)
        while u < u_end:
            if free(occ, side, u - 0.05, u + 0.05, z - 0.4, z + 0.05, 0.03):
                side_box(part, b, side, u - 0.025, u + 0.025, z - 0.025, z + 0.025, 0.0, 0.004, "Trou")
                if rng.random() < 0.6:
                    ln = rng.uniform(0.12, 0.4)
                    side_prism(part, b, side, [(u - 0.012, z - 0.025), (u + 0.012, z - 0.025), (u + 0.004, z - 0.025 - ln),
                                               (u - 0.004, z - 0.025 - ln)], 0.0, 0.003, "Rouille")
            u += step
    # Frottements : traces sombres en pied de mur (vélos, poubelles, passages)
    for _ in range(rng.randint(4, 10)):
        u, z = rng.uniform(0.2, L - 1.0), rng.uniform(0.2, 1.0)
        ln, h, tilt = rng.uniform(0.2, 0.8), rng.uniform(0.008, 0.022), rng.uniform(-0.05, 0.05)
        if free(occ, side, u, u + ln, z - 0.05, z + 0.08, 0.02):
            side_prism(part, b, side, [(u, z), (u + ln, z + tilt), (u + ln, z + tilt + h), (u, z + h)], 0.0, 0.008, "Frottement")
    # Salpêtre : croûtes blanches au-dessus de la zone humide, traînées fines et sinueuses
    hi = {"vieux": 1.0, "1900": 0.6, "1950": 0.6}[b["style"]]
    for _ in range(rng.randint(2, 5)):
        u = rng.uniform(0.3, L - 0.6)
        if not free(occ, side, u, u + 0.5, hi - 0.1, hi + 0.5, 0.02):
            continue
        k = 7
        rx, rz, zc = rng.uniform(0.12, 0.3), rng.uniform(0.04, 0.1), hi + rng.uniform(0.02, 0.15)
        side_prism(part, b, side, [(u + rx + rx * rng.uniform(0.6, 1) * math.cos(2 * math.pi * i / k),
                                    zc + rz * rng.uniform(0.6, 1) * math.sin(2 * math.pi * i / k)) for i in range(k)],
                   0.0, 0.009, "Salpetre")
        z, uu = zc + rz, u + rx
        for _ in range(rng.randint(2, 5)):     # traînée qui monte en serpentant
            nz, nu = z + rng.uniform(0.08, 0.16), uu + rng.uniform(-0.04, 0.04)
            side_prism(part, b, side, [(uu - 0.005, z), (uu + 0.005, z), (nu + 0.004, nz), (nu - 0.004, nz)], 0.0, 0.009, "Salpetre")
            z, uu = nz, nu


def facade_aging(part, b, rng):
    """Salissures en pied de mur, enduit tombé (pierre apparente) ou rapiécé, chaînes d'angle des maisons anciennes"""
    st = b["style"]
    for side in SIDES:
        L = side_len(b, side)
        if L < 1.0:
            continue
        side_ops = [o for o in b["openings"] if o["side"] == side]
        occ = side_ops + [r for r in b.get("reliefs", []) if r["side"] == side]
        visible = side in b["main"] or side in b.get("visible", ())
        relief = side in relief_sides(b)
        # Salissures : humidité et crasse qui remontent du sol, interrompues par les ouvertures
        if st != "1950" or side in b["main"]:
            lo, hi = (0.9, 1.35) if st == "vieux" else (0.6, 0.95)
            h = rng.uniform(lo, hi)
            for s0, s1 in spans_libres(side_ops, L, 0.0, 0.45):
                decal(b, side, s0, s1, 0.0, h, "D_Salissure")
        if not visible:
            continue
        # Coulures sous les appuis de fenêtre ; pollution qui descend de l'égout du toit, par pans (photo mur_coulures)
        for o in side_ops:
            if o["kind"] in ("window", "atelier") and o["z0"] > 1.0 and rng.random() < 0.8:
                ln = min(rng.uniform(0.6, 1.7), o["z0"] - 0.1)
                m = (o["u0"] + o["u1"]) / 2
                w = min(1.3, (o["u1"] - o["u0"]) * 0.62)
                for c in ((m - w * 0.5, m + w * 0.5),) if o["u1"] - o["u0"] < 1.0 else ((o["u0"] - 0.1, m), (m, o["u1"] + 0.1)):
                    if free([q for q in occ if q is not o], side, c[0], c[1], o["z0"] - 0.1 - ln, o["z0"] - 0.1, 0.02):
                        decal(b, side, c[0], c[1], o["z0"] - 0.1 - ln, o["z0"] - 0.09, "D_Coulure_Fine__Noire", (rng.randrange(4), 4))
        ln = min(rng.uniform(1.3, 2.4), b["eave"] * 0.5)
        zt = b["eave"] - (0.02 if st == "1950" else 0.12)
        for s0, s1 in spans_libres(occ, L, zt - ln, zt, 0.5):
            decal(b, side, s0, s1, zt - ln, zt, "D_Coulure_Large")
        for s0, s1 in spans_libres(side_ops, L, zt - 0.4, zt, 0.5):      # au-dessus des fenêtres hautes : juste le haut
            if not any(a <= s0 + 0.01 and s1 - 0.01 <= c for a, c in spans_libres(occ, L, zt - ln, zt, 0.5)):
                decal(b, side, s0, s1, zt - 0.38, zt, "D_Coulure_Large", d=0.005)
        if relief:
            wall_marks(part, b, side, occ, rng)
        # Enduit tombé / rapiécé (à plat, sur les façades sans relief)
        count = 0 if relief else {"vieux": rng.randint(4, 8), "1900": rng.randint(2, 4), "1950": rng.randint(0, 2)}[st]
        for _ in range(count * 3):
            if count <= 0:
                break
            rx, rz = rng.uniform(0.25, 0.85), rng.uniform(0.18, 0.5)
            uc, zc = rng.uniform(0.3 + rx, max(0.31 + rx, L - 0.3 - rx)), rng.uniform(0.9 + rz, max(0.91 + rz, b["eave"] - 0.6 - rz))
            if not free(occ, side, uc - rx, uc + rx, zc - rz, zc + rz, 0.12):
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
                    if free(occ, side, ua, ub, z, z + 0.3, 0.05):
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
    relief_details(part, b, rng)
    facade_aging(part, b, rng)
    return part.finish()


# --------------------------------------------------------------------------------------------------------------
# Toits : tuile canal provençale (cf. docs/DA/Bible_DA.md, photo toits_bache)
#   Rangs de tuiles bombées en relief (les « couverts ») ; entre deux rangs, le dessous du toit fait les « courants »,
#   plus sombres. Chaque tuile s'évase vers l'égout : celle du dessus recouvre le haut de celle du dessous, ce qui
#   dessine le bout de chaque tuile à l'encrage. Tuiles lissées (smooth) : l'encrage trace leurs bords, pas leurs facettes.
# --------------------------------------------------------------------------------------------------------------
TILE_PITCH, TILE_LEN, TILE_STEP = 0.25, 0.40, 0.34      # espacement des rangs, longueur et pureau d'une tuile
TILE_R0, TILE_R1 = 0.088, 0.072                          # rayon côté égout et côté faîtage


def face_up(part, verts, mat, smooth=False):
    """Face orientée vers le haut (coques ouvertes, sans recalcul des normales)"""
    aire = sum(p.co.x * q.co.y - q.co.x * p.co.y for p, q in zip(verts, verts[1:] + verts[:1]))   # juste aussi pour un contour concave
    if aire < 0:
        verts = list(reversed(verts))
    return part.face(verts, mat, smooth)


def canal_tile(tp, P, u, s0, s1, r0, r1, mat, segs=4, twist=0.0, cap_top=False):
    """Tuile bombée posée sur le pan P(u, s) de s0 (côté égout, rayon r0) à s1 (rayon r1)"""
    b0, b1 = P(u, s0), P(u, s1)
    length = (b1 - b0).length
    ev = (b1 - b0).normalized()
    eu = (P(u + 0.1, s0) - b0).normalized()
    eu = (eu - ev * eu.dot(ev)).normalized()
    ev = (ev + eu * twist).normalized()          # tuile un peu de travers
    eu = (eu - ev * eu.dot(ev)).normalized()
    b1 = b0 + ev * length
    n = eu.cross(ev).normalized()
    if n.z < 0:     # repère direct avec la normale vers le haut
        n, eu = -n, -eu

    def ring(c, r):
        return [tp.v(c + (eu * math.cos(math.pi * k / segs) + n * math.sin(math.pi * k / segs)) * r) for k in range(segs + 1)]

    lo, hi = ring(b0, r0), ring(b1, r1)
    for k in range(segs):
        tp.face([lo[k], hi[k], hi[k + 1], lo[k + 1]], mat, smooth=True)
    # Bout de la tuile côté égout (face tournée vers le bas de la pente), sommets à part pour garder le lissage
    tp.face([tp.v(b0 + (eu * math.cos(math.pi * k / segs) + n * math.sin(math.pi * k / segs)) * r0) for k in range(segs + 1)], mat)
    if cap_top:
        tp.face([tp.v(b1 + (eu * math.cos(math.pi * k / segs) + n * math.sin(math.pi * k / segs)) * r1) for k in reversed(range(segs + 1))], mat)


def tile_palette(b, rng, repairs):
    """Teinte de chaque tuile : vieilles de toutes les nuances, lichen par plaques, tuiles neuves des réparations"""
    weights = {"Tuile_Vieille": 4.0, "Tuile_Sombre": 2.0, "Tuile_Delavee": 2.0, "Tuile": 1.5}
    weights[b.get("tuile", "Tuile")] += 2.0
    names, w = list(weights), list(weights.values())
    seed = rng.uniform(0, 100)

    def pick(u, s):
        for u0, u1, s0, s1 in repairs:
            if u0 <= u <= u1 and s0 <= s <= s1 and rng.random() < 0.85:
                return "Tuile_Neuve"
        if rng.random() < 0.025:
            return "Tuile_Neuve"        # tuiles changées une à une
        if noise.noise(Vector((u * 0.5 + seed, s * 0.5, seed))) > 0.3 and rng.random() < 0.7:
            return "Tuile_Lichen"
        return rng.choices(names, w)[0]
    return pick


def tile_pane(tp, rng, P, Lu, Ls, pick, holes=()):
    """Rangs de tuiles sur un pan : u en travers (0..Lu), s le long de la pente depuis l'égout (0..Ls)"""
    n = max(1, int(Lu / TILE_PITCH))
    pad = (Lu - n * TILE_PITCH) / 2
    for k in range(n):
        u = pad + (k + 0.5) * TILE_PITCH
        s = -0.05 - rng.uniform(0.0, 0.03)
        while s < Ls - 0.06:
            s1 = min(s + TILE_LEN, Ls + 0.03)
            hole = any(hu0 - 0.12 <= u <= hu1 + 0.12 and s < hs1 and s1 > hs0 for hu0, hu1, hs0, hs1 in holes)
            if not hole and rng.random() > 0.012:       # quelques tuiles manquantes : le courant apparaît
                f = rng.uniform(0.94, 1.06)
                canal_tile(tp, P, u + rng.uniform(-0.012, 0.012), s, s1, TILE_R0 * f, TILE_R1 * f, pick(u, s),
                           twist=rng.uniform(-0.04, 0.04), cap_top=s1 >= Ls)
            s += TILE_STEP * rng.uniform(0.95, 1.05)


def random_repairs(rng, Lu, Ls):
    """Zones de tuiles neuves (réparations), en coordonnées du pan"""
    out = []
    for _ in range(rng.choice((0, 1, 1, 2))):
        w, h = rng.uniform(0.8, 2.2), rng.uniform(0.7, 1.8)
        u0, s0 = rng.uniform(0.2, max(0.3, Lu - w - 0.2)), rng.uniform(0.0, max(0.1, Ls - h))
        out.append((u0, u0 + w, s0, s0 + h))
    return out


def rive_mortar(part, P, Lu, Ls):
    """Rives scellées au mortier (bords latéraux du pan)"""
    for a, c in ((0.0, 0.13), (Lu - 0.13, Lu)):
        part.prism([P(a, -0.05), P(c, -0.05), P(c, Ls), P(a, Ls)], (0, 0, 0.1), "Mortier")


def velux(part, P, uc, sc, w=0.78, h=0.98):
    """Châssis de toit : cadre gris foncé et vitre, posés sur le pan (les tuiles sont retirées dessous)"""
    part.prism([P(uc - w / 2, sc - h / 2), P(uc + w / 2, sc - h / 2), P(uc + w / 2, sc + h / 2), P(uc - w / 2, sc + h / 2)],
               (0, 0, 0.13), "Velux_Cadre")
    g = [P(uc - w / 2 + 0.07, sc - h / 2 + 0.07), P(uc + w / 2 - 0.07, sc - h / 2 + 0.07),
         P(uc + w / 2 - 0.07, sc + h / 2 - 0.07), P(uc - w / 2 + 0.07, sc + h / 2 - 0.07)]
    part.prism([p + Vector((0, 0, 0.13)) for p in g], (0, 0, 0.008), "Vitre")
    return (uc - w / 2, uc + w / 2, sc - h / 2, sc + h / 2)


def coussin(part, M, c, lx, ly, h, rng, mat="Sac_Gravats", bande="Sac_Bande"):
    """Sac plein couché : ventre rond, bouts pincés et cousus, affaissé d'un côté"""
    M = Matrix.Translation(c) @ M
    tasse, rings = rng.uniform(-0.2, 0.2), []
    for t in (-1.0, -0.93, -0.75, -0.4, 0.12, 0.42, 0.75, 0.93, 1.0):
        k = max(0.0, 1 - abs(t) ** 2.6)
        w, z = ly * (0.80 + 0.20 * k), h * (0.16 + 0.84 * k ** 0.6) * (1 + tasse * t)
        if abs(t) == 1:
            z = h * 0.10                                       # couture plate
        rings.append([part.v(M @ Vector((t * lx, a * w, b * z + (0 if b else 0.002)))) for a, b in
                      ((-0.86, 0), (0.86, 0), (1.0, 0.38), (0.82, 0.80), (0.35, 1.0), (-0.35, 1.0), (-0.82, 0.80), (-1.0, 0.38))])
    for i, (a, b) in enumerate(zip(rings, rings[1:])):
        for q in range(8):
            part.face([a[q], a[(q + 1) % 8], b[(q + 1) % 8], b[q]], bande if bande and i == 4 else mat, smooth=True)
    part.face(list(reversed(rings[0])), mat)
    part.face(rings[-1], mat)


def sac(part, rng, c, eu, ev, size=1.0):
    """Sac de gravats blanc à bande jaune, posé à plat, tourné au hasard"""
    a = rng.uniform(-0.6, 0.6)
    ex = (eu * math.cos(a) + ev * math.sin(a)).normalized()
    ey = (ev * math.cos(a) - eu * math.sin(a)).normalized()
    coussin(part, Matrix((ex, ey, ex.cross(ey))).transposed().to_4x4(), c, 0.27 * size, 0.18 * size, 0.15 * size, rng)


def bache(tp, part, rng, P, u0, u1, s0, s1):
    """Bâche noire posée sur les tuiles, bosselée, retombant sur ses bords, tenue par des sacs de gravats"""
    nu, ns = max(2, int((u1 - u0) / 0.3)), max(2, int((s1 - s0) / 0.3))
    seed = rng.uniform(0, 50)
    grid = []
    for i in range(nu + 1):
        row = []
        for j in range(ns + 1):
            u, s = u0 + (u1 - u0) * i / nu, s0 + (s1 - s0) * j / ns
            edge = min(i, nu - i, j, ns - j)
            h = 0.105 if edge == 0 else 0.18 + 0.04 * noise.noise(Vector((u * 0.9 + seed, s * 0.9, seed)))
            row.append(tp.v(P(u, s) + Vector((0, 0, h))))
        grid.append(row)
    for i in range(nu):
        for j in range(ns):
            face_up(tp, [grid[i][j], grid[i + 1][j], grid[i + 1][j + 1], grid[i][j + 1]], "Bache_Noire", smooth=True)
    eu = (P(u0 + 0.1, s0) - P(u0, s0)).normalized()
    ev = (P(u0, s0 + 0.1) - P(u0, s0)).normalized()
    # Sacs sur les bords (là où le vent soulève) et quelques-uns au milieu
    u = u0 + rng.uniform(0.2, 0.5)
    while u < u1 - 0.2:
        for s in (s0 + 0.12, s1 - 0.12):
            if rng.random() < 0.65:
                sac(part, rng, P(u + rng.uniform(-0.15, 0.15), s + rng.uniform(-0.1, 0.12)) + Vector((0, 0, 0.1)), eu, ev)
        u += rng.uniform(0.7, 1.1)
    s = s0 + 0.6
    while s < s1 - 0.4:
        for uu in (u0 + 0.12, u1 - 0.12):
            if rng.random() < 0.55:
                sac(part, rng, P(uu + rng.uniform(-0.1, 0.12), s + rng.uniform(-0.15, 0.15)) + Vector((0, 0, 0.1)), eu, ev)
        s += rng.uniform(0.7, 1.1)
    for _ in range(rng.randint(1, 3)):
        sac(part, rng, P(rng.uniform(u0 + 0.5, u1 - 0.5), rng.uniform(s0 + 0.5, s1 - 0.5)) + Vector((0, 0, 0.2)), eu, ev, 0.9)


RESERVED = []       # emplacements de façade déjà pris par un décor posé plus tard (enseigne, lampadaire) : (b, côté, u0, u1, z0, z1)
RAIN_PIPES = []     # descentes d'eau à poser au bout des gouttières : (b, côté, u, z de la gouttière, débord)
CHIMNEY_TOP = {}    # hauteur du haut de chaque cheminée (antenne sanglée dessus)


def gutter(part, b, side, a, c, out, zg):
    """Gouttière pendante en zinc le long d'un égout (de a à c), fonds aux deux bouts, crochets ; une descente d'eau
    à chaque bout (sauf contre un voisin), décalée si une ouverture est dessous"""
    mat = "Zinc" if b["style"] != "vieux" else "Zinc_Vieux"
    part.cyl(a, c, 0.065, mat, segs=6)
    for p in (a, c):
        part.cyl(p, p + (c - a).normalized() * (0.004 if p is a else -0.004), 0.072, mat, segs=6)
    L = side_len(b, side)
    for k in range(int((c - a).length / 0.7) + 1):
        h = a.lerp(c, min(1.0, k * 0.7 / max(0.01, (c - a).length)))
        part.box(h - Vector((0.012, 0.012, 0.08)), h + Vector((0.012, 0.012, -0.05)), "Metal")
    for u in ((0.25, L - 0.25) if L > 4.5 else (L - 0.25,)):
        RAIN_PIPES.append((b, side, u, zg, out))


def eave_trim(part, b, rng, wall_pt, out_dir, along, L, eave, under_z, style):
    """Génoise (rangs de tuiles en encorbellement noyés dans le mortier, bouts de tuiles visibles) ou chevrons de bois"""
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
            abox(wall_pt + along * -0.02 + Vector((0, 0, z0)), wall_pt + along * (L + 0.02) + out_dir * (out - 0.04) + Vector((0, 0, z1)), "Mortier")
            u, zc = 0.1 + 0.11 * (k % 2), (z0 + z1) / 2
            while u < L - 0.05:   # bouts de tuiles du rang, décalés d'un rang à l'autre
                c = wall_pt + along * u + out_dir * (out - 0.06) + Vector((0, 0, zc))
                part.cyl(c, c + out_dir * 0.06, 0.055, rng.choice(("Genoise", "Tuile_Vieille", "Tuile_Sombre")), segs=6)
                u += 0.22


def build_gable_roof(b, coll):
    """Deux pans (faîtage selon Y) en tuile canal, faîtage et rives au mortier, génoise ou chevrons, gouttières"""
    part = Part(f"{b['name']}_Toit", coll)
    tp = Part(f"{b['name']}_Tuiles", coll)
    rng = random.Random(b["name"] + "/toit")
    x0, x1, y0, y1, eave, ridge = b["x0"], b["x1"], b["y0"], b["y1"], b["eave"], b["roof"][1]
    ov, ovg, t = (0.45 if b.get("eaves") == "chevrons" else 0.35), 0.25, 0.16
    xc = (x0 + x1) / 2
    s = (ridge - eave) / (xc - x0)
    lift = t * math.sqrt(1 + s * s)

    def zu(x):
        return eave + s * (xc - abs(x - xc) - x0)

    mit = b.get("mitoyen", {})
    ya, yb = y0 - (0.02 if "-y" in mit else ovg), y1 + (0.02 if "+y" in mit else ovg)   # pas de débord contre un voisin
    Lu = yb - ya
    for sign in (-1, 1):
        eave_side = "-x" if sign < 0 else "+x"
        ov_s = 0.02 if eave_side in mit else ov
        xe = xc + sign * (xc - x0 + ov_s)
        bottom = [Vector((xe, ya, zu(xe))), Vector((xc, ya, ridge)), Vector((xc, yb, ridge)), Vector((xe, yb, zu(xe)))]
        top = [p + Vector((0, 0, lift)) for p in bottom]
        vb, vt = [part.v(p) for p in bottom], [part.v(p) for p in top]
        part.face(vt, "Tuile_Courant")
        part.face(list(reversed(vb)), "Genoise")
        for i in range(4):
            j = (i + 1) % 4
            part.face([vb[i], vb[j], vt[j], vt[i]], "Tuile_Courant")
        Ls = math.hypot(xc - xe, ridge - zu(xe))

        def P(u, s_, xe=xe, Ls=Ls):
            x = xe + (xc - xe) * s_ / Ls
            return Vector((x, ya + u, zu(x) + lift))

        holes = [velux(part, P, uc, sc) for sg, uc, sc in b.get("velux", ()) if sg == sign]
        tile_pane(tp, rng, P, Lu, Ls - 0.1, tile_palette(b, rng, random_repairs(rng, Lu, Ls)), holes)
        rive_mortar(part, P, Lu, Ls)
        for sg, bu0, bu1, bs0, bs1 in b.get("bache", ()):
            if sg == sign:
                bache(tp, part, rng, P, bu0, bu1, bs0, bs1)
        xw = x0 if sign < 0 else x1
        if eave_side in mit:
            continue
        eave_trim(part, b, rng, Vector((xw, y0, 0)), Vector((sign, 0, 0)), Vector((0, 1, 0)), y1 - y0, eave, zu(xe),
                  b.get("eaves", "genoise3"))
        # Gouttière en zinc sur tous les égouts, descente d'eau à chaque bout
        gutter(part, b, eave_side, Vector((xe - sign * 0.06, ya, zu(xe) - 0.05)), Vector((xe - sign * 0.06, yb, zu(xe) - 0.05)),
               ov_s - 0.06, zu(xe) - 0.05)
    # Faîtage : grosses tuiles bombées scellées au mortier
    zr = ridge + lift
    for sg in (-1, 1):
        part.box((xc + sg * 0.08 - 0.06, ya - 0.02, zr - 0.06), (xc + sg * 0.08 + 0.06, yb + 0.02, zr + 0.05), "Mortier")

    def PR(u, s_):
        return Vector((xc + u, ya - 0.03 + s_, zr + 0.01))
    u = 0.0
    while u < Lu + 0.04:
        u1 = min(u + 0.46, Lu + 0.06)
        canal_tile(tp, PR, 0.0, u, u1, 0.15, 0.13, rng.choice(("Tuile_Vieille", "Tuile_Sombre", "Tuile_Delavee", "Tuile_Lichen")),
                   segs=5, twist=rng.uniform(-0.03, 0.03), cap_top=u1 >= Lu)
        u += 0.4
    if b.get("chimney"):
        cx, cy = b["chimney"]
        zb = zu(cx)
        CHIMNEY_TOP[b["name"]] = ridge + 0.98
        part.box((cx - 0.33, cy - 0.42, zb), (cx + 0.33, cy + 0.42, ridge + 0.9), b["facade"])
        part.box((cx - 0.38, cy - 0.47, zb + lift - 0.05), (cx + 0.38, cy + 0.47, zb + lift + 0.12), "Mortier")   # solin
        part.box((cx - 0.4, cy - 0.5, ridge + 0.9), (cx + 0.4, cy + 0.5, ridge + 0.98), "Pierre")
        for dy in (-0.2, 0.2):  # deux tuiles posées en chapeau
            part.box((cx - 0.3, cy + dy - 0.09, ridge + 0.98), (cx + 0.3, cy + dy + 0.09, ridge + 1.15), "Tuile_Vieille")
    tp.finish(recalc=False)
    return part.finish()


def build_shed_roof(b, coll):
    """Toit à un pan (appentis) en tuile canal, bas côté `low`, monte de `rise` ; remplit les pignons et le haut du mur arrière"""
    part = Part(f"{b['name']}_Toit", coll)
    tp = Part(f"{b['name']}_Tuiles", coll)
    rng = random.Random(b["name"] + "/toit")
    _, low, rise = b["roof"]
    o, t, n, L = side_frame(b, low)
    D = (b["y1"] - b["y0"]) if low in ("-y", "+y") else (b["x1"] - b["x0"])
    inward = -n
    e = b["eave"]
    s = rise / D
    ov, ovs, th = (0.45 if b.get("eaves") == "chevrons" else 0.38), 0.18, 0.16
    mit = b.get("mitoyen", {})
    i_low = SIDES.index(low)
    ovs0 = 0.02 if SIDES[i_low - 1] in mit else ovs           # extrémité u = 0 du pan
    ovs1 = 0.02 if SIDES[(i_low + 1) % 4] in mit else ovs     # extrémité u = L
    if low in mit:
        ov = 0.02
    lift = th * math.sqrt(1 + s * s)
    sq = math.sqrt(1 + s * s)

    def Pw(u, v, dz=0.0):
        return o + t * u + inward * v + Vector((0, 0, e + s * v + dz))

    bot = [Pw(-ovs0, -ov), Pw(L + ovs1, -ov), Pw(L + ovs1, D + 0.12), Pw(-ovs0, D + 0.12)]
    part.prism(bot, (0, 0, lift), "Tuile_Courant")
    Lu, Ls = L + ovs0 + ovs1, (D + 0.12 + ov) * sq

    def P(u, s_):
        return Pw(-ovs0 + u, -ov + s_ / sq, lift)

    holes = [velux(part, P, uc, sc) for _, uc, sc in b.get("velux", ())]
    tile_pane(tp, rng, P, Lu, Ls, tile_palette(b, rng, random_repairs(rng, Lu, Ls)), holes)
    rive_mortar(part, P, Lu, Ls)
    for _, bu0, bu1, bs0, bs1 in b.get("bache", ()):
        bache(tp, part, rng, P, bu0, bu1, bs0, bs1)
    # Pignons latéraux et haut du mur arrière, à l'enduit de la façade
    wall = 0.25
    for u, du in ((0.0, wall), (L, -wall)):
        part.prism([Pw(u, 0), Pw(u, D, 0), Pw(u, D, 0) - Vector((0, 0, rise))], t * du, b["facade"])
    hb = [o + inward * D + Vector((0, 0, e)), o + t * L + inward * D + Vector((0, 0, e)),
          o + t * L + inward * D + Vector((0, 0, e + rise)), o + inward * D + Vector((0, 0, e + rise))]
    part.prism(hb, inward * -wall, b["facade"])
    # Haut du pan scellé contre le mur
    part.prism([P(0, Ls - 0.12), P(Lu, Ls - 0.12), P(Lu, Ls + 0.02), P(0, Ls + 0.02)], (0, 0, 0.14), "Mortier")
    if low not in mit:
        eave_trim(part, b, rng, o, n, t, L, e, e - s * ov, b.get("eaves", "genoise2"))
        g = Pw(0, -ov + 0.06, -0.05)
        gutter(part, b, low, g - t * ovs0, g + t * (L + ovs1), ov - 0.06, g.z)
    if b.get("chimney"):    # conduit maçonné qui sort du pan, chapeau de tuiles
        cx, cy = b["chimney"]
        zb = roof_z(b, cx, cy) - 0.25
        top = zb + 1.15
        part.box((cx - 0.3, cy - 0.38, zb), (cx + 0.3, cy + 0.38, top), b["facade"])
        part.box((cx - 0.35, cy - 0.43, zb + 0.2), (cx + 0.35, cy + 0.43, zb + 0.32), "Mortier")   # solin
        part.box((cx - 0.36, cy - 0.44, top), (cx + 0.36, cy + 0.44, top + 0.08), "Pierre")
        for dy in (-0.18, 0.18):
            part.box((cx - 0.27, cy + dy - 0.09, top + 0.08), (cx + 0.27, cy + dy + 0.09, top + 0.24), "Tuile_Vieille")
        CHIMNEY_TOP[b["name"]] = top + 0.08
    tp.finish(recalc=False)
    return part.finish()


def roof_z(b, x, y):
    """Hauteur du dessus des tuiles en (x, y) (antennes, câbles posés sur le toit)"""
    e, roof = b["eave"], b["roof"]
    if roof[0] == "gable":
        xc = (b["x0"] + b["x1"]) / 2
        s = (roof[1] - e) / (xc - b["x0"])
        return e + s * (xc - abs(x - xc) - b["x0"]) + 0.16 * math.sqrt(1 + s * s) + 0.08
    if roof[0] == "shed":
        _, low, rise = roof
        o, t, n, L = side_frame(b, low)
        D = (b["y1"] - b["y0"]) if low in ("-y", "+y") else (b["x1"] - b["x0"])
        v = (Vector((x, y, 0)) - o).dot(-n)
        return e + rise / D * v + 0.16 * math.sqrt(1 + (rise / D) ** 2) + 0.08
    return e


def frac(b, fx, fy):
    """Point de l'emprise en fractions (0..1) : suit le bâtiment quand on le déplace ou l'agrandit"""
    return b["x0"] + (b["x1"] - b["x0"]) * fx, b["y0"] + (b["y1"] - b["y0"]) * fy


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
     shutter="Volet_Bleu_Passe", chimney=(18.4, 13.5), balcon=False, velux=[(-1, 4.2, 2.6), (-1, 8.1, 3.4)])
bldg("Maison_BasDroite", -21.04, -9.86, 5.31, 16.86, 5.82, "vieux", "Enduit_Sable", ["+x"], ("gable", 6.9),
     ground=[op(W, "+x", 1.5, 2.2, 1.0, 1.85, grille=True), op(D_, "+x", 3.8, 4.95, 0.0, 2.6, arch=True),
             op(M, "+x", 7.0, 8.5, 0.0, 2.3), op(W, "+x", 9.6, 10.25, 1.05, 1.85, grille=True)],
     chimney=(-18.2, 8.2))
# Rue du haut (chantier)
bldg("Maison_HautGauche", 8.45, 16.55, -23.38, -11.84, 5.82, "vieux", "Crepi_Ocre", ["-x", "-y"], ("gable", 6.9),
     ground=[op(W, "-x", 1.8, 2.5, 1.0, 1.85, grille=True), op(D_, "-x", 4.9, 6.05, 0.0, 2.6, arch=True),
             op(W, "-x", 7.8, 8.5, 1.0, 1.85, grille=True), op(M, "-x", 9.5, 10.6, 0.0, 2.2),
             op(G, "-y", 1.4, 3.9, 0.0, 2.5), op(W, "-y", 6.4, 7.1, 1.0, 1.85, grille=True)],
     chimney=(14.9, -20.5), velux=[(-1, 7.6, 3.0)], bache=[(-1, 2.0, 5.6, 1.4, 4.0)])
bldg("Immeuble_Gauche", 16.60, 27.78, -13.43, -1.88, 10.18, "1900", "Enduit_Rose_Passe", ["-x"], ("gable", 12.2),
     ground=[op(W, "-x", 1.3, 2.2, 0.9, 2.7, grille=True), op(W, "-x", 3.0, 3.9, 0.9, 2.7, grille=True),
             op(D_, "-x", 5.15, 6.4, 0.0, 3.0), op(W, "-x", 7.6, 8.5, 0.9, 2.7, grille=True),
             op(W, "-x", 9.3, 10.2, 0.9, 2.7, grille=True)],
     shutter="Volet_Vert_Passe", chimney=(25.0, -4.5), velux=[(-1, 3.5, 3.2), (-1, 9.4, 3.2)])
bldg("Bar_Droite", -11.99, -7.66, -13.32, -6.12, 3.72, "vieux", "Enduit_Sable", ["+x"], ("gable", 4.4),
     ground=[op(S, "+x", 0.8, 2.6, 0.0, 2.35), op(D_, "+x", 3.15, 4.05, 0.0, 2.3), op(W, "+x", 5.6, 6.5, 1.0, 2.0, grille=True)],
     eaves="genoise2", bache=[(1, 1.6, 4.6, 0.3, 1.9)])
bldg("Boutique_ButDroite", -11.99, -8.70, -5.99, -2.70, 3.64, "vieux", "Enduit_Gris", ["+x"], ("shed", "+x", 0.8),
     ground=[op(S, "+x", 0.4, 2.9, 0.0, 2.68)], cote_terrain=True,
     chimney=(-10.1, -3.15), bache=[(1, 0.3, 1.9, 0.35, 2.3)])   # le seul toit bien vu de la caméra : travaux dessus
bldg("Atelier_Droite", -16.92, -12.12, -13.66, -6.86, 3.93, "vieux", "Crepi_Ocre", ["-x"], ("shed", "-x", 0.9),
     ground=[op(G, "-x", 2.0, 5.0, 0.0, 2.6), op(W, "-x", 6.0, 6.7, 1.1, 1.9, grille=True)])
bldg("Entrepot_Droite", -18.10, -12.05, -6.84, -1.41, 5.19, "1900", "Enduit_Gris", ["-x"], ("shed", "-x", 0.9),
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
         shutter=random.Random(i).choice(("Volet_Gris_Passe", "Volet_Vert_Passe", "Volet_Bleu_Passe")),
         hors_champ=True)   # aucune caméra du jeu ne voit la rangée du fond (analyse des profils) : pas exportée

# --------------------------------------------------------------------------------------------------------------
# Repères : ce que tu modifies à la main dans Blender (mode d'emploi dans Blender/README.md)
#   Chaque bâtiment a une boîte en fil de fer qui porte son nom (son volume : emprise et hauteur sous le toit ; ses
#   réglages sont dans ses propriétés personnalisées). Chaque ouverture est une boîte collée au mur, enfant du
#   bâtiment (pivot en bas au milieu, X le long du mur) ; la cheminée est un petit repère. On déplace, duplique
#   (Maj+D), agrandit les repères, puis on relance ce script : murs, trous, détails et toits sont reconstruits autour.
#   Premier lancement : repères créés d'après les définitions ci-dessus. Ensuite ce sont eux qui font foi.
# --------------------------------------------------------------------------------------------------------------
REPORT = []    # avertissements de la construction (aussi écrits dans le texte « Impasse_rapport » du .blend)


def report(msg):
    REPORT.append(msg)
    print("[build_impasse] " + msg)


KIND_FR = {"window": "Fenetre", "door": "Porte", "shop": "Vitrine", "garage": "Garage", "muree": "Muree", "atelier": "Verriere"}
FR_KIND = {v: k for k, v in KIND_FR.items()}
OPENING_GEOM = ("kind", "side", "u0", "u1", "z0", "z1")
BUILDING_GEOM = ("name", "x0", "x1", "y0", "y1", "eave", "openings", "chimney", "mitoyen", "repeint", "reliefs", "coll")
MARKER_COLORS = {"batiment": (1.0, 0.55, 0.1, 1.0), "ouverture": (0.2, 0.75, 1.0, 1.0), "cheminee": (1.0, 0.25, 0.25, 1.0)}


def opening_key(o):
    return (SIDES.index(o["side"]), round(o["z0"], 3), round(o["u0"], 3))


def set_props(obj, d):
    for k, v in d.items():
        obj[k] = v if isinstance(v, (bool, int, float, str)) else "json:" + json.dumps(v)


def get_props(obj):
    out = {}
    for k in obj.keys():
        if k in ("repere", "type") or k.startswith("_"):
            continue
        v = obj[k]
        if isinstance(v, str) and v.startswith("json:"):
            v = json.loads(v[5:])
        elif hasattr(v, "to_list"):
            v = v.to_list()
        out[k] = v
    return out


def box_verts(x0, x1, y0, y1, z0, z1):
    return [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0), (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)]


def marker(name, coll, verts, matrix, kind, parent=None):
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    obj = bpy.data.objects.new(name, me)
    coll.objects.link(obj)
    obj.display_type = "WIRE"
    obj.show_in_front = True
    obj.hide_render = True
    obj.color = MARKER_COLORS[kind]
    obj["repere"] = kind
    if parent is not None:
        obj.parent = parent
        obj.matrix_parent_inverse = parent.matrix_world.inverted()
    obj.matrix_world = matrix
    return obj


def create_markers(b, coll):
    x0, x1, y0, y1, e = b["x0"], b["x1"], b["y0"], b["y1"], b["eave"]
    cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
    vol = marker(b["name"], coll, box_verts(x0 - cx, x1 - cx, y0 - cy, y1 - cy, 0.0, e), Matrix.Translation((cx, cy, 0.0)), "batiment")
    set_props(vol, {k: v for k, v in b.items() if k not in BUILDING_GEOM})
    bpy.context.view_layer.update()
    for i, o in enumerate(b["openings"]):
        _, t, _, _ = side_frame(b, o["side"])
        w, h = o["u1"] - o["u0"], o["z1"] - o["z0"]
        base = sp(b, o["side"], (o["u0"] + o["u1"]) / 2, o["z0"])
        m = marker(f"{b['name']}.{KIND_FR[o['kind']]}.{i + 1:02d}", coll, box_verts(-w / 2, w / 2, -0.1, 0.1, 0.0, h),
                   Matrix.Translation(base) @ Matrix.Rotation(math.atan2(t.y, t.x), 4, "Z"), "ouverture", parent=vol)
        m["type"] = KIND_FR[o["kind"]]
        set_props(m, {k: v for k, v in o.items() if k not in OPENING_GEOM})
    if b.get("chimney"):
        hx, hy = b["chimney"]
        top = (b["roof"][1] if b["roof"][0] == "gable" else e + 1.0) + 0.9
        marker(f"{b['name']}.Cheminee", coll, box_verts(-0.33, 0.33, -0.42, 0.42, e, top), Matrix.Translation((hx, hy, 0.0)),
               "cheminee", parent=vol)


def world_verts(obj):
    return [obj.matrix_world @ v.co for v in obj.data.vertices]


def read_markers():
    """Bâtiments relus dans les repères (None s'il n'y en a pas encore)"""
    vols = sorted((o for o in scene.objects if o.get("repere") == "batiment" and o.type == "MESH"), key=lambda o: o.name)
    if not vols:
        return None
    out = []
    for o in vols:
        ws = world_verts(o)
        b = get_props(o)
        b.update(name=o.name, coll=o.users_collection[0].name, openings=[],
                 x0=round(min(v.x for v in ws), 4), x1=round(max(v.x for v in ws), 4),
                 y0=round(min(v.y for v in ws), 4), y1=round(max(v.y for v in ws), 4), eave=round(max(v.z for v in ws), 4))
        out.append(b)
    for m in sorted((o for o in scene.objects if o.get("repere") in ("ouverture", "cheminee") and o.type == "MESH"),
                    key=lambda o: o.name):
        ws = world_verts(m)
        c = sum(ws, Vector()) / len(ws)
        if m["repere"] == "cheminee":
            host = next((b for b in out if b["x0"] <= c.x <= b["x1"] and b["y0"] <= c.y <= b["y1"]), None)
            if host is None:
                report(f"Cheminée {m.name} hors de tout bâtiment : ignorée")
            else:
                host["chimney"] = (round(c.x, 4), round(c.y, 4))
            continue
        best = None    # mur le plus proche ; à égalité (murs mitoyens), le bâtiment parent du repère
        parent = m.parent.name if m.parent else None
        for b in out:
            for side in SIDES:
                org, t, n, L = side_frame(b, side)
                d, u = (c - org).dot(n), (c - org).dot(t)
                if -0.3 <= u <= L + 0.3 and abs(d) < 0.6:
                    score = abs(d) + (0.0 if 0 <= u <= L else 0.3) + (0.0 if b["name"] == parent else 0.01)
                    if best is None or score < best[0]:
                        best = (score, b, side)
        if best is None:
            report(f"Ouverture {m.name} loin de tout mur (plus de 60 cm) : ignorée")
            continue
        _, b, side = best
        org, t, n, L = side_frame(b, side)
        dd = (c - org).dot(n)
        if abs(dd) > 0.002:     # repère recollé sur son mur (mur déplacé en mode Édition, repère posé à main levée)
            m.matrix_world = Matrix.Translation(-n * dd) @ m.matrix_world
            bpy.context.view_layer.update()
            ws = world_verts(m)
        us = [(v - org).dot(t) for v in ws]
        o = dict(kind=FR_KIND.get(m.get("type"), "window"), side=side,
                 u0=round(max(0.0, min(us)), 4), u1=round(min(L, max(us)), 4),
                 z0=round(max(0.0, min(v.z for v in ws)), 4), z1=round(max(v.z for v in ws), 4))
        o.update(get_props(m))
        if o["u1"] - o["u0"] < 0.2 or o["z1"] - o["z0"] < 0.2:
            report(f"Ouverture {m.name} trop petite ou hors du mur : ignorée")
            continue
        b["openings"].append(o)
    for b in out:
        b["openings"].sort(key=opening_key)
        b["balcons"] = [(s_, max(0.1, u0), min(side_len(b, s_) - 0.1, u1), z) for s_, u0, u1, z in b.get("balcons", [])
                        if min(side_len(b, s_) - 0.1, u1) - max(0.1, u0) > 0.5]
    return out


def check_layout():
    """Mitoyennetés (toits sans débord contre un voisin) et bâtiments qui se rentrent dedans"""
    for b in BUILDINGS:
        b["mitoyen"] = {}
    for a in BUILDINGS:
        for c in BUILDINGS:
            if c is a:
                continue
            ox = min(a["x1"], c["x1"]) - max(a["x0"], c["x0"])
            oy = min(a["y1"], c["y1"]) - max(a["y0"], c["y0"])
            if ox > 0.02 and oy > 0.02 and a["name"] < c["name"]:
                report(f"{a['name']} et {c['name']} se rentrent dedans ({ox:.2f} x {oy:.2f} m)")
            gap = 0.7    # voisin à moins de 70 cm : mur mitoyen, pas de débord de toit ni de décor de ce côté
            if oy > 0.3:
                if -0.05 <= c["x0"] - a["x1"] < gap:
                    a["mitoyen"].setdefault("+x", c["name"])
                if -0.05 <= a["x0"] - c["x1"] < gap:
                    a["mitoyen"].setdefault("-x", c["name"])
            if ox > 0.3:
                if -0.05 <= c["y0"] - a["y1"] < gap:
                    a["mitoyen"].setdefault("+y", c["name"])
                if -0.05 <= a["y0"] - c["y1"] < gap:
                    a["mitoyen"].setdefault("-y", c["name"])


SCRIPT_VERSION = 2   # augmenter et ajouter une étape dans migrate_markers quand une retouche doit toucher les repères


def migrate_markers():
    """Met à jour les repères d'un .blend construit par une version précédente du script, sans toucher au reste de
    ce que tu as réglé (seules les propriétés citées ici changent)"""
    v = scene.get("impasse_version", 1)
    if v < 2:
        # Travaux de toiture, cheminée et antenne ramenés sur le toit de la boutique (le seul que la caméra voit bien)
        vol = next((o for o in scene.objects if o.get("repere") == "batiment" and o.name == "Boutique_ButDroite"), None)
        if vol is not None:
            vol["bache"] = "json:" + json.dumps([[1, 0.3, 1.9, 0.35, 2.3]])
            if not any(c.get("repere") == "cheminee" for c in vol.children):
                coll = vol.users_collection[0]
                marker("Boutique_ButDroite.Cheminee", coll, box_verts(-0.3, 0.3, -0.38, 0.38, 3.9, 5.3),
                       Matrix.Translation((-10.1, -3.15, 0.0)), "cheminee", parent=vol)
            print("[build_impasse] repères mis à jour (v2) : travaux sur le toit de la boutique")
    scene["impasse_version"] = SCRIPT_VERSION


c_bat = ensure_collection("Batiments", work)
if any(o.get("repere") for o in scene.objects):
    migrate_markers()
marked = read_markers()
if marked is None:
    for b in BUILDINGS:
        b["openings"] += b.pop("openings_extra", [])
        rng = random.Random(b["name"])
        {"vieux": gen_vieux, "1900": gen_1900, "1950": gen_1950}[b["style"]](b, rng)
        b["openings"].sort(key=opening_key)
        create_markers(b, ensure_collection(b["name"], c_bat))
        b["coll"] = b["name"]
    BUILDINGS.sort(key=lambda b: b["name"])
    scene["impasse_version"] = SCRIPT_VERSION
    print(f"[build_impasse] repères créés pour {len(BUILDINGS)} bâtiments")
else:
    BUILDINGS[:] = marked
    print(f"[build_impasse] {len(BUILDINGS)} bâtiments relus dans les repères")
B = {b["name"]: b for b in BUILDINGS}
check_layout()
if os.environ.get("IMPASSE_DUMP"):
    with open(os.environ["IMPASSE_DUMP"], "w") as f:
        json.dump([{k: v for k, v in b.items() if k != "coll"} for b in BUILDINGS], f, indent=1, sort_keys=True, default=str)

c_hors = bpy.data.collections.get("Hors champ (pas exporté)") or bpy.data.collections.new("Hors champ (pas exporté)")
if c_hors.name not in scene.collection.children:
    scene.collection.children.link(c_hors)
for b in BUILDINGS:
    # Hors champ : la géométrie va dans une collection à part, non exportée (les repères restent dans Batiments)
    coll = ensure_collection(b["name"] + " (hors champ)", c_hors) if b.get("hors_champ") else bpy.data.collections[b["coll"]]
    plan_relief(b)
    wall = build_body(b, coll)
    apply_relief(b, wall)
    build_details(b, coll)
    if b["roof"][0] == "gable":
        build_gable_roof(b, coll)
    elif b["roof"][0] == "shed":
        build_shed_roof(b, coll)
    for o in coll.objects:          # un clic dans la vue 3D attrape les repères, pas ce qui est regénéré
        if o.get("repere") is None:
            o.hide_select = True

# Toit-terrasse de la tour : acrotère, édicule d'ascenseur, ventilations (positions relatives à son emprise)
tour = B["Tour_Droite"]
part = Part("Tour_Droite_Toit", bpy.data.collections[tour["coll"]])
e = tour["eave"]
tx0, tx1, ty0, ty1 = tour["x0"], tour["x1"], tour["y0"], tour["y1"]
for mn, mx in (((tx0, ty0, e), (tx1, ty0 + 0.2, e + 0.6)), ((tx0, ty1 - 0.2, e), (tx1, ty1, e + 0.6)),
               ((tx0, ty0 + 0.2, e), (tx0 + 0.2, ty1 - 0.2, e + 0.6)), ((tx1 - 0.2, ty0 + 0.2, e), (tx1, ty1 - 0.2, e + 0.6))):
    part.box(mn, mx, "Beton_1950", bottom=False)
part.box((tx0 - 0.08, ty0 - 0.08, e + 0.6), (tx1 + 0.08, ty1 + 0.08, e + 0.66), "Encadrement")
part.box((tx0 + 0.2, ty0 + 0.2, e + 0.6), (tx1 - 0.2, ty1 - 0.2, e + 0.61), "Encadrement")  # recouvre la couvertine intérieure
ex0, ey0 = frac(tour, 0.2426, 0.2111)
ex1, ey1 = frac(tour, 0.5759, 0.5630)
part.box((ex0, ey0, e), (ex1, ey1, e + 2.6), "Beton_1950")
part.box((ex0 - 0.1, ey0 - 0.1, e + 2.6), (ex1 + 0.1, ey1 + 0.1, e + 2.7), "Encadrement")
part.box((ex1 - 1.3, ey1 - 0.02, e), (ex1 - 0.5, ey1 + 0.02, e + 2.1), "Porte_Metal")
for fx, fy in ((0.8315, 0.7667), (0.1222, 0.8407), (0.7944, 0.1759)):
    cx, cy = frac(tour, fx, fy)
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


def rain_pipe(b, side, u, zg, out):
    """Descente d'eau au bout d'une gouttière : naissance sous la gouttière, col de cygne qui revient au mur, tuyau
    collé à la façade jusqu'au dauphin. Décalée vers l'intérieur si une ouverture est dessous."""
    L = side_len(b, side)
    ops = b["openings"] + [dict(side=s_, u0=a, u1=c, z0=z0, z1=z1) for bb, s_, a, c, z0, z1 in RESERVED if bb is b]
    sgn = 1 if u < L / 2 else -1
    for k in range(int(L / 0.15)):
        uu = u + sgn * 0.15 * k
        if 0.15 <= uu <= L - 0.15 and free(ops, side, uu - 0.09, uu + 0.09, 0.0, zg, 0.05):
            break
    else:
        report(f"Descente d'eau de {b['name']} {side} : pas de place sous la gouttière, pas posée")
        return
    mat = "Zinc" if b["style"] != "vieux" else ("PVC" if random.Random(b["name"] + side).random() < 0.5 else "Zinc_Vieux")
    g = sp(b, side, uu, zg - 0.06, out)
    tu.cyl(g, g - Vector((0, 0, 0.12)), 0.045, mat, segs=8, r1=0.04)                          # naissance
    tu.tube([g - Vector((0, 0, 0.12)), sp(b, side, uu, zg - 0.3, out * 0.55), sp(b, side, uu, zg - 0.48, 0.1),
             sp(b, side, uu, zg - 0.62, 0.1)], 0.04, mat, segs=8)                             # col de cygne
    downpipe(b, side, uu, zg - 0.27, mat)


# Décors de façade posés plus loin, dans le champ de la caméra : leur place est retenue avant les descentes d'eau
ENSEIGNE = (B["Bat_ButGauche"], "-x", -1.0)        # bâtiment, côté, y visé
LAMPE_CHAMP = (B["Bat_ButDroite"], "+x", 0.55, 4.25)


def enseigne_u(b, side, y_target):
    org, t, n, L = side_frame(b, side)
    return min(L - 0.3, max(0.3, (Vector((0, y_target, 0)) - org).dot(t)))


_u = enseigne_u(*ENSEIGNE)
RESERVED.append((ENSEIGNE[0], ENSEIGNE[1], _u - 0.2, _u + 0.2, 0.0, 99.0))
RESERVED.append((LAMPE_CHAMP[0], LAMPE_CHAMP[1], LAMPE_CHAMP[2] - 0.5, LAMPE_CHAMP[2] + 0.3, 0.0, 99.0))
for args in RAIN_PIPES:
    rain_pipe(*args)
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
ANCHORS = []   # (point, description) : chaque câble doit s'accrocher à quelque chose (vérifié en fin de script)


def anchor(p, label):
    ANCHORS.append((Vector(p), label))


def iron_bracket(b, side, u, z, out=0.24):
    """Équerre en fer scellée dans le mur (platine, bras, jambe de force), rouille qui coule dessous.
    Renvoie les points où posent les câbles du faisceau, du mur vers le bout du bras."""
    side_box(cab, b, side, u - 0.018, u + 0.018, z - 0.17, z + 0.02, 0.0, 0.02, "Fer")
    side_box(cab, b, side, u - 0.012, u + 0.012, z - 0.012, z + 0.012, 0.0, out, "Fer")
    cab.tube([sp(b, side, u, z - 0.15, 0.02), sp(b, side, u, z - 0.01, out * 0.7)], 0.008, "Fer", segs=4)
    side_box(cab, b, side, u - 0.012, u + 0.012, z + 0.012, z + 0.05, out - 0.02, out, "Fer")      # butée en bout de bras
    ln = 0.15 + 0.3 * random.Random(f"{b['name']}{side}{u:.2f}").random()
    side_prism(cab, b, side, [(u - 0.014, z - 0.17), (u + 0.014, z - 0.17), (u + 0.005, z - 0.17 - ln), (u - 0.005, z - 0.17 - ln)],
               0.0, 0.004, "Rouille")
    anchor(sp(b, side, u, z - 0.08, 0.0), f"{b['name']} {side} équerre u={u:.2f} z={z:.2f}")
    return [sp(b, side, u, z + 0.012 + R, out - 0.05 - 0.035 * k) for k in range(4)]


def free_u(b, side, u, z, lo, hi):
    """Abscisse libre près de u pour sceller une équerre (pas dans une ouverture)"""
    ops = b["openings"] + b.get("reliefs", [])
    for k in range(30):
        for uu in (u + 0.1 * k, u - 0.1 * k):
            if lo <= uu <= hi and free(ops, side, uu - 0.04, uu + 0.04, z - 0.2, z + 0.06, 0.04):
                return uu
    return None


def gaine(points, r=0.016):
    """Gaine noire annelée (câble qui plonge dans un boîtier)"""
    cab.tube(points, r, "Gaine", segs=6)
    for p, q in zip(points, points[1:]):
        L = (q - p).length
        for i in range(1, int(L / 0.05)):
            c = p.lerp(q, i * 0.05 / L)
            d = (q - p).normalized() * 0.008
            cab.cyl(c - d, c + d, r * 1.25, "Gaine", segs=6)


def coffret(b, side, u, z, w=0.36, h=0.5):
    side_box(cab, b, side, u - w / 2, u + w / 2, z, z + h, 0.0, 0.16, "Coffret")
    side_box(cab, b, side, u - w / 2 + 0.03, u + w / 2 - 0.03, z + 0.04, z + h - 0.04, 0.16, 0.17, "Coffret")
    decal(b, side, u - w * 0.6, u + w * 0.6, z - 0.75, z, "D_Coulure_Fine__Rouille", (int(u * 10) % 4, 4))
    anchor(sp(b, side, u, z + h / 2, 0.0), f"{b['name']} {side} boîtier u={u:.2f}")


def facade_cables(b, side, z, u0, u1, rng, n=2, drop=None, coil=True):
    """Faisceau de câbles noirs et blancs posé sur des équerres en fer, qui pend en arc entre elles ; il part d'un
    boîtier (ou de la descente drop = (u, z du boîtier)), finit dans un autre, bouts coupés qui pendouillent"""
    if b.get("hors_champ"):
        return
    L = side_len(b, side)
    u0, u1 = max(0.3, u0), min(L - 0.3, u1)
    if u1 - u0 < 1.0:
        report(f"Câbles de {b['name']} {side} : façade trop courte, pas posés")
        return
    us, u = [], u0
    while u < u1 - 0.8:
        uu = free_u(b, side, u, z, u0, u1)
        if uu is not None and (not us or uu - us[-1] > 0.8):
            us.append(uu)
        u += rng.uniform(1.5, 2.4)
    last = free_u(b, side, u1, z, us[-1] + 0.8 if us else u0, u1)
    if last is not None:
        us.append(last)
    if len(us) < 2:
        report(f"Câbles de {b['name']} {side} : pas de place pour les équerres")
        return
    rests = [iron_bracket(b, side, uu, z + rng.uniform(-0.04, 0.04)) for uu in us]
    for k in range(n):
        pts = []
        for ra, rb in zip(rests, rests[1:]):
            span = (rb[k] - ra[k]).length
            seg = catenary(ra[k], rb[k], span * rng.uniform(0.05, 0.11), n=10)
            pts += seg if not pts else seg[1:]
        cab.tube(pts, R, "Fil_Blanc" if k % 3 == 1 else "Fil", segs=4)
    for r_ in rests:     # collier qui serre le faisceau sur l'équerre
        c = sum(r_[:n], Vector()) / n
        cab.box(c - Vector((0.03, 0.03, 0.025)), c + Vector((0.03, 0.03, 0.025)), "Gaine")
    ops = b["openings"] + b.get("reliefs", [])
    # Départ : gaine annelée qui descend d'une équerre (la plus proche de drop) dans un boîtier posé juste à côté ;
    # pas de place pour le boîtier : la gaine plonge dans un trou du mur
    ud, zb = drop if drop is not None else (us[0], max(0.9, z - 1.6))
    k = min(range(len(us)), key=lambda i: abs(us[i] - ud))
    spot = None
    for off in sorted((0.0, 0.3, -0.3, 0.55, -0.55, 0.8, -0.8), key=lambda o: abs(us[k] + o - ud)):
        uu = us[k] + off
        if 0.25 <= uu <= L - 0.25 and free(ops, side, uu - 0.22, uu + 0.22, zb - 0.05, zb + 0.55, 0.03) \
                and free(ops, side, min(us[k], uu) - 0.03, max(us[k], uu) + 0.03, zb + 0.5, z - 0.2, 0.02):
            spot = uu
            break
    if spot is not None:
        coffret(b, side, spot, zb)
        gaine([rests[k][0], sp(b, side, us[k], z - 0.25, 0.08), sp(b, side, spot, zb + 0.62, 0.08), sp(b, side, spot, zb + 0.5, 0.08)])
    else:
        gaine([rests[k][0], sp(b, side, us[k], z - 0.25, 0.08), sp(b, side, us[k], z - 0.6, 0.03), sp(b, side, us[k], z - 0.65, -0.02)])
        side_box(cab, b, side, us[k] - 0.035, us[k] + 0.035, z - 0.68, z - 0.6, 0.0, 0.004, "Trou")
    # Arrivée : un câble plonge dans un petit boîtier gris (ou dans le mur), les autres s'arrêtent net
    ue = us[-1]
    if free(ops, side, ue - 0.15, ue + 0.15, z - 1.0, z - 0.6, 0.03):
        coffret(b, side, ue, z - 0.95, w=0.24, h=0.3)
        cab.tube([rests[-1][0], sp(b, side, ue + 0.08, z - 0.3, 0.12), sp(b, side, ue, z - 0.65, 0.09)], R, "Fil", segs=4)
    else:
        cab.tube([rests[-1][0], sp(b, side, ue + 0.06, z - 0.25, 0.1), sp(b, side, ue + 0.08, z - 0.42, -0.02)], R, "Fil", segs=4)
    # Bouts de câble coupés qui pendent d'une équerre, avec le cuivre à nu
    for r_ in rng.sample(rests, k=min(len(rests), rng.randint(1, 2))):
        p0 = r_[-1]
        ln = rng.uniform(0.25, 0.55)
        p1 = p0 + Vector((rng.uniform(-0.05, 0.05), rng.uniform(-0.05, 0.05), -ln))
        cab.tube([p0, p0.lerp(p1, 0.5) + Vector((0.03, 0.02, 0)), p1], R * 0.9, "Fil", segs=4)
        cab.cyl(p1, p1 - Vector((0, 0, 0.025)), R * 0.6, "Cuivre", segs=4)
    if coil:   # boucle de surplus pendue sous une équerre
        c = rng.choice(rests)[1] - Vector((0, 0, 0.17))
        _, t_, n_, _ = side_frame(b, side)
        ring = [c + t_ * 0.15 * math.sin(2 * math.pi * i / 12) + Vector((0, 0, 0.16 * math.cos(2 * math.pi * i / 12))) for i in range(13)]
        cab.tube(ring, R * 1.2, "Fil", segs=4)


def crossing(bA, sA, uA, zA, bB, sB, uB, zB, sag, baskets=False):
    """Fil nu qui traverse la rue d'une équerre à l'autre (option : paire de baskets pendue par les lacets)"""
    for b, side, u, z in ((bA, sA, uA, zA), (bB, sB, uB, zB)):
        if not (0.2 <= u <= side_len(b, side) - 0.2) or z > b["eave"] - 0.15:
            report(f"Fil en travers : accroche hors de la façade {b['name']} {side} (u={u:.2f}, z={z:.2f})")
    pa, pb = iron_bracket(bA, sA, uA, zA, out=0.3)[0], iron_bracket(bB, sB, uB, zB, out=0.3)[0]
    pts = catenary(pa, pb, sag, n=24)
    cab.tube(pts, 0.009, "Fil", segs=4)
    if baskets:
        hook = pts[10]
        for k, dy in enumerate((-0.07, 0.07)):
            top = hook + Vector((0, dy, -0.005))
            foot = hook + Vector((0.02 * k, dy * 1.6, -0.32 - 0.07 * k))
            cab.tube([hook, hook.lerp(foot, 0.5) + Vector((0, 0, 0.02)), foot], 0.004, "Basket_Blanc", segs=3)
            c = foot - Vector((0, 0, 0.13))
            cab.box(c - Vector((0.045, 0.05, 0.13)), c + Vector((0.045, 0.05, 0.13)), "Basket_Blanc")        # tige
            cab.box(c - Vector((0.05, 0.055, 0.15)), c + Vector((0.05, 0.055, -0.11)), "Semelle")            # semelle (en bas)
            cab.box(c + Vector((-0.047, -0.052, -0.04)), c + Vector((0.047, 0.052, 0.02)), "Basket_Rouge")  # virgule


rngc = random.Random("cables")
facade_cables(B["Maison_HautGauche"], "-x", 3.05, 0.15, 11.4, rngc, drop=(3.5, 1.4))
facade_cables(B["Maison_HautGauche"], "-y", 3.0, 0.15, 11.0, rngc, n=1)
facade_cables(B["Bar_Droite"], "+x", 2.95, 0.1, 6.2, rngc, n=3, drop=(0.35, 1.3))   # le bout est pris par la barre du fil
facade_cables(B["Tour_Droite"], "+x", 3.25, 0.1, 10.7, rngc, drop=(10.2, 1.2))
facade_cables(B["Tour_Droite"], "-y", 3.25, 0.1, 10.7, rngc, n=1, coil=False)
facade_cables(B["Boutique_ButDroite"], "+x", 3.1, 0.1, 4.25, rngc, n=2)
facade_cables(B["Maison_BasGauche"], "-x", 2.98, 0.2, 11.4, rngc, drop=(10.5, 1.3))
facade_cables(B["Maison_BasDroite"], "+x", 3.05, 0.2, 11.4, rngc, n=3)
facade_cables(B["Immeuble_Gauche"], "-x", 3.15, 0.2, 11.4, rngc, n=1)
facade_cables(B["Bat_ButDroite"], "+x", 2.2, 0.2, 6.0, rngc, n=2, coil=False)
facade_cables(B["Bat_ButGauche"], "-x", 2.2, 0.2, 6.0, rngc, n=2)

# Fils nus en travers de la rue (téléphone, internet), d'une équerre à l'autre, hors champ ; celui aux baskets, dans
# le champ, est posé avec les cages (il part de l'échafaudage de la cage gauche)
crossing(B["Maison_HautGauche"], "-x", 3.56, 5.2, B["Tour_Droite"], "+x", 8.28, 6.4, 0.55)
crossing(B["Maison_HautGauche"], "-x", 9.36, 4.7, B["Tour_Droite"], "+x", 3.88, 3.4, 0.4)
cab.finish()

# --------------------------------------------------------------------------------------------------------------
# Signalisation : enseigne BAR, plaques, panneaux fixés aux murs
# --------------------------------------------------------------------------------------------------------------
c_sig = ensure_collection("Signalisation", work)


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


def enseigne_bar(b, side, y_target):
    """Enseigne lumineuse BAR en drapeau, sur une console en fer scellée dans le mur, flèche vers le bar d'en face.
    Posée de l'autre côté de la rue, au-dessus de la cage : c'est là que la caméra la voit de face."""
    ens = Part("Enseigne_BAR", c_sig)
    org, t, n, L = side_frame(b, side)
    u = enseigne_u(b, side, y_target)
    za = min(b["eave"] - 0.6, 4.55)
    # Console : platine, bras carré, jambe de force, deux tiges de suspension
    side_box(ens, b, side, u - 0.07, u + 0.07, za - 0.62, za + 0.1, 0.0, 0.02, "Fer")
    for dz in (-0.55, 0.03):
        ens.cyl(sp(b, side, u, za + dz, 0.02), sp(b, side, u, za + dz, 0.04), 0.018, "Fer", segs=6)
    side_box(ens, b, side, u - 0.018, u + 0.018, za - 0.018, za + 0.018, 0.02, 1.78, "Fer")
    ens.tube([sp(b, side, u, za - 0.55, 0.02), sp(b, side, u, za - 0.02, 0.95)], 0.012, "Fer", segs=6)
    ens.cyl(sp(b, side, u, za, 1.78), sp(b, side, u, za, 1.82), 0.03, "Fer", segs=6)          # bouton au bout du bras
    d0, d1, z1, z0, th = 0.6, 1.7, za - 0.14, za - 0.94, 0.09
    for d in (d0 + 0.12, d1 - 0.12):
        ens.cyl(sp(b, side, u, za - 0.018, d), sp(b, side, u, z1, d), 0.008, "Fer", segs=4)
    # Caisson : cadre sombre biseauté, faces blanches bordées de rouge
    a, c = sp(b, side, u, z0, d0), sp(b, side, u, z1, d1)
    lo, hi = Vector(map(min, a, c)), Vector(map(max, a, c))
    ens.box(lo - Vector((0, th, 0)), hi + Vector((0, th, 0)), "Caisson_Enseigne", bevel=0.025)
    for sg in (-1, 1):
        y = lo.y + sg * th
        ens.box((lo.x + 0.04, y - 0.004 if sg < 0 else y, lo.z + 0.04), (hi.x - 0.04, y if sg < 0 else y + 0.004, hi.z - 0.04), "Panneau_Rouge")
        ens.box((lo.x + 0.08, y - 0.008 if sg < 0 else y, lo.z + 0.08), (hi.x - 0.08, y if sg < 0 else y + 0.008, hi.z - 0.08), "Panneau_Blanc")
        # Flèche vers le bar (côté -X, de l'autre côté de la rue)
        yy = y + sg * 0.009
        ax, az = lo.x + 0.2, (lo.z + hi.z) / 2 - 0.2
        pts = [(ax - 0.1, az), (ax + 0.02, az + 0.09), (ax + 0.02, az + 0.035), (ax + 0.16, az + 0.035),
               (ax + 0.16, az - 0.035), (ax + 0.02, az - 0.035), (ax + 0.02, az - 0.09)]
        ens.prism([Vector((px, yy, pz)) for px, pz in pts], (0, sg * 0.006, 0), "Panneau_Rouge")
        text_mesh("BAR", 0.33, ((lo.x + hi.x) / 2 + 0.13, y + sg * 0.022, (lo.z + hi.z) / 2 + 0.05),
                  (math.radians(90), 0, math.pi if sg > 0 else 0.0), c_sig, "Panneau_Bleu", f"Lettres_BAR_{'B' if sg > 0 else 'A'}")
    # Câble d'alimentation : sort du caisson, longe le bras et rentre dans le mur
    ens.tube([sp(b, side, u, z1, d0 + 0.05), sp(b, side, u, za - 0.06, d0 - 0.1), sp(b, side, u, za - 0.06, 0.15),
              sp(b, side, u - 0.05, za - 0.3, 0.02)], 0.008, "Fil", segs=4)
    anchor(sp(b, side, u - 0.05, za - 0.3, 0.0), f"{b['name']} {side} enseigne")
    ens.finish()


enseigne_bar(*ENSEIGNE)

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


def antenna(b, fx, fy, z0=None, h=2.0, lean=(0.08, 0.05)):
    """Antenne râteau posée sur le toit de b (fx, fy : place dans l'emprise) ; son câble descend sur les tuiles jusqu'à
    l'égout puis le long de la façade, jusqu'à un petit boîtier"""
    x, y = frac(b, fx, fy)
    if z0 is None:
        z0 = roof_z(b, x, y) - 0.05
    top = Vector((x + lean[0], y + lean[1], z0 + h))
    eq.cyl((x, y, z0), top, 0.022, "Antenne", segs=6)
    for k, dz in enumerate((-0.12, -0.5)):
        c = Vector((x, y, z0)).lerp(top, (h + dz) / h)
        L = 1.1 - 0.3 * k
        eq.cyl(c - Vector((L / 2, 0, 0)), c + Vector((L / 2, 0, 0)), 0.01, "Antenne", segs=4)
        for i in range(6):
            xx = c.x - L / 2 + L * i / 5
            eq.cyl((xx, c.y - 0.22 + 0.025 * i, c.z - 0.02 * i), (xx, c.y + 0.22 - 0.025 * i, c.z - 0.02 * i), 0.007, "Antenne", segs=4)
    if b["roof"][0] != "gable":
        return
    # Câble : du mât, posé sur les tuiles vers l'égout le plus proche, par-dessus la génoise, puis plaqué au mur
    sgn = -1 if x < (b["x0"] + b["x1"]) / 2 else 1
    xw = b["x0"] if sgn < 0 else b["x1"]
    pts = [top - (top - Vector((x, y, z0))) * 0.25]
    n = 6
    for i in range(1, n + 1):
        xx = x + (xw + sgn * 0.3 - x) * i / n
        pts.append(Vector((xx, y + 0.3 * i / n, roof_z(b, xx, y) + 0.03)))
    side = "-x" if sgn < 0 else "+x"
    u = (y + 0.3 - b["y0"]) if side == "+x" else (b["y1"] - y - 0.3)
    pts += [sp(b, side, u, b["eave"] - 0.15, 0.1), sp(b, side, u, b["eave"] - 0.6, 0.03), sp(b, side, u, b["eave"] - 1.3, 0.03)]
    eq.tube(pts, 0.008, "Fil", segs=4)
    side_box(eq, b, side, u - 0.08, u + 0.08, b["eave"] - 1.5, b["eave"] - 1.3, 0.0, 0.07, "Coffret")


def clim(b, side, u, z):
    u = place(b, side, u, z - 0.15, z + 0.6, 1.0)
    side_box(eq, b, side, u - 0.42, u + 0.42, z, z + 0.58, 0.05, 0.36, "Clim")
    p = sp(b, side, u, z + 0.29, 0.37)
    _, _, n, _ = side_frame(b, side)
    eq.cyl(p, p + n * 0.01, 0.2, "Metal", segs=12)
    for du in (-0.4, 0.36):
        side_box(eq, b, side, u + du, u + du + 0.04, z - 0.12, z, 0.0, 0.38, "Metal")
    eq.tube([sp(b, side, u + 0.42, z + 0.1, 0.2), sp(b, side, u + 0.6, z - 0.1, 0.05), sp(b, side, u + 0.6, z - 1.2, 0.05)], 0.012, "PVC", segs=4)


antenna(B["Maison_BasGauche"], 0.47, 0.41)
antenna(B["Maison_BasDroite"], 0.5, 0.683, lean=(-0.15, 0.1))
antenna(B["Immeuble_Gauche"], 0.5, 0.384, h=2.4)
antenna(B["Maison_HautGauche"], 0.47, 0.683, lean=(0.2, -0.05))
antenna(tour, 0.409, 0.359, z0=e + 2.7, h=2.6)
c = Vector((*frac(tour, 0.8907, 0.9148), e + 0.9))
f = Vector((0.6, 1, 0.5)).normalized()
eq.cyl(c, c + f * 0.18, 0.4, "Parabole", segs=14, r1=0.06)
eq.cyl(c, Vector((c.x, c.y, e)), 0.03, "Metal", segs=6)
def antenna_chimney(b, h=1.0):
    """Antenne râteau sanglée à la cheminée (côté rue), câble qui descend la cheminée, le pan, puis la façade"""
    if not b.get("chimney") or b["name"] not in CHIMNEY_TOP:
        return
    cx, cy = b["chimney"]
    top = CHIMNEY_TOP[b["name"]]
    sx = 1.0 if cx < 0 else -1.0                      # côté rue (vers le centre)
    mx = cx + sx * 0.335
    z0 = top - 0.85
    antenna(b, (mx - b["x0"]) / (b["x1"] - b["x0"]), (cy - b["y0"]) / (b["y1"] - b["y0"]), z0=z0, h=0.85 + h, lean=(0.03, 0.02))
    for zz in (top - 0.65, top - 0.25):              # feuillards autour du conduit
        eq.box((cx - 0.32, cy - 0.4, zz), (cx + 0.32, cy + 0.4, zz + 0.025), "Collier")
    low = b["roof"][1] if b["roof"][0] == "shed" else ("+x" if sx > 0 else "-x")
    org, t, n, L = side_frame(b, low)
    u = min(L - 0.2, max(0.2, (Vector((cx, cy, 0)) - org).dot(t) + 0.2))
    zb = roof_z(b, mx + sx * 0.05, cy)
    pts = [Vector((mx + sx * 0.03, cy + 0.03, z0 + 0.3)), Vector((mx + sx * 0.03, cy + 0.03, zb + 0.02))]
    wall = sp(b, low, u, 0.0, 0.0)
    for i in range(1, 6):
        q = Vector((mx, cy + 0.03, 0)).lerp(Vector((wall.x, wall.y, 0)), i / 6)
        pts.append(Vector((q.x, q.y, roof_z(b, q.x, q.y) + 0.03)))
    zt = max([o["z1"] for o in b["openings"] if o["side"] == low and o["u0"] - 0.2 < u < o["u1"] + 0.2], default=0.0)
    zbox = max(zt + 0.15, b["eave"] - 1.2)
    pts += [sp(b, low, u, b["eave"] + 0.05, 0.42), sp(b, low, u, b["eave"] - 0.2, 0.05), sp(b, low, u, zbox + 0.2, 0.03)]
    eq.tube(pts, 0.008, "Fil", segs=4)
    side_box(eq, b, low, u - 0.08, u + 0.08, zbox, zbox + 0.2, 0.0, 0.07, "Coffret")
    anchor(sp(b, low, u, zbox + 0.1, 0.0), f"{b['name']} câble d'antenne")


def parabole(b, x, y, f=(0.35, 0.55, 0.76)):
    """Parabole sur un petit trépied posé sur les tuiles, bras de tête et câble qui file vers l'égout"""
    z = roof_z(b, x, y) - 0.04
    c = Vector((x, y, z + 0.5))
    f = Vector(f).normalized()
    for k in range(3):                                # trépied
        a = 2 * math.pi * k / 3
        eq.cyl(Vector((x + 0.22 * math.cos(a), y + 0.22 * math.sin(a), z)), c - Vector((0, 0, 0.05)), 0.012, "Metal", segs=4)
    eq.cyl(c - Vector((0, 0, 0.1)), c, 0.02, "Metal", segs=6)
    eq.cyl(c, c + f * 0.16, 0.36, "Parabole", segs=14, r1=0.05)
    arm = f.cross(Vector((0, 0, 1))).normalized()
    eq.tube([c + f * 0.02 - Vector((0, 0, 0.18)), c + f * 0.42], 0.01, "Metal", segs=4)
    eq.box(c + f * 0.42 - Vector((0.03, 0.03, 0.03)), c + f * 0.42 + Vector((0.03, 0.03, 0.03)), "Coffret")
    eq.tube([c - Vector((0, 0, 0.1)), Vector((x + 0.25, y + 0.1, roof_z(b, x + 0.25, y + 0.1) + 0.03)),
             Vector((x + 0.6, y + 0.15, roof_z(b, x + 0.6, y + 0.15) + 0.03))], 0.007, "Fil", segs=4)


antenna_chimney(B["Boutique_ButDroite"])
parabole(B["Boutique_ButDroite"], -9.35, -3.45)
clim(B["Tour_Droite"], "+x", 2.3, 9.98)
clim(B["Immeuble_Gauche"], "-x", 8.65, 7.0)
eq.finish()

# --------------------------------------------------------------------------------------------------------------
# Sol : goudron usé et rafistolé sur toute la largeur (photos ruelle_ocre_cables, ruelle_baskets), bordures en
# calcaire le long des murs, un peu plus basses que la chaussée (caniveau). Pas de rigole.
# --------------------------------------------------------------------------------------------------------------
c_sol = ensure_collection("Sol", work)
FX, FY = 7.65, 5.07          # demi-dimensions du sol de la référence (terrain)
X_MIN, X_MAX, Y_MIN, Y_MAX = -48.37, 48.37, -46.37, 23.37
RY = -32.0                   # axe de la rue transversale
CANIVEAUX = [  # (x0, x1, y0, y1, côté de la chaussée) : dalles calcaires entre la chaussée et les murs de la rue en impasse
    (8.75, 9.75, 6.07, Y_MAX, "-x"), (-9.95, -8.95, 6.07, Y_MAX, "+x"),
    (6.8, 8.6, -23.37, -6.07, "-x"), (-7.75, -6.15, -23.37, -6.07, "+x")]


def in_caniveau(x, y):
    return any(x0 <= x <= x1 and y0 <= y <= y1 for x0, x1, y0, y1, _ in CANIVEAUX)


# Chaussée : le terrain est usé jusqu'au gris clair (on y passe sans arrêt), la rue est plus sombre
sol = Part("Rue", c_sol)
xs = sorted({X_MIN, -FX, FX, X_MAX} | {c[0] for c in CANIVEAUX} | {c[1] for c in CANIVEAUX})
# Zone peinte d'un seul tenant (tout ce que voit la caméra) : Sol_Bas de y = COUPE à SY1, Sol_Haut de SY0 à COUPE
SX0, SX1, SY0, COUPE, SY1 = -10.0, 10.0, -29.0, -9.0, 11.0
# Bouche d'égout ouverte, juste derrière la barricade du haut, dans le cadre de la caméra : sa plaque, c'est le palet
TROU = (-1.35, -8.25, 0.36)
_h = TROU[2] + 0.12
xs = sorted(set(xs) | {SX0, SX1, TROU[0] - _h, TROU[0] + _h})
ys = sorted({TROU[1] - _h, TROU[1] + _h, COUPE, SY1, -25.6, Y_MIN, -FY, FY, Y_MAX} | {c[2] for c in CANIVEAUX} | {c[3] for c in CANIVEAUX})
grid = [[sol.v((x, y, 0.0), shared=True) for y in ys] for x in xs]
for i in range(len(xs) - 1):
    for j in range(len(ys) - 1):
        cx, cy = (xs[i] + xs[i + 1]) / 2, (ys[j] + ys[j + 1]) / 2
        if in_caniveau(cx, cy):
            continue
        if abs(cx - TROU[0]) < 0.05 and abs(cy - TROU[1]) < 0.05:      # carreau percé d'un rond
            q = [sol.v((TROU[0] + TROU[2] * math.cos(math.pi * k / 16), TROU[1] + TROU[2] * math.sin(math.pi * k / 16), 0.0)) for k in range(32)]
            for n_, c_ in enumerate((grid[i + 1][j + 1], grid[i][j + 1], grid[i][j], grid[i + 1][j])):       # coins à 45°, 135°, 225°, 315°
                suiv = (grid[i][j + 1], grid[i][j], grid[i + 1][j], grid[i + 1][j + 1])[n_]
                m_ = 4 + 8 * n_
                sol.face([c_, suiv] + [q[(m_ + k) % 32] for k in range(8, -1, -1)], "Sol_Bas")
            continue
        mat = "Goudron_Use"
        if SX0 < cx < SX1 and -25.6 < cy < SY1:
            mat = "Sol_Bas" if cy > COUPE else "Sol_Haut"
        sol.face([grid[i][j], grid[i + 1][j], grid[i + 1][j + 1], grid[i][j + 1]], mat)
sol.finish()

# Caniveaux : une rangée de bordures côté chaussée, des dalles jusqu'au mur, joints sombres
can = Part("Caniveaux", c_sol)
rngk = random.Random("caniveaux")
for x0, x1, y0, y1, street in CANIVEAUX:
    can.box((x0, y0, -0.06), (x1, y1, -0.035), "Joint", bottom=False)
    cols = [(x0, x0 + 0.34), (x0 + 0.34, x1)] if street == "-x" else [(x1 - 0.34, x1), (x0, x1 - 0.34)]
    for k, (a, c) in enumerate(cols):
        y = y0
        while y < y1 - 0.05:
            yb = min(y + (rngk.uniform(0.45, 0.8) if k == 0 else rngk.uniform(0.55, 1.0)), y1)
            mat = rngk.choice(("Calcaire", "Calcaire", "Calcaire_Use", "Calcaire_Sombre"))
            can.box((a + 0.012, y + 0.012, -0.05), (c - 0.012, yb - 0.012, rngk.uniform(-0.022, -0.006)), mat, bottom=False)
            y = yb
can.finish()

# Trottoirs surélevés : seulement le long de la rue transversale (plus large)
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


sidewalk(X_MIN, -6.15, -25.6, -23.37, ["-y"])        # rue transversale
sidewalk(6.8, X_MAX, -25.6, -23.37, ["-y"])
sidewalk(X_MIN, X_MAX, Y_MIN, -38.37, ["+y"])
walk.finish()


def street_span(y):
    """Bords de la chaussée (hors caniveaux) de la rue en impasse à l'ordonnée y"""
    if y < -6.07:
        return -6.15, 6.8
    if y > 6.07:
        return -8.95, 8.75
    return -FX, FX


def on_street(x, y, margin):
    if y > -25.6 + margin:
        x0, x1 = street_span(y)
        return x0 + margin < x < x1 - margin
    return -38.37 + margin < y < -25.6 - margin


# Rapiéçages : rectangles aux bords nets, des plus anciens (gris délavé) aux plus récents (noirs), qui se chevauchent ;
# tranchées rebouchées en travers et en long. Sur le terrain : peu de rapiéçages, peu contrastés (lisibilité du jeu)
marks = Part("Goudron_Rapiecages", c_sol)
rngs = random.Random("sol")
AGES = ("Goudron_Gris", "Goudron_Vieux", "Goudron")
patches = []   # (x0, x1, y0, y1, âge)


def scatter(xa, xb, ya, yb, n, wmin, wmax, lmin, lmax, ages=(0, 0, 1, 1, 2)):
    for _ in range(n):
        w, l = rngs.uniform(wmin, wmax), rngs.uniform(lmin, lmax)
        if xb - xa <= w or yb - ya <= l:
            continue
        x, y = rngs.uniform(xa, xb - w), rngs.uniform(ya, yb - l)
        age = rngs.choice(ages)
        patches.append((x, x + w, y, y + l, age))
        if rngs.random() < 0.3:   # en L : un deuxième rectangle collé au premier
            w2, l2 = rngs.uniform(0.5, w), rngs.uniform(0.6, 1.6)
            y2 = y + l if rngs.random() < 0.5 else y - l2
            if ya < y2 and y2 + l2 < yb:
                patches.append((x, x + w2, y2, y2 + l2, age))


scatter(-6.15, 6.8, -25.6, -6.07, 10, 0.8, 3.0, 0.8, 4.0)          # rue du haut
scatter(-8.95, 8.75, 6.07, Y_MAX, 9, 0.8, 3.0, 0.8, 4.0)           # rue côté caméra
scatter(X_MIN + 1, X_MAX - 1, -38.37, -25.6, 22, 1.0, 5.0, 0.8, 4.0)
scatter(-FX + 0.4, FX - 0.4, -FY + 0.4, FY - 0.4, 4, 1.0, 2.6, 0.8, 2.0, ages=(0,))   # terrain
patches += [(-6.15, 6.8, -16.6, -15.95, 2), (-8.95, 8.75, 12.0, 12.55, 1),              # tranchées en travers
            (2.0, 2.7, 6.07, Y_MAX, 2), (-3.2, -2.6, -25.6, -6.07, 0),                   # tranchées en long
            (X_MIN, -6.4, -30.9, -30.3, 1), (8.0, X_MAX, -36.6, -36.0, 2)]
patches.sort(key=lambda p: p[4])
import json      # noqa: E402
with open(os.path.join(os.path.dirname(os.path.abspath(__file__)) if "__file__" in globals() else os.path.dirname(bpy.data.filepath), "sol.json"),
          "w", encoding="utf-8", newline="\n") as f_:      # lu par peindre_textures.py
    json.dump({"zone": [SX0, SX1, SY0, SY1], "coupe": COUPE, "terrain": [FX, FY], "mediane": 0.55, "but": 1.65, "trou": TROU,      # limites des joueurs : calque PlayerDelimiter de l'arène
               "fichiers": {"Sol_Bas": [SX0, SX1, COUPE, SY1], "Sol_Haut": [SX0, SX1, SY0, COUPE]},
               "rapiecages": [[round(v, 3) for v in p] for p in patches]}, f_)
dehors = []      # hors de la zone peinte, les rapiéçages restent des faces plates
for x0, x1, y0, y1, age in patches:
    for a, c in ((y0, min(y1, -25.6)), (max(y0, SY1), y1)):
        if c - a > 0.05:
            dehors.append((x0, x1, a, c, age))
for k, (x0, x1, y0, y1, age) in enumerate(dehors):
    # Face plate seule : des côtés verticaux de quelques millimètres donnaient des pointillés à l'encrage
    z = 0.003 + 0.00022 * k
    marks.face([marks.v((x0, y0, z)), marks.v((x1, y0, z)), marks.v((x1, y1, z)), marks.v((x0, y1, z))], AGES[age])
Z_TOP = 0.003 + 0.00022 * len(dehors) + 0.003     # au-dessus de tous les rapiéçages


# Fissures, taches, gravillons, usure : peints dans Sol_Bas / Sol_Haut (en relief, on aurait dit des brindilles)
# Plaques d'égout rondes et regards carrés en fonte, posés dans les rapiéçages
for cx, cy in ((3.2, -15.0), (-3.0, 14.0), (-22.0, -34.2), (18.0, -35.0), (-2.0, -29.0)):
    marks.cyl((cx, cy, 0.0), (cx, cy, Z_TOP + 0.004), 0.34, "Metal", segs=16)
    marks.cyl((cx, cy, Z_TOP + 0.004), (cx, cy, Z_TOP + 0.006), 0.29, "Plaque_Egout", segs=16)
for cx, cy, h in ((-4.6, -20.4, 0.3), (5.2, 18.4, 0.25), (30.0, -27.4, 0.3), (-3.8, 9.6, 0.22)):
    marks.box((cx - h, cy - h, 0.0), (cx + h, cy + h, Z_TOP + 0.004), "Metal")
    marks.box((cx - h + 0.04, cy - h + 0.04, Z_TOP + 0.004), (cx + h - 0.04, cy + h - 0.04, Z_TOP + 0.006), "Plaque_Egout")
# La bouche d'égout ouverte : cadre en fonte avec sa feuillure, puits en béton qui part dans le noir, échelons, pied-de-biche oublié
def couronne(r0, z0, r1, z1, mat, n=32):
    a, c = ([marks.v((TROU[0] + r * math.cos(2 * math.pi * k / n), TROU[1] + r * math.sin(2 * math.pi * k / n), z)) for k in range(n)] for r, z in ((r0, z0), (r1, z1)))
    for k in range(n):
        marks.face([a[k], a[(k + 1) % n], c[(k + 1) % n], c[k]], mat)


R_ = TROU[2]
for r0, z0, r1, z1, m_ in ((R_ + 0.07, 0.0, R_ + 0.06, 0.022, "Fonte"), (R_ + 0.06, 0.022, R_, 0.022, "Metal"), (R_, 0.022, R_, -0.05, "Fonte"),
                           (R_, -0.05, R_ - 0.045, -0.05, "Metal"), (R_ - 0.045, -0.05, R_ - 0.045, -0.16, "Goudron"), (R_ - 0.045, -0.16, R_ - 0.045, -1.8, "Trou")):
    couronne(r0, z0, r1, z1, m_)
marks.face([marks.v((TROU[0] + 0.4 * math.cos(math.pi * k / 6), TROU[1] + 0.4 * math.sin(math.pi * k / 6), -1.8)) for k in range(12)], "Trou")
for zz in (-0.18, -0.45, -0.72):
    marks.tube([(TROU[0] - 0.13, TROU[1] - 0.30, zz), (TROU[0] - 0.13, TROU[1] - 0.20, zz), (TROU[0] + 0.13, TROU[1] - 0.20, zz), (TROU[0] + 0.13, TROU[1] - 0.30, zz)], 0.013, "Rouille", segs=6)
marks.tube([(TROU[0] + 1.10, TROU[1] - 0.52, 0.016), (TROU[0] + 0.62, TROU[1] - 0.22, 0.016), (TROU[0] + 0.565, TROU[1] - 0.19, 0.03), (TROU[0] + 0.545, TROU[1] - 0.17, 0.075)], 0.016, "Panneau_Bleu", segs=6)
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
    if etat != "bricole":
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
    elif etat == "bricole":   # tête d'origine arrachée : projecteur de chantier noir sanglé au bras avec des rilsans
        a = down.orthogonal().normalized()
        side = down.cross(a).normalized()
        c = h + down * 0.14
        q = lambda du, dv, dw: c + (a * du + side * dv + down * dw) * 1.35
        lum.prism([q(-0.15, -0.12, 0.0), q(0.15, -0.12, 0.0), q(0.15, 0.12, 0.0), q(-0.15, 0.12, 0.0)], down * 0.09, "Projecteur")
        lum.prism([q(-0.12, -0.09, 0.09), q(0.12, -0.09, 0.09), q(0.12, 0.09, 0.09), q(-0.12, 0.09, 0.09)], down * 0.012, "Halogene")
        for du in (-0.11, -0.03, 0.05, 0.13):                                                   # ailettes
            lum.prism([q(du, -0.12, -0.04), q(du + 0.02, -0.12, -0.04), q(du + 0.02, 0.12, -0.04), q(du, 0.12, -0.04)], down * 0.04, "Projecteur")
        for dv in (-0.05, 0.05):                                                                # rilsans blancs
            lum.cyl(h + side * dv - a * 0.05, h + side * dv + a * 0.05, 0.035, "Rilsan", segs=6)
        lum.cyl(q(0.0, 0.0, -0.04), h, 0.03, "Projecteur", segs=6)                              # étrier
    else:                  # morte : ampoule nue, éteinte, toile d'araignée de câbles
        lum.cyl(h + down * 0.05, h + down * 0.15, 0.045, "Ampoule_Morte", segs=6, r1=0.03)


def sagging_cable(p0, p1, sag, r=0.009):
    lum.tube(catenary(p0, p1, sag, n=8), r, "Fil", segs=4, caps=False)


def crosse_pourrie(b, side, u, z, etat, droop=0.12, fixed=False):
    if not fixed:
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
    if etat == "bricole":   # rallonge orange scotchée le long du bras, qui pend jusqu'au boîtier
        lum.tube([a3 + n * 0.08 - Vector((0, 0, 0.06)), a3 - Vector((0, 0, 0.035)), a2 - Vector((0, 0, 0.035)),
                  a1 - Vector((0, 0, 0.035))], 0.011, "Rallonge", segs=5)
        for f in (0.25, 0.6, 0.9):
            c = a1.lerp(a3, f) - Vector((0, 0, 0.01))
            lum.cyl(c - (a3 - a1).normalized() * 0.03, c + (a3 - a1).normalized() * 0.03, 0.038, "Scotch", segs=6)
        lum.tube(catenary(a1 - Vector((0, 0, 0.04)), sp(b, side, u - 0.3, z - 0.75, 0.1), 0.25, n=8), 0.011, "Rallonge", segs=5)
        side_box(lum, b, side, u - 0.42, u - 0.18, z - 1.05, z - 0.75, 0.0, 0.1, "Coffret")
        anchor(sp(b, side, u - 0.3, z - 0.9, 0.0), f"{b['name']} {side} lampadaire bricolé")
        return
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
    # Câble qui descend du bras en boucle jusqu'à un boîtier rouillé collé au poteau (rien ne finit dans le vide)
    c = base.lerp(top, 2.2 / h) + a * 0.07
    lum.box(c - Vector((0.05, 0.05, 0.12)), c + Vector((0.05, 0.05, 0.08)), "Rouille_Claire")
    sagging_cable(p1 - Vector((0, 0, 0.04)), c + Vector((0, 0, 0.08)), 0.35)


crosse_pourrie(B["Maison_BasGauche"], "-x", 9.0, 4.3, "ok")
# Dans le champ de la caméra : au-dessus de la cage de droite, projecteur de chantier bricolé sur la vieille crosse
crosse_pourrie(*LAMPE_CHAMP, "bricole", droop=0.16, fixed=True)
crosse_pourrie(B["Maison_HautGauche"], "-y", 5.0, 4.4, "fele", droop=0.2)
poteau_pourri(-6.55, -20.15, (0.12, 0.05), (1, 0), "morte")       # rue du haut, devant la tour : éteint
poteau_pourri(-9.4, 12.0, (0.05, -0.16), (1, 0.15), "ok")          # rue côté caméra
lum.finish()

# --------------------------------------------------------------------------------------------------------------
# Chantier : barricades (blocs montés à la main) calées sur les murs de la référence, barrières qui ferment la rue, cônes, échafaudage
# --------------------------------------------------------------------------------------------------------------
c_ch = ensure_collection("Chantier", work)
def obx(part, M, mn, mx, mat):
    """Pavé dans un repère local M (local -> monde), pour les objets penchés ou tournés"""
    base = [M @ Vector((mn[0], mn[1], mn[2])), M @ Vector((mx[0], mn[1], mn[2])), M @ Vector((mx[0], mx[1], mn[2])),
            M @ Vector((mn[0], mx[1], mn[2]))]
    part.prism(base, M.to_3x3() @ Vector((0, 0, mx[2] - mn[2])), mat)


# Barricades : un objet Blender par objet, dans la collection « Barricades » (une collection par mur, puis par bloc). Une fois
# posées elles sont à toi : ce script ne les touche plus. Supprimer la collection d'un mur puis relancer = ce mur est reposé
# d'après les blocs de Blender/Props/Barricade (jamais modifiés d'ici). Là-bas, un bloc = tout ce qui est derrière un trait
# jaune, quelle que soit sa collection ; sa lettre est celle de l'étiquette.
FICHIERS_BLOCS = ("Kit_Barricade_v2.blend", "Blocs_Bas.blend")
MURS = (   # nom, départ (vu du terrain : à gauche), sens, vers l'extérieur, longueur, devant la caméra ?, blocs de gauche à droite
    ("Haut", (8.662, -5.071, 0), (-1, 0, 0), (0, -1, 0), 17.324, False, "J E K M C N L"),
    ("Bas", (-8.662, 5.071, 0), (1, 0, 0), (0, 1, 0), 17.324, True, "F Q G I B U D R"),
    ("Gauche_Bas", (7.652, 5.071, 0), (0, -1, 0), (1, 0, 0), 3.421, False, "X V"),           # côtés des buts
    ("Gauche_Haut", (7.652, -1.65, 0), (0, -1, 0), (1, 0, 0), 3.421, False, "P O"),
    ("Droite_Haut", (-7.652, -5.071, 0), (0, 1, 0), (-1, 0, 0), 3.421, False, "A Z"),
    ("Droite_Bas", (-7.652, 1.65, 0), (0, 1, 0), (-1, 0, 0), 3.421, False, "H Y"),
)
# Le profil de caméra Impasse regarde le mur du bas presque à la verticale : 1 m de haut cache 0.24 m de terrain, moins le retrait
CACHE_BAS, CACHE_MAX = 0.24, 0.35
STOCK = (("Rue_Droite", (-4.1, -6.95, 0), (-1, 0, 0), (0, -1, 0), "W"), ("Rue_Gauche", (6.1, -7.1, 0), (-1, 0, 0), (0, -1, 0), "T"),
         ("Bas_Droite", (-8.7, 7.7, 0), (0, 1, 0), (-1, 0, 0), "S"))     # hors du terrain, en attente


def dossier_blocs():
    ici = [os.path.dirname(bpy.data.filepath)] + ([os.path.dirname(os.path.abspath(__file__))] if "__file__" in globals() else [])
    for d in ici:
        c = os.path.normpath(os.path.join(d, "..", "..", "Props", "Barricade"))
        if os.path.isdir(c):
            return c
    raise RuntimeError("Dossier Blender/Props/Barricade introuvable")


def piece(o, deps, origine, mn):
    """Un objet du kit, seul : son maillage à l'échelle 1 dans son propre repère, et sa place dans le bloc"""
    b, noms = bmesh.new(), []
    b.from_mesh(o.evaluated_get(deps).to_mesh())
    for f in b.faces:
        n = origine.get(o.material_slots[f.material_index].material if o.material_slots else None, "Metal")
        if n not in noms:
            noms.append(n)
        f.material_index = noms.index(n)
    loc, rot, ech = o.matrix_world.decompose()
    for v in b.verts:
        v.co = Vector((v.co.x * ech.x, v.co.y * ech.y, v.co.z * ech.z))
    if ech.x * ech.y * ech.z < 0:
        bmesh.ops.reverse_faces(b, faces=b.faces)
    M = Matrix.Translation(loc - mn) @ rot.to_matrix().to_4x4()
    lo, hi = (Vector([f([v.co[i] for v in b.verts]) for i in range(3)]) for f in (min, max))
    if any(lo[i] > 0.05 or hi[i] < -0.05 for i in range(3)):      # origine loin de l'objet : la ramener au milieu, en bas
        c = Vector(((lo.x + hi.x) / 2, (lo.y + hi.y) / 2, lo.z))
        for v in b.verts:
            v.co -= c
        M = M @ Matrix.Translation(c)
    bmesh.ops.dissolve_degenerate(b, dist=0.0002, edges=b.edges)   # facettes nulles : Unity jette les voisines
    for l in list(b.loops.layers.uv):
        b.loops.layers.uv.remove(l)
    n = o.name[:-4] if o.name[-4:-3] == "." and o.name[-3:].isdigit() else o.name
    return n.split(".", 1)[1] if len(n) > 1 and n[1] == "_" and "." in n else n, b, M, noms, o.name, o.parent.name if o.parent else None


def lire_blocs(chemin):
    """{lettre: (nom, pièces, bmesh, noms de matériaux)} : face sur y = 0, début sur x = 0, sol à z = 0. Le bmesh (tout le bloc)
    ne sert qu'à mesurer ; une pièce = (nom, bmesh, matrice, matériaux, nom de l'objet, nom du parent)"""
    avant = {k: set(getattr(bpy.data, k)) for k in ("objects", "meshes", "curves", "materials", "collections", "images", "worlds",
                                                    "node_groups", "texts", "libraries")}
    with bpy.data.libraries.load(chemin, link=False) as (src, dst):
        dst.collections = [c for c in src.collections if c in ("Blocs de Claude", "Mes barricades", "Reperes (ne pas exporter)")]
        dst.materials = noms = list(src.materials)
        noms = list(noms)
    tmp = bpy.data.collections.new("_blocs")
    bpy.context.scene.collection.children.link(tmp)
    reps, blocs_ = [], []
    for c in dst.collections:
        tmp.children.link(c)
        (reps if c.name.startswith("Reperes") else blocs_).append(c)
    bpy.context.view_layer.update()
    deps = bpy.context.evaluated_depsgraph_get()
    couleurs, origine = {}, {}
    for m, n in zip(dst.materials, noms):
        if m is not None:
            bs = m.node_tree.nodes.get("Principled BSDF") if m.node_tree else None
            couleurs[n] = tuple(round(c, 4) for c in (bs.inputs["Base Color"].default_value if bs else m.diffuse_color)[:3])
    for m, n in zip(dst.materials, noms):
        base = n[:-4] if n[-4:-3] == "." and n[-3:].isdigit() else n
        if m is not None:              # « Carton.006 » (copier-coller dans Blender) = « Carton », sauf s'il a été recoloré
            origine[m] = base if couleurs.get(base, couleurs[n]) == couleurs[n] else n
            PALETTE.setdefault(origine[m], couleurs[n])   # couleur du kit inconnue de la map
    pieces = []
    for o in {o for c in blocs_ for o in all_objects(c) if o.type == "MESH"}:
        me = o.evaluated_get(deps).to_mesh()
        P = [o.matrix_world @ v.co for v in me.vertices]
        if P:
            pieces.append((o, P, [(min(p[i] for p in P) + max(p[i] for p in P)) / 2 for i in range(2)]))
    pieces.sort(key=lambda q: q[0].name)
    traits = []
    for o in (o for c in reps for o in all_objects(c) if o.type == "MESH" and o.name.startswith("Face_Terrain")):
        P = [o.matrix_world @ v.co for v in o.data.vertices]
        traits.append((min(p.x for p in P), max(p.x for p in P), max(p.y for p in P)))
    etiquettes = [o for c in reps for o in all_objects(c) if o.type == "FONT"]
    out = {}
    for x0, x1, y0 in traits:
        et = min(etiquettes, key=lambda e: (e.matrix_world.translation - Vector((x0, y0 - 0.3, 0))).length)
        nom = et.data.body.split("\n")[0].strip()
        bm, mats, objets = bmesh.new(), [], []
        for o, P, (cx, cy) in pieces:
            if not (x0 - 0.45 < cx < x1 + 0.45 and y0 - 0.5 < cy < y0 + 2.0):
                continue
            objets.append(o)
            nv, nf = len(bm.verts), len(bm.faces)
            bm.from_mesh(o.evaluated_get(deps).to_mesh())
            bm.verts.ensure_lookup_table()
            bm.faces.ensure_lookup_table()
            for v, p in zip(bm.verts[nv:], P):
                v.co = p
            fs = bm.faces[nf:]
            for f in fs:
                m = o.material_slots[f.material_index].material if o.material_slots else None
                n = origine.get(m, "Metal")
                if n not in mats:
                    mats.append(n)
                f.material_index = mats.index(n)
            if o.matrix_world.determinant() < 0:
                bmesh.ops.reverse_faces(bm, faces=fs)
        if not bm.verts:
            report(f"Bloc {nom} : vide")
            continue
        mn = Vector((min(v.co.x for v in bm.verts), min(v.co.y for v in bm.verts), 0))
        for v in bm.verts:
            v.co -= mn
        out[nom[0]] = (nom, [piece(o, deps, origine, mn) for o in objets], bm, mats)
    for k, a in avant.items():         # rien du kit ne reste dans le .blend de la map
        for d in [d for d in getattr(bpy.data, k) if d not in a]:
            getattr(bpy.data, k).remove(d)
    return out


def poser_bloc(coll, bloc, p0, t, d, u):
    """Pose un bloc : une collection, un objet par pièce"""
    nom, pieces, _, _ = bloc
    c = bpy.data.collections.new(nom)
    coll.children.link(c)
    R = Matrix.Translation(Vector(p0) + Vector(t) * u) @ Matrix(((t[0], d[0], 0), (t[1], d[1], 0), (0, 0, 1))).to_4x4()
    poses = {}
    for n, b, M, mats, cle, _ in pieces:
        me = bpy.data.meshes.new(n)
        b.to_mesh(me)
        for m in mats:
            me.materials.append(material(m))
        ob = bpy.data.objects.new(n, me)
        ob.matrix_basis = R @ M
        c.objects.link(ob)
        poses[cle] = (ob, R @ M)
    for n, b, M, mats, cle, parent in pieces:       # couvercle, porte... suivent leur objet
        if parent in poses:
            poses[cle][0].parent = poses[parent][0]
            poses[cle][0].matrix_parent_inverse = poses[parent][1].inverted()


def ruban(p, q, nrm, mat, w=0.045, th=0.003):
    """Bande plate de p à q, posée sur une surface de normale nrm (scotch, rubalise)"""
    x = Vector(q) - Vector(p)
    L = x.length
    if L < 1e-4:
        return
    x /= L
    nrm = Vector(nrm) - x * Vector(nrm).dot(x)
    if nrm.length < 1e-5:
        return
    nrm.normalize()
    M = Matrix((x, nrm.cross(x), nrm)).transposed().to_4x4()
    M.translation = Vector(p)
    obx(rb, M, (0, -w / 2, 0), (L, w / 2, th), mat)


def rubalise(p, q, sag=0.06, seg=0.22):
    """Rubalise rouge et blanche tendue de p à q (bande verticale qui pend un peu)"""
    p, q = Vector(p), Vector(q)
    n = max(2, math.ceil((q - p).length / seg))
    pts = [p.lerp(q, k / n) - Vector((0, 0, sag * 4 * (k / n) * (1 - k / n))) for k in range(n + 1)]
    side = Vector((0, 0, 1)).cross(q - p)
    if side.length < 1e-4:
        side = Vector((1, 0, 0))
    for k in range(n):
        ruban(pts[k], pts[k + 1], side, ("Barriere_Rouge", "Barriere_Blanc")[k % 2], w=0.05, th=0.002)


def attache(bm, mats, x0, x1):
    """Point haut d'un bloc entre x0 et x1, pour y nouer la rubalise (ni plante, ni antenne, ni rien de trop en arrière)"""
    mou = {i for i, m in enumerate(mats) if any(k in m for k in ("Feuil", "Plante", "Geranium", "Agave", "Herbe", "Fleur", "Tige", "Tag_", "Terre"))}
    P = [v.co for v in bm.verts if not any(f.material_index in mou for f in v.link_faces) and x0 <= v.co.x <= x1 and 0.03 < v.co.y < 0.75 and v.co.z < 1.15]
    return max(P, key=lambda p: p.z).copy() if P else None


def mur_a_poser(nom):
    """Collection vide du mur s'il n'existe pas encore, None s'il est déjà posé (on n'y touche plus)"""
    c = bpy.data.collections.get(nom)
    if c is not None and c.name in c_bar.children and all_objects(c):
        return None
    c = ensure_collection(nom, c_bar)
    c["garder"] = True
    return c


c_bar = ensure_collection("Barricades", work)
c_bar["garder"], c_bar.color_tag = True, "COLOR_03"
A_POSER = {n: mur_a_poser(n) for n in ["Mur_" + m[0] for m in MURS] + ["Stock_Rue"]}
BLOCS = {}
if any(A_POSER.values()):
    for f_ in FICHIERS_BLOCS:
        lus = lire_blocs(os.path.join(dossier_blocs(), f_))
        for k in set(lus) & set(BLOCS):
            report(f"Blocs : la lettre {k} est dans deux fichiers")
        BLOCS.update(lus)
for nom_, p0, t_, d_, L_, devant, lettres in MURS:
    c_mur = A_POSER["Mur_" + nom_]
    if c_mur is None:
        continue
    rng_rb = random.Random("rubalise" + nom_)
    pris = [BLOCS[k] for k in lettres.split()]
    larg = [max(v.co.x for v in b_[2].verts) for b_ in pris]
    jeu = (L_ - sum(larg)) / max(1, len(pris) - 1)
    print(f"[build_impasse] mur {nom_} posé : {lettres}, {jeu * 100:.0f} cm entre les blocs")
    if jeu < -0.03 or jeu > 0.35:
        report(f"Barricades, mur {nom_} : {'il manque' if jeu > 0 else 'il y a en trop'} {abs(L_ - sum(larg)):.2f} m de blocs")
    u, noeud = 0.0, None
    monde = lambda p, u_: Vector(p0) + Vector(t_) * (p.x + u_) + Vector(d_) * p.y + Vector((0, 0, p.z - 0.03))
    for bloc, l_ in zip(pris, larg):
        bm, mats = bloc[2:]
        poser_bloc(c_mur, bloc, p0, t_, d_, u)
        # Rubalise nouée d'un bloc à l'autre : partout en bas, une fois sur deux ailleurs
        g = attache(bm, mats, 0.0, 0.75)
        if noeud is not None and g is not None and (devant or rng_rb.random() < 0.5):
            q = monde(g, u)
            rb = Part("Rubalise", c_mur)
            for e in (noeud, q):
                rb.box(e - Vector((0.03, 0.03, 0.03)), e + Vector((0.03, 0.03, 0.03)), "Barriere_Rouge", bevel=0.01)
            rubalise(noeud, q, sag=0.03 + 0.05 * (q - noeud).length, seg=0.15)
            o_ = rb.finish()
            o_.data.transform(Matrix.Translation(-noeud))
            o_.location = noeud
        g = attache(bm, mats, l_ - 0.75, l_)
        noeud = monde(g, u) if g is not None else None
        u += l_ + jeu
if A_POSER["Stock_Rue"] is not None:
    for nom_, p0, t_, d_, k in STOCK:
        poser_bloc(A_POSER["Stock_Rue"], BLOCS[k], p0, t_, d_, 0.0)
for _, pieces_, bm, _ in BLOCS.values():
    for b_ in [bm] + [q[1] for q in pieces_]:
        b_.free()

# Contrôle des barricades telles qu'elles sont maintenant (retouches comprises)
bpy.context.view_layer.update()
for c_mur in c_bar.children:
    for o in all_objects(c_mur):
        if o.type != "MESH":
            continue
        P = [o.matrix_world @ v.co for v in o.data.vertices]
        dep = max((min(7.652 - abs(p.x), 5.071 - abs(p.y)) for p in P), default=0.0)
        if dep > 0.01:
            report(f"Barricades : {o.name} ({c_mur.name}) dépasse de {dep * 100:.0f} cm sur le terrain, le palet passera au travers")
        if c_mur.name == "Mur_Bas":
            cache = max((p.z * CACHE_BAS - (p.y - 5.071) for p in P), default=0.0)
            if cache > CACHE_MAX:
                report(f"Barricades : {o.name} cache {cache:.2f} m de terrain à la caméra ({CACHE_MAX} max) : le reculer ou le baisser")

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
mhg = B["Maison_HautGauche"]
xi, xo = mhg["x0"] - 0.33, mhg["x0"] - 1.38           # contre la façade rue de la maison du haut à gauche
ys_ = [mhg["y1"] - 0.66 - 2.1 * i for i in range(6)]
levels = [0.0, 2.0, 4.0, 6.0]
for y in ys_:
    for xx in (xi, xo):
        sc_.cyl((xx, y, 0.0), (xx, y, 7.0), 0.025, "Echafaudage", segs=6)
        sc_.box((xx - 0.08, y - 0.08, 0.0), (xx + 0.08, y + 0.08, 0.02), "Metal")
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
    sc_.cyl((xo, a, 0.05), (xo, c, 2.0), 0.02, "Echafaudage", segs=6)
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
    h_ = rngw.uniform(0.9, 1.3)
    quad_uv([(WX - 0.012, y, z) for y, z in ((y1, 0.0), (y0, 0.0), (y0, h_), (y1, h_))], [(0, 0), ((y1 - y0) / 4, 0), ((y1 - y0) / 4, 1), (0, 1)], "D_Salissure")
cour.box((WX + 0.6, -11.33, 0.0), (16.6, -3.30, 0.1), "Terre", bottom=False)
cour.box((WX + 0.25, -9.6, 0.0), (WX + 0.3, -8.0, 0.08), "Fer_Forge")
cour.box((WX + 0.25, -9.6, 1.9), (WX + 0.3, -8.0, 1.96), "Fer_Forge")
for i in range(12):
    yy = -9.55 + i * 1.5 / 11
    cour.box((WX + 0.26, yy, 0.0), (WX + 0.29, yy + 0.03, 1.96), "Fer_Forge")
cour.finish()

# --------------------------------------------------------------------------------------------------------------
# Cour d'un vieux papé tout seul, dans un quartier pauvre (pas un jardin de résidence) : un chemin en terre du portail à
# la porte, du gravier pelé et des herbes autour, un vieil olivier, du lierre, une chaise en plastique laissée là. Rien d'autre.
# Cadrage (caméra Impasse) : le mur du bas cache le sol pour y > -6.4 et le haut de l'image coupe à z ~ 4.1 (y = -6.4) :
# l'olivier reste bas et au fond à gauche, la chaise est contre le mur du fond, hors de son ombre.
# Le feuillage est en vraies feuilles (pas de texture). Ses normales sont celles de la masse (PartN) : l'éclairage
# est doux et l'encrage ne souligne que les silhouettes, pas chaque feuille.
# --------------------------------------------------------------------------------------------------------------
c_veg = ensure_collection("Vegetation", work)
c_jardin = ensure_collection("Jardin", c_veg)
rngv = random.Random("vegetation")
rngj = random.Random("jardin")
SOL_J = 0.10                                   # dessus de la terre de la cour
JX0, JX1, JY0, JY1 = WX + WT, 16.6, -11.33, -3.30


class PartN(Part):
    """Part dont certains sommets portent une normale imposée (feuilles, gravier) ; faces déjà orientées, pas de recalcul"""

    def __init__(self, name, coll):
        super().__init__(name, coll)
        self.layer = self.bm.verts.layers.float_vector.new("normale")

    def vn(self, co, n):
        vert = self.bm.verts.new(co)
        vert[self.layer] = n
        return vert

    def finish(self, recalc=False):
        obj = super().finish(recalc=recalc)
        if obj is None:
            return None
        me = obj.data
        ns = [tuple(d.vector) for d in me.attributes["normale"].data]
        me.normals_split_custom_set([ns[l.vertex_index] for l in me.loops])   # (0, 0, 0) = normale d'origine
        me.attributes.remove(me.attributes["normale"])
        return obj


def rand_dir(rng):
    z, a = rng.uniform(-1, 1), rng.uniform(0, 2 * math.pi)
    k = math.sqrt(1 - z * z)
    return Vector((k * math.cos(a), k * math.sin(a), z))


def ecorce(part, pts, radii, mat, segs=12, ridges=3, depth=0.2, twist=2.0, seed=0.0, caps=True):
    """Tronc ou branche noueuse : section à côtes qui vrille le long de l'axe, bosses irrégulières"""
    pts = [Vector(p) for p in pts]
    a, rings, run = None, [], 0.0
    for i, p in enumerate(pts):
        t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        if a is None:
            a = t.cross(Vector((0, 0, 1)) if abs(t.z) < 0.9 else Vector((1, 0, 0)))
        a = (a - t * a.dot(t)).normalized()     # repère transporté : pas de retournement dans les coudes
        b = t.cross(a)
        run += (p - pts[i - 1]).length if i else 0.0
        ring = []
        for k in range(segs):
            th = 2 * math.pi * k / segs
            d = a * math.cos(th) + b * math.sin(th)
            q = p + d * radii[i] + Vector((seed, 0, 0))
            w = 1 + depth * math.cos(ridges * th + twist * run) * (0.55 + 0.9 * noise.noise(q * 1.7)) \
                + depth * (1.6 * noise.noise(Vector((q.x * 3.4, q.y * 3.4, q.z * 1.3))) + 0.5 * noise.noise(Vector((q.x * 9, q.y * 9, q.z * 3.0))))
            ring.append(part.v(p + d * radii[i] * w))
        rings.append(ring)
    for r0, r1 in zip(rings, rings[1:]):
        for k in range(segs):
            part.face([r0[k], r0[(k + 1) % segs], r1[(k + 1) % segs], r1[k]], mat, smooth=True)
    if caps:
        part.face(list(reversed(rings[0])), mat)
        part.face(rings[-1], mat)


def courbe(points, n=5):
    """Polyligne lissée (Catmull-Rom)"""
    P = [Vector(p) for p in points]
    P = [P[0] * 2 - P[1]] + P + [P[-1] * 2 - P[-2]]
    out = []
    for i in range(1, len(P) - 2):
        for k in range(n):
            t = k / n
            out.append(0.5 * (P[i] * 2 + (P[i + 1] - P[i - 1]) * t + (P[i - 1] * 2 - P[i] * 5 + P[i + 1] * 4 - P[i + 2]) * t * t
                              + (P[i] * 3 - P[i - 1] - P[i + 1] * 3 + P[i + 2]) * t * t * t))
    return out + [P[-2]]


# --- Sol : la terre battue du chemin est le sol de la cour (posé avec les murs), le gravier est en épaisseur autour ---
def chemin(x):
    """(milieu, demi-largeur) du chemin à l'abscisse x : du portail (y -8.8) à la porte de la maison (y -7.66)"""
    k = (x - JX0) / (JX1 - JX0)
    return (-8.8 + 1.14 * k - 0.55 * math.sin(2 * math.pi * k) + 0.07 * noise.noise(Vector((x * 1.3, 4.0, 0))),
            0.56 + 0.12 * noise.noise(Vector((x * 1.9, 9.0, 0))) + 0.18 * max(0.0, 1 - k * 9))


def dans_chemin(x, y, marge=0.0):
    c, w = chemin(x)
    return abs(y - c) < w + marge


OLIVE = Vector((12.40, -6.55, SOL_J))          # pied de l'olivier


def pele(x, y):
    """> 0 : le gravier est parti, la terre ressort"""
    return noise.noise(Vector((x * 0.85, y * 0.85, 6.0))) + 0.35 * noise.noise(Vector((x * 2.6, y * 2.6, 1.0))) - 0.07


def hors_gravier(x, y):
    return dans_chemin(x, y, 0.02) or (Vector((x, y, SOL_J)) - OLIVE).length < 0.62


sol = Part("Jardin_Sol", c_jardin)
ZG = SOL_J + 0.035
NX = 44
xs = [JX0 + (JX1 - JX0) * i / NX for i in range(NX + 1)]
for xa, xb in zip(xs, xs[1:]):
    (ca, wa), (cb, wb) = chemin(xa), chemin(xb)
    for s, lim in ((-1, JY0), (1, JY1)):       # de chaque côté : nappe de gravier + bord qui s'éboule sur la terre
        q = [Vector((xa, ca + s * wa, SOL_J)), Vector((xb, cb + s * wb, SOL_J)),
             Vector((xb, cb + s * (wb + 0.09), ZG)), Vector((xa, ca + s * (wa + 0.09), ZG))]
        r = [q[3], q[2], Vector((xb, lim, ZG)), Vector((xa, lim, ZG))]
        for quad in (q, r):
            face_up(sol, [sol.v(p) for p in quad], "Gravier_Fond")
    # milieu du chemin, plus clair là où il passe tous les jours
    na, nb = (0.26 + 0.09 * noise.noise(Vector((x * 2.3, 1.0, 0))) for x in (xa, xb))
    face_up(sol, [sol.v((xa, ca - na, SOL_J + 0.004)), sol.v((xb, cb - nb, SOL_J + 0.004)),
                  sol.v((xb, cb + nb, SOL_J + 0.004)), sol.v((xa, ca + na, SOL_J + 0.004))], "Terre_Battue")


def tache_sol(cx, cy, rx, ry, z, mat, seed, n=18):
    pts = []
    for i in range(n):
        th = 2 * math.pi * i / n
        k = 1 + 0.22 * noise.noise(Vector((math.cos(th) * 1.5, math.sin(th) * 1.5, seed)))
        pts.append(sol.v((cx + rx * k * math.cos(th), cy + ry * k * math.sin(th), z)))
    face_up(sol, pts, mat)


tache_sol(OLIVE.x, OLIVE.y, 0.78, 0.74, ZG + 0.004, "Terre", 3.0)               # cuvette de terre au pied de l'olivier
tache_sol(OLIVE.x + 0.05, OLIVE.y, 0.48, 0.44, ZG + 0.007, "Terre_Sombre", 5.0)
for i in range(80):                            # plaques de terre là où le gravier est parti
    x, y = rngj.uniform(JX0 + 0.5, JX1 - 0.6), rngj.uniform(JY0 + 0.4, JY1 - 0.5)
    c, w = chemin(x)
    if pele(x, y) > 0 and abs(y - c) > w + 0.35:
        k = min(1.0, (abs(y - c) - w) / 0.9)
        tache_sol(x, y, rngj.uniform(0.35, 0.75) * k, rngj.uniform(0.25, 0.5) * k, ZG + 0.002 + 0.0004 * i, rngj.choice(("Terre", "Terre", "Terre_Battue")), i)
sol.finish(recalc=False)

# Gravier : cailloux aplatis à facettes, serrés près du bord du chemin (là où le pied les pousse), quelques-uns égarés dessus
grav = PartN("Jardin_Gravier", c_jardin)
UP = Vector((0, 0, 1))


def caillou(x, y, z, r, mat, plat=0.55, doux=0.8):
    a0, m = rngj.uniform(0, 6.28), rngj.choice((5, 5, 6))
    e = rngj.uniform(0.65, 1.0)
    tilt = Vector((rngj.uniform(-0.25, 0.25), rngj.uniform(-0.25, 0.25), 1)).normalized()
    ca, sa = math.cos(a0), math.sin(a0)
    bas, haut = [], []
    for i in range(m):
        th = 2 * math.pi * i / m
        k = rngj.uniform(0.85, 1.1)
        u, v = math.cos(th) * k, math.sin(th) * k * e
        d = Vector((u * ca - v * sa, u * sa + v * ca, 0))
        nn = (UP * doux + d * (1 - doux)).normalized()
        bas.append(grav.vn(Vector((x, y, z - 0.01)) + d * r, nn))
        h = Vector((x, y, z + r * plat)) + d * r * 0.62
        h.z -= (d.x * tilt.x + d.y * tilt.y) * r * 0.6
        haut.append(grav.vn(h, (UP * 0.9 + tilt * 0.4).normalized()))
    for i in range(m):
        j = (i + 1) % m
        grav.face([bas[i], bas[j], haut[j], haut[i]], mat, smooth=True)
    grav.face(haut, mat, smooth=True)


GRAVIERS = ("Gravier", "Gravier", "Gravier", "Gravier_Clair", "Gravier_Clair", "Gravier_Sombre", "Gravier_Ocre")
n = 0
while n < 2600:
    x, y = rngj.uniform(JX0 + 0.05, JX1 - 0.05), rngj.uniform(JY0 + 0.05, JY1 - 0.05)
    if (x > 15.0 or y > -5.6) and rngj.random() < 0.6:   # jamais vu en jeu
        continue
    c, w = chemin(x)
    bord = abs(y - c) - w
    if hors_gravier(x, y) or rngj.random() < (0.93 if pele(x, y) > 0 else 0.25):
        continue
    caillou(x, y, ZG if bord > 0.09 else SOL_J + 0.01, rngj.uniform(0.022, 0.05), rngj.choice(GRAVIERS))
    n += 1
for _ in range(130):                           # égarés sur la terre
    x = rngj.uniform(JX0, 15.0)
    c, w = chemin(x)
    caillou(x, c + rngj.choice((-1, 1)) * w * rngj.uniform(0.45, 1.0), SOL_J + 0.006, rngj.uniform(0.018, 0.035), rngj.choice(GRAVIERS))
grav.finish()

# --- Olivier : tronc court, vrillé et creusé, trois charpentières, houppier taillé en masses aérées -------------------
bois = Part("Olivier_Tronc", c_veg)
feuilles = PartN("Olivier_Feuillage", c_veg)
fourche = OLIVE + Vector((0.10, 0.05, 1.12))
axe = courbe([OLIVE + Vector((-0.10, -0.04, -0.12)), OLIVE + Vector((-0.06, 0.03, 0.20)), OLIVE + Vector((0.13, -0.05, 0.62)), fourche], 11)
_n = len(axe) - 1
prof = [0.235 + 0.20 * max(0.0, 1 - i / _n * 1.9) ** 2 - 0.17 * max(0.0, i / _n - 0.78) / 0.22 for i in range(_n + 1)]
ecorce(bois, axe, prof, "Ecorce_Olivier", segs=30, ridges=7, depth=0.13, twist=4.2, seed=1.0)
for a, l in ((0.5, 0.45), (2.3, 0.5), (3.6, 0.38), (5.2, 0.5)):   # racines qui sortent de terre
    d = Vector((math.cos(a), math.sin(a), 0))
    ecorce(bois, courbe([OLIVE + d * 0.02 + UP * 0.30, OLIVE + d * 0.32 + UP * 0.09, OLIVE + d * (0.34 + l * 0.6) - UP * 0.03], 3),
           [0.13, 0.12, 0.10, 0.085, 0.07, 0.05, 0.03], "Ecorce_Olivier", segs=8, ridges=2, depth=0.15, seed=a)
# creux du vieux tronc, côté caméra (+y) : lèvre d'écorce autour d'un trou sombre
ecorce_bvh = BVHTree.FromBMesh(bois.bm)


def creux(t, k):
    """Contour en fente déchirée, penché comme la vrille du tronc, plaqué sur l'écorce"""
    e = 1 + 0.45 * noise.noise(Vector((math.cos(t) * 1.6, math.sin(t) * 1.6, 3.0)))
    x, z = 0.034 * k * e * math.cos(t), 0.19 * k * e * math.sin(t)
    a = Vector((OLIVE.x + 0.03 + x + 0.22 * z, OLIVE.y + 1.5, OLIVE.z + 0.56 + z))
    hit = ecorce_bvh.ray_cast(a, Vector((0, -1, 0)), 2.0)[0]
    return hit if hit is not None else a - Vector((0, 1.27, 0))


ts = [2 * math.pi * i / 16 for i in range(16)]
trou = [[creux(t, k) + Vector((0, d, 0)) for t in ts] for k, d in ((1.0, 0.004), (0.5, 0.012))]
for i in range(16):
    j = (i + 1) % 16
    bois.face([bois.v(trou[0][i]), bois.v(trou[1][i]), bois.v(trou[1][j]), bois.v(trou[0][j])], "Ecorce_Creux")
bois.face([bois.v(p) for p in reversed(trou[1])], "Ecorce_Creux")
lev = [creux(t, 1.2) - Vector((0, 0.010, 0)) for t in ts + ts[:1]]
ecorce(bois, lev, [0.017 + 0.016 * noise.noise(q * 9) for q in lev], "Ecorce_Olivier", segs=6, ridges=2, depth=0.25, seed=8.0, caps=False)

MASSES = [  # (décalage depuis la fourche, rayon, charpentière)
    ((-1.02, 0.10, 1.38), 0.50, 0), ((-0.72, -0.52, 1.72), 0.52, 0), ((-0.62, 0.55, 1.12), 0.42, 0), ((-1.22, -0.42, 1.02), 0.36, 0),
    ((0.05, 0.38, 1.80), 0.52, 1), ((0.12, -0.42, 2.02), 0.54, 1), ((-0.22, 0.02, 2.14), 0.46, 1),
    ((0.92, 0.18, 1.52), 0.50, 2), ((0.80, -0.48, 1.76), 0.48, 2), ((1.12, 0.62, 1.10), 0.38, 2), ((0.55, 0.72, 1.36), 0.40, 2)]
COUDES = [Vector((-0.42, 0.02, 0.62)), Vector((0.02, 0.0, 0.95)), Vector((0.45, 0.05, 0.68))]
for i, c in enumerate(COUDES):
    m = c * 0.5 + Vector((0.07 * (-1) ** i, 0.09 * (i - 1), 0.02))
    pts = courbe([fourche - UP * 0.42, fourche + m * 0.35 - UP * 0.12, fourche + m, fourche + c], 6)
    ecorce(bois, pts, [min(0.10 + 0.012 * k, 0.175 - 0.09 * k / (len(pts) - 1)) for k in range(len(pts))], "Ecorce_Olivier", segs=12, ridges=3, depth=0.14, twist=3.0, seed=20.0 + i)
# chicot d'une grosse branche coupée à la scie
ecorce(bois, [fourche + Vector((0.12, 0.1, -0.22)), fourche + Vector((0.20, 0.21, -0.12)), fourche + Vector((0.23, 0.26, -0.07))], [0.10, 0.08, 0.075], "Ecorce_Olivier", segs=9, seed=31.0)
bois.cyl(fourche + Vector((0.23, 0.26, -0.07)), fourche + Vector((0.236, 0.27, -0.062)), 0.058, "Planche", segs=9)

rngo = random.Random("olivier")


def feuille_olivier(p, d, face_n, L, W, nrm):
    """Feuille en fer de lance pliée sur sa nervure : dessus gris-vert, revers argenté"""
    s = d.cross(face_n).normalized()
    f = s.cross(d).normalized()
    bend = f * (-0.10 * L)
    def P(t, w, h):
        return p + d * (L * t) + s * w + f * h + bend * (t * t * 2)
    prof_ = [P(0, 0, 0), P(0.32, W * 0.5, W * 0.16), P(0.72, W * 0.38, W * 0.12), P(1, 0, 0), P(0.72, -W * 0.38, W * 0.12), P(0.32, -W * 0.5, W * 0.16)]
    dessus = rngo.choice(("Olivier", "Olivier", "Olivier_Clair", "Olivier_Sombre"))
    for flip, mat, k in ((False, dessus, 0.0), (True, "Olivier_Revers", 0.0025)):
        if flip:
            feuilles.face([feuilles.vn(prof_[i] - f * k, nrm) for i in (0, 5, 3, 1)], mat, smooth=True)
            continue
        vs = [feuilles.vn(q, nrm) for q in prof_]
        for quad in ((0, 1, 2, 3), (0, 3, 4, 5)):
            feuilles.face([vs[i] for i in quad], mat, smooth=True)


NB_FEUILLES = 0
for off, r, limb in MASSES:
    c = fourche + Vector(off)
    dep = fourche + COUDES[limb]
    mid = dep.lerp(c, 0.55) + Vector((rngo.uniform(-0.06, 0.06), rngo.uniform(-0.06, 0.06), -0.05))
    pts = courbe([dep - (COUDES[limb]).normalized() * 0.06, mid, c], 4)
    ecorce(bois, pts, [0.07 - 0.045 * k / (len(pts) - 1) for k in range(len(pts))], "Ecorce_Olivier", segs=7, ridges=2, depth=0.12, seed=off[0])
    # cœur plein, bosselé, couleur de feuille : sans lui, le vide derrière chaque feuille fait un trait d'encre (olivier tout noir en jeu)
    graine = rngo.random()
    decal = Vector((graine * 37.0, graine * 11.0, graine * 23.0))     # même bruit que Part.blob
    feuilles.blob(c, r * 0.70, "Olivier_Ombre", sub=3, jitter=0.55, squash=(1.0, 1.0, 0.82), seed=graine, smooth=True)
    for _ in range(int(5200 * r * r)):         # manteau de feuilles couchées sur le cœur, qui le cachent
        d = rand_dir(rngo)
        if d.z < -0.55:
            continue
        p = c + Vector((d.x, d.y, d.z * 0.82)) * r * 0.70 * (1 + 0.55 * noise.noise(d * 1.7 + decal))
        nrm = (d * 0.75 + UP * 0.45 + rand_dir(rngo) * 0.10).normalized()
        along = d.cross(rand_dir(rngo)).normalized()
        L = rngo.uniform(0.10, 0.15)
        feuille_olivier(p + d * rngo.uniform(0.022, 0.05) - along * L * 0.4, (along + d * rngo.uniform(0.1, 0.45)).normalized(), d, L, rngo.uniform(0.026, 0.036), nrm)
        NB_FEUILLES += 1
    for _ in range(int(95 * r)):              # rameaux : partent du cœur, s'ouvrent, retombent un peu au bout
        d = rand_dir(rngo)
        d.z = d.z * 0.75 + 0.18
        d.normalize()
        L = r * rngo.uniform(0.95, 1.22)
        a, b = c + d * r * rngo.uniform(0.60, 0.72), c + Vector((d.x, d.y, d.z * 0.85)) * L
        pend = rngo.uniform(0.04, 0.13)
        n_ = 6
        axis = (b - a).normalized()
        side0 = axis.cross(rand_dir(rngo)).normalized()
        for k in range(n_ + 1):
            t = k / n_
            p = a.lerp(b, t) - UP * pend * t * t
            nrm = ((p - c).normalized() * 0.75 + UP * 0.45 + rand_dir(rngo) * 0.10).normalized()
            if k == n_:                        # feuille du bout
                feuille_olivier(p, (axis - UP * 0.25).normalized(), nrm, 0.13, 0.027, nrm)
                NB_FEUILLES += 1
                continue
            side = Matrix.Rotation(k * math.pi / 2, 3, axis) @ side0   # paires opposées, croisées d'un étage à l'autre
            for s in (-1, 1):
                dl = (axis * 0.62 + side * s * 0.85 + rand_dir(rngo) * 0.18).normalized()
                feuille_olivier(p, dl, nrm, rngo.uniform(0.095, 0.145), rngo.uniform(0.022, 0.032), nrm)
                NB_FEUILLES += 1
for _ in range(60):                            # feuilles tombées au pied
    a, q = rngo.uniform(0, 6.28), 0.35 + 0.75 * rngo.random()
    p = Vector((OLIVE.x + q * math.cos(a), OLIVE.y + q * math.sin(a), ZG + 0.014))
    feuille_olivier(p, Vector((math.cos(a * 7), math.sin(a * 7), 0)), UP, 0.12, 0.028, UP)
bois.finish()
feuilles.finish()


# --- Lierre : tiges ligneuses qui montent du sol, feuilles lobées qui se recouvrent comme des tuiles, vrilles qui pendent -
lierre = PartN("Lierre_Mur", c_veg)
tiges = Part("Lierre_Tiges", c_veg)
rngl = random.Random("lierre")
TOP = WH + 0.12
LOBES = [(0.0, 0.02), (0.30, 0.17), (0.36, -0.06), (0.58, -0.30), (0.30, -0.50), (0.0, -0.92), (-0.30, -0.50), (-0.58, -0.30), (-0.36, -0.06), (-0.30, 0.17)]


def feuille_lierre(p, n, bas, taille, mat, nrm, releve=0.35):
    """Feuille à cinq lobes : pointe vers « bas », décollée du support au bout, nervure en creux"""
    bas = (bas - n * bas.dot(n)).normalized()
    y = -(bas * math.cos(releve) + n * math.sin(releve))
    x = y.cross(n).normalized() * -1
    f = x.cross(y).normalized()
    if f.dot(n) < 0:
        f = -f
    pts = [lierre.vn(p + x * (u * taille) + y * (v * taille) + f * (0.10 * taille * abs(u) * 2), nrm) for u, v in LOBES]
    centre = lierre.vn(p + y * (-0.30 * taille), nrm)
    m = len(pts)
    sens = (pts[1].co - centre.co).cross(pts[2].co - centre.co).dot(f) > 0
    for i in range(m):
        tri = [centre, pts[i], pts[(i + 1) % m]]
        lierre.face(tri if sens else tri[::-1], mat, smooth=True)


def mat_lierre(jeune):
    if rngl.random() < 0.10 + 0.45 * jeune:
        return "Lierre_Clair"
    return rngl.choice(("Lierre", "Lierre", "Lierre", "Lierre_Sombre"))


def pan_lierre(o, t, n, u0, u1, couvre, pas=0.078, saillie=0.05):
    """Lierre sur un pan de mur : o + t * u + z. couvre(u, z) > 0 : épaisseur de couverture (m) à partir du bord"""
    pt = lambda u, z, d: o + t * u + n * d + UP * z
    dist = lambda z: saillie if z > WH - 0.12 else 0.0   # le chaperon dépasse du mur
    # fond d'ombre sous les feuilles, seulement là où c'est dense
    g = 0.12
    nu, nz = int((u1 - u0) / g), int(TOP / g)
    for i in range(nu):
        for j in range(nz):
            ua, za = u0 + i * g, j * g
            if min(couvre(ua, za), couvre(ua + g, za), couvre(ua, za + g), couvre(ua + g, za + g)) > 0.10:
                q = [pt(a, z, 0.014 + dist(z)) for a, z in ((ua, za), (ua + g, za), (ua + g, za + g), (ua, za + g))]
                if (q[1] - q[0]).cross(q[2] - q[0]).dot(n) < 0:
                    q.reverse()
                lierre.face([lierre.vn(p, n) for p in q], "Lierre_Ombre", smooth=True)
    z = 0.06
    while z < TOP:                             # de bas en haut : la feuille du dessus recouvre celle du dessous
        u = u0 + rngl.uniform(0, pas)
        while u < u1:
            uu, zz = u + rngl.uniform(-0.4, 0.4) * pas, z + rngl.uniform(-0.4, 0.4) * pas
            k = couvre(uu, zz)
            if k > 0 and rngl.random() < min(1.0, 0.35 + k * 4):
                jeune = max(0.0, 1 - k * 5)
                a = rngl.gauss(0, 0.5)
                bas = -UP * math.cos(a) + t * math.sin(a)
                d = 0.03 + dist(zz) + min(0.09, k * 0.12) * rngl.uniform(0.3, 1.0)
                nrm = (n * 0.8 + UP * 0.35 + rand_dir(rngl) * 0.22).normalized()
                feuille_lierre(pt(uu, zz, d), n, bas, rngl.uniform(0.115, 0.165) * (1 - 0.4 * jeune), mat_lierre(jeune), nrm, rngl.uniform(0.15, 0.55))
            u += pas
        z += pas * 0.92


def tige(o, t, n, u, z0, z1, derive, r=0.016):
    pts, uu, z = [], u, z0
    while z < z1:
        pts.append(o + t * uu + n * (0.018 + (0.05 if z > WH - 0.12 else 0)) + UP * z)
        uu += derive * 0.16 + rngl.uniform(-0.055, 0.055)
        z += 0.16
    if len(pts) > 2:
        ecorce(tiges, pts, [r * (1 - 0.6 * i / len(pts)) for i in range(len(pts))], "Lierre_Tige", segs=5, ridges=2, depth=0.15, seed=u)


def vrille(o, t, n, u, z, L):
    """Brin qui pend sous le rideau, petites feuilles alternées de plus en plus petites"""
    pts, k = [], 0
    while k * 0.09 < L:
        pts.append(o + t * (u + 0.03 * math.sin(k * 0.9 + u)) + n * (0.05 + 0.012 * k) + UP * (z - k * 0.09))
        k += 1
    if len(pts) < 3:
        return
    tiges.tube(pts, 0.006, "Lierre_Tige", segs=3)
    for i, p in enumerate(pts):
        s = 1 if i % 2 else -1
        feuille_lierre(p + n * 0.01, n, -UP * 0.8 + t * s * 0.7, 0.105 * (1 - 0.5 * i / len(pts)), mat_lierre(0.7), (n * 0.8 + UP * 0.4).normalized(), 0.3)


def dessus_lierre(o, t, n, u0, u1, prof_, dens):
    """Sur le chaperon : feuilles à plat en coussin, qui passent par-dessus le mur (n : vers la rue)"""
    u = u0
    while u < u1:
        k = dens(u)
        if k > 0:
            for _ in range(int(2 + 7 * min(1.0, k))):
                d = rngl.uniform(-prof_, 0.07)
                a = rngl.uniform(-0.9, 0.9)
                nn = (UP + n * 0.35 * rngl.random()).normalized()
                p = o + t * (u + rngl.uniform(-0.05, 0.05)) + n * d + UP * (TOP + 0.02 + rngl.uniform(0, 0.12) * min(1.0, k))
                feuille_lierre(p, nn, n * math.cos(a) + t * math.sin(a), rngl.uniform(0.11, 0.165), mat_lierre(0.15), (UP * 0.9 + n * 0.3 + rand_dir(rngl) * 0.2).normalized(), rngl.uniform(-0.1, 0.35))
        u += 0.085


# 1. Mur de la rue, côté chaussée : deux pieds qui grimpent, un rideau irrégulier qui retombe du chaperon
O_RUE, T_RUE, N_RUE = Vector((WX, 0, 0)), Vector((0, 1, 0)), Vector((-1, 0, 0))
PIEDS_RUE = ((-4.35, 0.62), (-6.95, 0.42), (-10.75, 0.38))   # (y, demi-largeur à mi-hauteur)


def tombe(u, seed):
    """Longueur du rideau sous le chaperon"""
    return 0.55 + 1.15 * noise.noise(Vector((u * 0.75, seed, 0))) + 0.35 * noise.noise(Vector((u * 3.1, seed, 5.0)))


def couvre_rue(u, z):
    k = tombe(u, 2.0) - (TOP - z)
    for y, w in PIEDS_RUE:
        k = max(k, w * (0.35 + 0.65 * z / WH) - abs(u - y - 0.12 * math.sin(z * 2.2)))
    return k + 0.16 * noise.noise(Vector((u * 5.0, z * 5.0, 1.0)))


for ua, ub in ((-7.95, -3.42), (-11.25, -9.68)):
    pan_lierre(O_RUE, T_RUE, N_RUE, ua, ub, couvre_rue)
    dessus_lierre(O_RUE, T_RUE, N_RUE, ua, ub, 0.62, lambda u: 0.45 + 1.3 * noise.noise(Vector((u * 0.75, 2.0, 0))) + max(0.6 * (1 - abs(u - y) / (w + 0.3)) for y, w in PIEDS_RUE))
    u = ua + 0.2
    while u < ub:
        if tombe(u, 2.0) > 0.25:
            vrille(O_RUE, T_RUE, N_RUE, u, TOP - tombe(u, 2.0) + 0.1, rngl.uniform(0.2, 0.6))
        u += rngl.uniform(0.25, 0.6)
for y, w in PIEDS_RUE:
    for k in range(4):
        tige(O_RUE, T_RUE, N_RUE, y + rngl.uniform(-0.1, 0.1), 0.0, rngl.uniform(1.6, 2.5), rngl.uniform(-0.5, 0.5) * w, rngl.uniform(0.014, 0.026))

# 2. Mur du fond de la cour (face vue par la caméra, au-dessus du potager)
O_FOND, T_FOND, N_FOND = Vector((0, JY0, 0)), Vector((1, 0, 0)), Vector((0, 1, 0))


def couvre_fond(u, z):
    k = tombe(u, 11.0) - 0.05 - (TOP - z)
    k = max(k, 0.55 * (0.3 + 0.7 * z / WH) - abs(u - 9.75 - 0.15 * math.sin(z * 2)))
    return k + 0.16 * noise.noise(Vector((u * 5.0, z * 5.0, 9.0)))


pan_lierre(O_FOND, T_FOND, N_FOND, JX0 + 0.04, 15.2, couvre_fond, pas=0.09)
dessus_lierre(O_FOND, T_FOND, N_FOND, JX0 + 0.04, 15.2, 0.55, lambda u: 0.35 + 1.3 * noise.noise(Vector((u * 0.75, 11.0, 0))))
for k in range(3):
    tige(O_FOND, T_FOND, N_FOND, 9.72 + rngl.uniform(-0.1, 0.1), 0.05, 2.3, rngl.uniform(-0.2, 0.4), 0.02)
lierre.finish()
tiges.finish()


# --- La chaise du papé : monobloc en plastique jauni, sale, un pied enfoncé, dos au mur du fond, au soleil
chaise = Part("Chaise_Papet", c_jardin)
M = (Matrix.Translation((11.75, -10.72, SOL_J + 0.05)) @ Matrix.Rotation(0.22 - math.pi / 2, 4, "Z") @ Matrix.Rotation(0.07, 4, "X") @ Matrix.Rotation(0.04, 4, "Y"))
q = lambda x, y, z: M @ Vector((x, y, z))
PL = "Plastique_Jauni"


def obm(mn, mx, mat):
    """Boîte dans le repère de la chaise"""
    (x0, y0, z0), (x1, y1, z1) = mn, mx
    chaise.prism([q(x0, y0, z0), q(x1, y0, z0), q(x1, y1, z0), q(x0, y1, z0)], M.to_3x3() @ Vector((0, 0, z1 - z0)), mat)


obm((-0.22, -0.21, 0.42), (0.20, 0.21, 0.445), PL)
for x, y, dx, dy in ((-0.20, -0.20, -0.04, -0.04), (-0.20, 0.20, -0.04, 0.04), (0.18, -0.19, 0.06, -0.03), (0.18, 0.19, 0.06, 0.03)):
    chaise.cyl(q(x + dx, y + dy, -0.03), q(x, y, 0.43), 0.022, PL, segs=6, r1=0.026)
    chaise.cyl(q(x + dx, y + dy, -0.03), q(x + dx * 0.72, y + dy * 0.72, 0.10), 0.0245, "Crasse", segs=6, r1=0.025, caps=False)   # boue
for i in range(6):                             # lattes du dossier, une a sauté
    y = -0.175 + 0.07 * i
    if i == 3:
        continue
    chaise.prism([q(0.19, y - 0.022, 0.44), q(0.19, y + 0.022, 0.44), q(0.30, y * 1.05 + 0.022, 0.80), q(0.30, y * 1.05 - 0.022, 0.80)], M.to_3x3() @ Vector((0.016, 0, 0)), PL)
chaise.tube(courbe([q(0.24, -0.22, 0.60), q(0.31, -0.19, 0.79), q(0.325, 0, 0.86), q(0.31, 0.19, 0.79), q(0.24, 0.22, 0.60)], 4), 0.022, PL, segs=8)
for s in (-1, 1):                              # accoudoirs
    chaise.tube(courbe([q(0.26, s * 0.225, 0.62), q(0.0, s * 0.25, 0.645), q(-0.21, s * 0.24, 0.62), q(-0.235, s * 0.225, 0.42)], 4), 0.02, PL, segs=8)
for cx, cy, rx_, ry_ in ((0.09, 0.05, 0.09, 0.12), (-0.10, -0.10, 0.07, 0.05)):   # eau de pluie séchée sur l'assise
    chaise.prism([q(cx + rx_ * math.cos(t) * rngj.uniform(0.7, 1), cy + ry_ * math.sin(t) * rngj.uniform(0.7, 1), 0.4455) for t in [2 * math.pi * i / 9 for i in range(9)]],
                 M.to_3x3() @ Vector((0, 0, 0.0015)), "Salissure")
chaise.finish()

# Mur du fond de la cour : jamais uni non plus (enduit tombé, bas noirci, coulures sous le chaperon)
mur = Part("Cour_Mur_Usure", c_jardin)
for x, z, rx_, rz_ in ((11.7, 1.25, 0.75, 0.42), (13.6, 0.75, 0.5, 0.4), (10.9, 0.55, 0.4, 0.22), (15.0, 1.6, 0.45, 0.3)):
    pts = []
    for i in range(16):
        t = 2 * math.pi * i / 16
        k = 1 + 0.55 * noise.noise(Vector((math.cos(t) * 1.8, math.sin(t) * 1.8, x)))
        pts.append((x + rx_ * k * math.cos(t), JY0, z + rz_ * k * math.sin(t)))
    mur.prism(pts, (0, 0.004, 0), "Mortier_Vieux")
    contour, zz, rang = [(px, pz) for px, _, pz in pts], z - rz_ * 1.6, 0
    while zz < z + rz_ * 1.6:                  # moellons en rangs irréguliers dans l'enduit tombé
        h, xx = rngj.uniform(0.11, 0.16), x - rx_ * 1.6 + 0.1 * (rang % 2)
        while xx < x + rx_ * 1.6:
            L = rngj.uniform(0.14, 0.30)
            coins = [(xx + 0.012, zz + 0.012), (xx + L - 0.012, zz + 0.012), (xx + L - 0.012, zz + h - 0.012), (xx + 0.012, zz + h - 0.012)]
            if all(inside_poly(contour, u, v) for u, v in coins):
                mur.prism([(u + rngj.uniform(-0.012, 0.012), JY0, v + rngj.uniform(-0.01, 0.01)) for u, v in coins],
                          (0, rngj.uniform(0.012, 0.026), 0), rngj.choice(("Moellon", "Moellon", "Moellon_Sombre", "Pierre_Apparente")))
            xx += L
        zz += h
        rang += 1
nj = (JX1 - JX0) / 4
quad_uv([(x, JY0 + 0.012, z) for x, z in ((JX1, SOL_J), (JX0, SOL_J), (JX0, 1.1), (JX1, 1.1))], [(0, 0), (nj, 0), (nj, 1), (0, 1)], "D_Salissure")
quad_uv([(x, JY0 + 0.014, z) for x, z in ((JX1, WH - 1.5), (JX0, WH - 1.5), (JX0, WH), (JX1, WH))], [(0, 0), (nj * 0.8, 0), (nj * 0.8, 1), (0, 1)], "D_Coulure_Large")
mur.finish()

# Herbes folles : pied des murs de la rue en impasse, joints des caniveaux, génoises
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
    tuft(WX - 0.08, rngv.uniform(-11.2, -3.4), 0.0, rngv.uniform(0.8, 1.4))
for _ in range(10):
    tuft(-7.62 + 0.05, rngv.uniform(-13.2, -6.2), 0.0, rngv.uniform(0.7, 1.2))
for _ in range(10):
    tuft(8.4, rngv.uniform(-23.0, -12.0), 0.0, rngv.uniform(0.7, 1.2))
for _ in range(14):   # dans les joints des caniveaux, côté chaussée
    x0, x1, y0, y1, street = rngv.choice(CANIVEAUX)
    tuft(x0 + 0.02 if street == "-x" else x1 - 0.02, rngv.uniform(y0 + 0.3, y1 - 0.3), -0.02, rngv.uniform(0.5, 0.9))
for _ in range(10):   # côté caméra, au pied des façades
    tuft(rngv.choice((9.55, -9.8)), rngv.uniform(6.5, 22.0), -0.01, rngv.uniform(0.6, 1.1))
for x, y, z in ((-9.9, -9.5, 3.72), (-11.2, -6.4, 3.72), (17.0, -13.4, 5.82), (-7.7, -4.0, 3.64)):   # sur les génoises
    tuft(x, y, z, 1.3)
for _ in range(120):   # cour : herbes dans la terre nue, au bord du chemin, au pied des murs et de l'olivier
    x, y = rngv.uniform(JX0 + 0.15, JX1 - 0.3), rngv.uniform(JY0 + 0.08, JY1 - 0.1)
    c_, w_ = chemin(x)
    if abs(y - c_) < w_:
        y = c_ + math.copysign(w_ + rngv.uniform(0.03, 0.2), y - c_)
    elif pele(x, y) < -0.1 and y - JY0 > 0.35 and (Vector((x, y, SOL_J)) - OLIVE).length > 0.9:
        continue
    tuft(x, y, SOL_J, rngv.uniform(0.6, 1.5))
grass.finish()

# --------------------------------------------------------------------------------------------------------------
# Cages : échafaudages de chantier calés au centimètre sur les buts de la référence. Pas de contreplaqué dans le but :
# le fond et les côtés restent ouverts sur l'échafaudage ; seules les faces des flancs tournées vers le terrain sont
# en contreplaqué. La cage droite se prolonge le long de la façade de Bat_ButDroite jusqu'à la ruelle (G_EXT)
# --------------------------------------------------------------------------------------------------------------
c_cage = ensure_collection("Cages", work)
G_MOUTH, G_SIDE_OUT, G_BACK, G_BACK_OUT = 8.655, 9.321, 9.311, 10.311   # profondeurs (|x|) de la référence
G_HALF, G_HALF_OUT, HC = 1.65, 2.65, 2.3                                # demi-largeurs (|y|), hauteur du plateau
TR = 0.024                                                              # rayon des tubes
# Prolongements : côté (1 gauche, -1 droite) -> (y du dernier montant, profondeur |x| du fond prolongé). Le fond
# avance un peu (verrière et descente d'eau de Bat_ButDroite) ; il s'arrête avant Maison_BasDroite, plus avancée
G_EXT = {-1: (5.2, 10.1)}
rngc2 = random.Random("cages")
for s, name in ((1, "Cage_Gauche"), (-1, "Cage_Droite")):
    cg = Part(name, c_cage)

    def cbox(d0, d1, y0, y1, z0, z1, mat, bevel=0.0):
        cg.box((s * d0, y0, z0), (s * d1, y1, z1), mat, bevel=bevel)     # box() remet min et max dans l'ordre

    def tube(d0, y0, z0, d1, y1, z1, r=TR, mat="Echafaudage"):
        cg.cyl((s * d0, y0, z0), (s * d1, y1, z1), r, mat, segs=6)

    def collier(d, y, z):
        cg.box((s * d - 0.045, y - 0.045, z - 0.03), (s * d + 0.045, y + 0.045, z + 0.03), "Collier")

    def spread(y0, y1, step=1.4):
        n = max(1, math.ceil((y1 - y0) / step - 1e-6))
        return [y0 + (y1 - y0) * k / n for k in range(1, n + 1)]

    # Montants (devant aux angles et de part et d'autre de l'ouverture, derrière tous les 1.3 m), socles et cales
    yA, yC = -G_HALF_OUT + 0.05, G_HALF_OUT - 0.05
    dF, dB = G_MOUTH + 0.04, G_BACK_OUT - 0.05
    ext = s in G_EXT
    yB, dE = (G_EXT[s][0], G_EXT[s][1] - 0.05) if ext else (yC, dB)
    posts = [(dF, y) for y in (yA, -G_HALF - 0.04, G_HALF + 0.04, yC)]
    posts += [(dB, y) for y in (yA, -1.3, 0.0, 1.3, yC)]
    posts += [(G_SIDE_OUT + 0.02, yA)]
    if ext:
        posts += [(dF, y) for y in spread(yC, yB)] + [(dE, y) for y in spread(yC, yB)] + [((dF + dE) / 2, yB)]
    else:
        posts += [(G_SIDE_OUT + 0.02, yC)]
    for d, y in posts:
        tube(d, y, 0.0, d, y, HC + 1.05)
        cbox(d - 0.08, d + 0.08, y - 0.08, y + 0.08, 0.0, 0.012, "Metal")
        cbox(d - 0.12, d + 0.12, y - 0.1, y + 0.1, 0.0, 0.006, "Planche_Echaf")
    # Lisses (en bas, au plateau, garde-corps à 0.5 et 1 m au-dessus du plateau). Pas de lisse basse devant
    # l'ouverture du but, ni au fond du prolongement (les portes de la façade restent accessibles)
    for z in (0.12, HC - 0.06, HC + 0.5, HC + 1.0):
        for ya, yb in (((yA, -G_HALF - 0.04), (G_HALF + 0.04, yB)) if z < HC - 0.1 else ((yA, yB),)):
            tube(dF, ya, z, dF, yb, z)
        tube(dB, yA, z, dB, yC, z)
        if ext and z > 0.2:
            tube(dB, yC, z, dE, yC, z)
            tube(dE, yC, z, dE, yB, z)
        tube(dF, yA, z, dB, yA, z)
        tube(dF, yB, z, dE, yB, z)
    for d, y in posts:
        for z in (HC - 0.06, HC + 1.0):
            collier(d, y, z)
    # Diagonales sur le fond et les flancs (côté extérieur)
    tube(dB + 0.03, yA, 0.15, dB + 0.03, 0.0, HC - 0.1, r=0.02)
    tube(dB + 0.03, 0.0, HC - 0.1, dB + 0.03, yC, 0.15, r=0.02)
    if ext:
        tube(dE + 0.03, yC, HC - 0.1, dE + 0.03, yB, 0.9, r=0.02)
    tube(dF, yA - 0.03, 0.15, dB, yA - 0.03, HC - 0.1, r=0.02)
    tube(dF, yB + 0.03, 0.15, dE, yB + 0.03, HC - 0.1, r=0.02)
    # Plateau en planches d'échafaudage (embouts en tôle), plinthes
    yEnd = yB + 0.03
    y = -G_HALF_OUT + 0.02
    while y < yEnd - 0.1:
        w = min(0.24, yEnd - y)
        back = G_BACK_OUT if y + w <= G_HALF_OUT + 0.001 else dE + 0.05
        cbox(G_MOUTH - 0.02, back, y, y + w - 0.012, HC, HC + 0.045, rngc2.choice(("Planche_Echaf", "Planche_Echaf", "Bois_Vieux")))
        cbox(G_MOUTH - 0.03, G_MOUTH - 0.02, y, y + w - 0.012, HC, HC + 0.045, "Metal")
        y += w
    cbox(G_MOUTH - 0.04, G_MOUTH, -G_HALF_OUT, yEnd + 0.02, HC + 0.045, HC + 0.2, "Planche_Echaf")
    cbox(G_MOUTH, G_BACK_OUT, -G_HALF_OUT, -G_HALF_OUT + 0.03, HC + 0.045, HC + 0.2, "Planche_Echaf")
    cbox(G_MOUTH, dE + 0.05, yEnd - 0.01, yEnd + 0.02, HC + 0.045, HC + 0.2, "Planche_Echaf")
    # Contreplaqué : seulement les faces des flancs tournées vers le terrain (une plaque plus vieille, grise),
    # chant visible, vis
    for sy in (-1, 1):
        cbox(G_MOUTH - 0.018, G_MOUTH, sy * (G_HALF + 0.018), sy * G_HALF_OUT, 0.004, HC - 0.06,
             "Contreplaque" if sy * s > 0 else "Contreplaque_Gris")
        cbox(G_MOUTH - 0.022, G_MOUTH - 0.018, sy * (G_HALF + 0.018), sy * (G_HALF + 0.034), 0.004, HC - 0.06, "Contreplaque_Chant")
        for zz in (0.3, 1.1, 1.9):                                                                                # vis
            for yy in (G_HALF + 0.1, G_HALF_OUT - 0.1):
                cbox(G_MOUTH - 0.022, G_MOUTH - 0.018, sy * yy - 0.012, sy * yy + 0.012, zz, zz + 0.024, "Metal")
    # L'ouverture du but est encadrée à la bombe, gros trait, à la couleur de l'équipe qui le défend (le rectangle au sol est
    # dans Sol_Bas) : contreplaqué, chant du plateau, montants. Rien au-dessus du plateau ni sur les garde-corps
    coul = "Bleu" if s > 0 else "Rouge"
    for sy in (-1, 1):
        tube(dF, sy * (G_HALF + 0.04), 0.012, dF, sy * (G_HALF + 0.04), HC - 0.01, r=TR + 0.003, mat="Bombe_" + coul)
    LB = 0.26                                                             # demi-largeur du trait, brouillard compris (coeur : 40 %)
    for k_, (y0_, y1_, z0_, z1_, d_, vert) in enumerate(((-G_HALF - 0.17 - LB, -G_HALF - 0.17 + LB, 0.02, HC, G_MOUTH - 0.027, True),
                                                       (G_HALF + 0.17 - LB, G_HALF + 0.17 + LB, 0.02, HC, G_MOUTH - 0.027, True),
                                                       (-G_HALF - 0.32, G_HALF + 0.32, HC, HC + 0.2, G_MOUTH - 0.046, False))):
        y0_, y1_ = (max(y0_, -G_HALF_OUT), min(y1_, G_HALF_OUT))
        lo, hi = k_ / 3, (k_ + 1) / 3
        if vert:                                                          # coupé au bord de l'ouverture : la peinture s'arrête avec la plaque
            a_, c_ = (y0_, min(y1_, -G_HALF - 0.018)) if y0_ < 0 else (max(y0_, G_HALF + 0.018), y1_)
            v = [lo + (hi - lo) * (q - (y0_ if y0_ < 0 else y1_ - 2 * LB)) / (2 * LB) for q in (a_, c_)]
            pts, uvs = [(a_, z0_), (c_, z0_), (c_, z1_), (a_, z1_)], [(0, v[0]), (0, v[1]), (1, v[1]), (1, v[0])]
        else:
            m_, h_ = (lo + hi) / 2, (hi - lo) * 0.2 / (4 * LB)
            pts, uvs = [(y0_, z0_), (y1_, z0_), (y1_, z1_), (y0_, z1_)], [(0, m_ - h_), (1, m_ - h_), (1, m_ + h_), (0, m_ + h_)]
        if s > 0:                                                         # face tournée vers le terrain
            pts, uvs = pts[::-1], uvs[::-1]
        quad_uv([(s * d_, y, z) for y, z in pts], uvs, "D_Bombe__" + coul)
    # Sur le plateau : sacs de ciment, seau, pile de contreplaqué, rubalise sur le garde-corps
    for k_ in range(3):
        c = Vector((s * rngc2.uniform(9.2, 10.0), rngc2.uniform(-2.2, 2.2), HC + 0.045))
        coussin(cg, Matrix.Rotation(rngc2.uniform(-0.5, 0.5) + 1.57 * rngc2.randrange(2), 4, "Z"), c, 0.29, 0.19, 0.14, rngc2, bande=None)
    c = Vector((s * 9.7, rngc2.uniform(-1.5, 1.5), HC + 0.045))
    cg.cyl(c, c + Vector((0, 0, 0.3)), 0.15, "Panneau_Jaune", segs=10, r1=0.17)
    cbox(9.8, 10.2, -0.6, 0.62, HC + 0.045, HC + 0.17, "Contreplaque", bevel=0.01)
    # Rubalise nouée aux poteaux du garde-corps, détendue ; le dernier bout pend dans le vide
    rb = cg
    noeuds = [(-G_HALF_OUT + 0.05, 0.96), (-1.0, 0.74), (0.9, 0.93), (G_HALF_OUT - 0.05, 0.80)] + ([(yB - 0.1, 0.95)] if ext else [])
    for (ya, za), (yb, zb) in zip(noeuds, noeuds[1:]):
        rubalise((s * (G_MOUTH - 0.035), ya, HC + za), (s * (G_MOUTH - 0.035), yb, HC + zb), sag=0.05 * (yb - ya))
    ya, za = noeuds[-1]
    rubalise((s * (G_MOUTH - 0.035), ya, HC + za), (s * (G_MOUTH - 0.10), ya - 0.12, HC + za - 0.75), sag=0.0)
    cg.finish()

# --------------------------------------------------------------------------------------------------------------
# Fil nu en travers de la rue, dans le champ de la caméra, avec une paire de baskets pendue par les lacets : tendu
# entre une barre en fer serrée sur l'échafaudage de la cage gauche et une barre en fer scellée sur la façade du bar
# --------------------------------------------------------------------------------------------------------------
fb = Part("Fil_Baskets", c_tu)


def isolateur(p):
    fb.cyl(p - Vector((0, 0, 0.04)), p + Vector((0, 0, 0.04)), 0.035, "Isolateur", segs=8)
    fb.cyl(p + Vector((0, 0, 0.04)), p + Vector((0, 0, 0.06)), 0.045, "Isolateur", segs=8)


def barre_fer_mur(b, side, u, z0, z1, out=0.42):
    """Fer plat scellé au mur par trois pattes, potence en haut, isolateur au bout ; renvoie le point d'accroche"""
    for zz in (z0 + 0.05, (z0 + z1) / 2, z1 - 0.05):
        side_box(fb, b, side, u - 0.012, u + 0.012, zz - 0.012, zz + 0.012, 0.0, 0.08, "Fer")
        ln = random.Random(f"{zz:.2f}").uniform(0.15, 0.4)
        side_prism(fb, b, side, [(u - 0.012, zz - 0.012), (u + 0.012, zz - 0.012), (u + 0.004, zz - 0.012 - ln), (u - 0.004, zz - 0.012 - ln)],
                   0.0, 0.003, "Rouille")
        anchor(sp(b, side, u, zz, 0.0), f"{b['name']} {side} barre du fil aux baskets")
    side_box(fb, b, side, u - 0.02, u + 0.02, z0, z1, 0.08, 0.095, "Fer")
    side_box(fb, b, side, u - 0.012, u + 0.012, z1 - 0.03, z1, 0.08, out, "Fer")
    fb.tube([sp(b, side, u, z1 - 0.3, 0.09), sp(b, side, u, z1 - 0.03, out * 0.7)], 0.009, "Fer", segs=4)
    p = sp(b, side, u, z1 + 0.04, out - 0.03)
    isolateur(p)
    return p


def barre_fer_echafaudage(x, y, z0, z1, arm):
    """Barre en fer (cornière rouillée) serrée par deux colliers sur un montant d'échafaudage, potence vers la rue"""
    fb.box((x + 0.026, y - 0.02, z0), (x + 0.046, y + 0.02, z1), "Fer")
    for zz in (z0 + 0.15, z0 + 0.6):
        fb.box((x - 0.04, y - 0.04, zz - 0.03), (x + 0.06, y + 0.04, zz + 0.03), "Collier")
    tip = Vector((x + arm[0], y + arm[1], z1 - 0.02))
    fb.tube([Vector((x + 0.036, y, z1 - 0.02)), tip], 0.012, "Fer", segs=4)
    fb.tube([Vector((x + 0.036, y, z1 - 0.35)), Vector((x, y, z1 - 0.02)).lerp(tip, 0.6)], 0.008, "Fer", segs=4)
    p = tip + Vector((0, 0, 0.06))
    isolateur(p)
    return p


def obox(part, M, mn, mx, mat):
    """Pavé dans un repère local M (local -> monde), pour les objets penchés"""
    base = [M @ Vector((mn[0], mn[1], mn[2])), M @ Vector((mx[0], mn[1], mn[2])), M @ Vector((mx[0], mx[1], mn[2])),
            M @ Vector((mn[0], mx[1], mn[2]))]
    part.prism(base, M.to_3x3() @ Vector((0, 0, mx[2] - mn[2])), mat)


def sneaker(M, k=1.3):
    """Basket montante dans son repère : X = longueur (pointe en +X), Z = hauteur, semelle en z = 0"""
    L, W = 0.3 * k, 0.11 * k
    #           x     demi-largeur  dessus (tige) ; la semelle déborde un peu
    coupes = ((0.00, 0.30, 0.085), (0.05, 0.40, 0.100), (0.18, 0.44, 0.102), (0.36, 0.42, 0.096), (0.52, 0.45, 0.082),
              (0.68, 0.49, 0.066), (0.84, 0.46, 0.056), (0.94, 0.34, 0.046), (0.995, 0.16, 0.036))

    def anneaux(section, mats):
        rings = [[fb.v(M @ Vector(p)) for p in section(*c)] for c in coupes]
        n = len(rings[0])
        for i_, (a, c) in enumerate(zip(rings, rings[1:])):
            for q in range(n):
                fb.face([a[q], a[(q + 1) % n], c[(q + 1) % n], c[q]], mats(i_, q), smooth=True)
        fb.face(list(reversed(rings[0])), mats(0, 0))
        fb.face(rings[-1], mats(len(rings) - 2, 0))
    anneaux(lambda x, w, h: [(x * L, s_ * (w + 0.05) * W, z_ * k) for s_, z_ in ((-1, 0.004), (1, 0.004), (1.04, 0.030), (-1.04, 0.030))], lambda i_, q: "Semelle")
    # tige bombée : flancs, puis dessus ; bout et talon en blanc, le reste en couleur
    anneaux(lambda x, w, h: [(x * L, s_ * w * W, (0.028 + (h - 0.028) * z_) * k) for s_, z_ in
                             ((-1, 0), (1, 0), (1.03, 0.45), (0.78, 0.85), (0.3, 1.0), (-0.3, 1.0), (-0.78, 0.85), (-1.03, 0.45))],
            lambda i_, q: "Basket_Blanc" if i_ >= 6 or (q in (3, 4, 5) and i_ >= 3) else "Basket_Rouge")
    # col montant et son ouverture sombre
    n = 10
    cols = []
    for x, rx, ry, z in ((0.185, 0.185, 0.43, 0.085), (0.18, 0.175, 0.40, 0.125), (0.175, 0.185, 0.42, 0.150), (0.175, 0.145, 0.31, 0.150), (0.18, 0.12, 0.26, 0.115)):
        cols.append([fb.v(M @ Vector((x * L + rx * L * math.cos(2 * math.pi * q / n), ry * W * math.sin(2 * math.pi * q / n),
                                      (z + 0.008 * math.cos(2 * math.pi * q / n)) * k))) for q in range(n)])
    for i_, (a, c) in enumerate(zip(cols, cols[1:])):
        for q in range(n):
            fb.face([a[q], a[(q + 1) % n], c[(q + 1) % n], c[q]], ("Basket_Rouge", "Basket_Blanc", "Basket_Blanc", "Gaine")[i_], smooth=i_ < 2)
    fb.face(cols[-1], "Gaine")
    for q, x in enumerate((0.40, 0.48, 0.56)):                     # lacets
        z = (0.101 - 0.011 * q) * k
        obox(fb, M @ Matrix.Translation((x * L, 0, z)) @ Matrix.Rotation(0.18, 4, "Y") @ Matrix.Rotation(0.2 * (-1) ** q, 4, "Z"),
             (-0.007 * k, -0.30 * W, -0.004 * k), (0.007 * k, 0.30 * W, 0.004 * k), "Semelle")
    return M @ Vector((0.2 * L, 0.0, 0.13 * k))                    # col (lacets)


def baskets(hook):
    """Paire de baskets pendue par les lacets noués sur le fil, pointes en bas, un peu tournées l'une de l'autre
    (un peu plus grandes que nature : la caméra est loin)"""
    for k, (dy, yaw, tilt, drop) in enumerate(((-0.08, 0.35, 1.25, 0.34), (0.09, -0.5, 1.4, 0.42))):
        R = Matrix.Rotation(yaw, 4, "Z") @ Matrix.Rotation(tilt, 4, "Y")       # pointe vers le bas
        col = hook + Vector((0.03 * k, dy, -drop))
        M = Matrix.Translation(col) @ R @ Matrix.Translation((-0.2 * 0.3 * 1.3, 0.0, -0.13 * 1.3))
        top = sneaker(M)
        fb.tube([hook, hook.lerp(top, 0.5) + Vector((0.01, 0, 0.02)), top], 0.005, "Basket_Blanc", segs=3)


bar = B["Bar_Droite"]
u_bar = min(side_len(bar, "+x") - 0.35, 6.75)
pa = barre_fer_echafaudage(G_MOUTH + 0.04, -G_HALF_OUT + 0.05, HC + 0.7, HC + 1.65, (-0.45, -0.05))   # vers la rue : le fil passe devant la cour
pb = barre_fer_mur(bar, "+x", u_bar, 2.6, min(bar["eave"] - 0.3, 3.4))
wire = catenary(pa, pb, 0.55, n=28)
fb.tube(wire, 0.009, "Fil", segs=4)
for p, q in ((wire[0], wire[1]), (wire[-1], wire[-2])):          # ligature autour de l'isolateur, tendeur côté échafaudage
    fb.cyl(p, p.lerp(q, 0.4), 0.016, "Fil", segs=4)
fb.cyl(wire[1], wire[2], 0.02, "Metal", segs=6)
baskets(wire[15])
fb.finish()

# --------------------------------------------------------------------------------------------------------------
# Mobilier : poubelles
# --------------------------------------------------------------------------------------------------------------
c_mob = ensure_collection("Mobilier", work)
mob = Part("Poubelles", c_mob)
rngp = random.Random("poubelles")


def loft(part, M, r0, z0, r1, z1, mat, cap_top=None):
    """Tronc de pyramide dans le repère M : rectangle r0 = (x0, x1, y0, y1) à z0 vers r1 à z1"""
    va = [part.v(M @ Vector((x, y, z0))) for x, y in ((r0[0], r0[2]), (r0[1], r0[2]), (r0[1], r0[3]), (r0[0], r0[3]))]
    vb = [part.v(M @ Vector((x, y, z1))) for x, y in ((r1[0], r1[2]), (r1[1], r1[2]), (r1[1], r1[3]), (r1[0], r1[3]))]
    part.face(list(reversed(va)), mat)
    for i in range(4):
        j = (i + 1) % 4
        part.face([va[i], va[j], vb[j], vb[i]], mat)
    part.face(vb, cap_top or mat)


class Bac:
    """Corps d'une poubelle dans son repère M (x : largeur, y : vers l'arrière = charnière et roues, z : haut),
    évasé de (xb, yb) à zb vers (xt, yt) à zt ; front / side(sx) : points de ses faces, pour y coller des choses"""

    def __init__(self, M, xb, yb, zb, xt, yt, zt):
        self.M, self.xb, self.yb, self.zb, self.xt, self.yt, self.zt = M, xb, yb, zb, xt, yt, zt

    def k(self, z):
        return max(0.0, min(1.0, (z - self.zb) / (self.zt - self.zb)))

    def front(self, s, z):
        return self.M @ Vector((s, -(self.yb + (self.yt - self.yb) * self.k(z)) - 0.002, z))

    def side(self, sx):
        return lambda s, z: self.M @ Vector((sx * (self.xb + (self.xt - self.xb) * self.k(z) + 0.002), s, z))

    def out(self, v):
        return (self.M.to_3x3() @ Vector(v)).normalized()


def colle(pt, out, s0, z0, s1, z1, w, mat, lift=0.0):
    """Bande collée sur une face (coulure, tag, autocollant) de (s0, z0) à (s1, z1), largeur w"""
    a, b = Vector((s0, z0)), Vector((s1, z1))
    if (b - a).length < 1e-4:
        return
    n2 = Vector((-(b - a).y, (b - a).x)).normalized() * (w / 2)
    mob.prism([pt(q.x, q.y) + out * lift for q in (a - n2, b - n2, b + n2, a + n2)], out * 0.003, mat)


def salir(b, rng, big=False):
    """Coulures sous le rebord, boue en bas, un tag griffonné sur un flanc, un autocollant"""
    of = b.out((0, -1, 0))
    for _ in range(rng.randint(2, 5)):
        s = rng.uniform(-b.xt + 0.05, b.xt - 0.05)
        colle(b.front, of, s, b.zt - 0.03, s + rng.uniform(-0.02, 0.02), b.zt - rng.uniform(0.15, 0.45), rng.uniform(0.02, 0.05), "Crasse")
    colle(b.front, of, -b.xb + 0.01, b.zb + 0.06, b.xb - 0.01, b.zb + 0.06, 0.12, "Crasse", lift=0.003)
    for sx in (-1, 1):
        colle(b.side(sx), b.out((sx, 0, 0)), -b.yb + 0.01, b.zb + 0.05, b.yb - 0.01, b.zb + 0.05, 0.1, "Crasse")
    sx = rng.choice((-1, 1))
    mat = rng.choice(("Tag_Noir", "Tag_Rose", "Tag_Bleu", "Tag_Noir"))
    y0, z0, span = rng.uniform(-b.yb + 0.05, 0.0), rng.uniform(b.zb + 0.3, b.zt - 0.4), (0.45 if big else 0.3)
    pts = [(min(b.yb - 0.03, y0 + rng.uniform(0, span)), z0 + rng.uniform(0, 0.3)) for _ in range(5)]
    for p, q in zip(pts, pts[1:]):
        colle(b.side(sx), b.out((sx, 0, 0)), p[0], p[1], q[0], q[1], 0.025, mat, lift=0.003)
    s, z = rng.uniform(-b.xt + 0.12, b.xt - 0.25), rng.uniform(b.zt - 0.4, b.zt - 0.15)
    colle(b.front, of, s, z, s + 0.12, z, 0.09, rng.choice(("Autocollant", "Couvercle_Jaune")), lift=0.006)


SACS = {}
for o_ in sorted(all_objects(c_bar), key=lambda o: o.name):
    if o_.type == "MESH":
        SACS.setdefault(o_.name.split(".")[0], o_.data)


def sac(p, r, rng, mat=None):
    """Sac poubelle posé (pied en p), nœud et oreilles"""
    mat = mat or rng.choice(("Sac_Poubelle", "Sac_Poubelle", "Sac_Poubelle", "Sac_Bleu"))
    noms = ("Sac_Bleu",) if mat == "Sac_Bleu" else ("Sac_Noir_Gros", "Sac_Noir_Affaisse") if r > 0.21 else ("Sac_Noir_Gros",)
    modele = SACS.get(rng.choice(noms))
    if modele is not None:              # les vrais sacs du kit de barricades
        t = r / 0.31
        M = Matrix.Translation(Vector(p)) @ Matrix.Rotation(rng.uniform(0, 6.28), 4, "Z") @ Matrix.Diagonal((t, t * rng.uniform(0.9, 1.05), t * rng.uniform(0.88, 1.0), 1))
        vs = [mob.v(M @ v.co) for v in modele.vertices]
        for f in modele.polygons:
            m_ = modele.materials[f.material_index].name.split(".")[0]
            mob.face([vs[i] for i in f.vertices], m_ if m_ in PALETTE else mat, smooth=f.use_smooth)
        return
    c = Vector(p) + Vector((0, 0, r * 0.75))
    mob.blob(c, r, mat, sub=2, jitter=0.28, squash=(1.0, rng.uniform(0.8, 1.0), 0.8), seed=rng.random() * 9, smooth=True)
    top = c + Vector((rng.uniform(-0.03, 0.03), rng.uniform(-0.03, 0.03), r * 0.72))
    mob.cyl(top - Vector((0, 0, 0.04)), top + Vector((0, 0, 0.05)), 0.03, mat, segs=5, r1=0.015)
    for a in (-1, 1):
        mob.blob(top + Vector((0.045 * a, 0.02 * a, 0.06)), 0.035, mat, sub=1, jitter=0.2, squash=(1.4, 0.6, 0.6), seed=rng.random() * 9)


def bac240(c, yaw, body, lid, open_, rng, roll=0.0, trash=True):
    """Bac roulant 240 l : corps évasé, rebord, roues, poignée, couvercle à charnière (open_ en radians)"""
    M = Matrix.Translation(c) @ Matrix.Rotation(yaw, 4, "Z") @ Matrix.Rotation(roll, 4, "Y")
    P = lambda x, y, z: M @ Vector((x, y, z))
    b = Bac(M, 0.23, 0.27, 0.05, 0.29, 0.33, 0.95)
    loft(mob, M, (-0.23, 0.23, -0.27, 0.30), 0.05, (-0.29, 0.29, -0.33, 0.36), 0.95, body, "Fond_Bac")
    for mn, mx in (((-0.3, -0.345, 0.92), (0.3, -0.31, 0.99)), ((-0.3, 0.33, 0.92), (0.3, 0.375, 0.99)),
                   ((-0.305, -0.345, 0.92), (-0.27, 0.375, 0.99)), ((0.27, -0.345, 0.92), (0.305, 0.375, 0.99))):
        obx(mob, M, mn, mx, body)
    obx(mob, M, (-0.21, -0.25, 0.0), (0.21, 0.25, 0.05), body)
    for sx in (-1, 1):
        mob.cyl(P(sx * 0.24, 0.3, 0.1), P(sx * 0.3, 0.3, 0.1), 0.1, "Caoutchouc", segs=10)
        obx(mob, M, (sx * 0.25 - 0.02, 0.36, 0.9), (sx * 0.25 + 0.02, 0.44, 0.95), body)
    mob.cyl(P(-0.24, 0.3, 0.1), P(0.24, 0.3, 0.1), 0.015, "Metal", segs=5)
    mob.cyl(P(-0.25, 0.43, 0.93), P(0.25, 0.43, 0.93), 0.022, body, segs=6)
    L = M @ Matrix.Translation((0, 0.38, 0.99)) @ Matrix.Rotation(-open_, 4, "X")
    obx(mob, L, (-0.315, -0.75, 0.0), (0.315, 0.0, 0.035), lid)
    obx(mob, L, (-0.315, -0.75, -0.05), (0.315, -0.725, 0.0), lid)
    obx(mob, L, (-0.08, -0.77, -0.02), (0.08, -0.75, 0.025), lid)
    salir(b, rng)
    if trash and open_ > 0.12:
        sac(P(0.03, -0.02, 0.78), 0.26, rng)
        if open_ > 0.6:
            sac(P(-0.1, 0.08, 0.98), 0.2, rng)
            obx(mob, M @ Matrix.Translation((0.14, -0.12, 0.7)) @ Matrix.Rotation(0.35, 4, "Y"), (-0.02, -0.18, 0.0), (0.02, 0.18, 0.55), "Carton")


def bac660(c, yaw, body, lid, opens, rng, plein=False):
    """Conteneur 660 l à quatre roues : deux couvercles (opens), tourillons, poignées, châssis ; plein : bourré de
    sacs en tas qui soulèvent les couvercles"""
    M = Matrix.Translation(c) @ Matrix.Rotation(yaw, 4, "Z")
    P = lambda x, y, z: M @ Vector((x, y, z))
    b = Bac(M, 0.58, 0.34, 0.2, 0.63, 0.39, 1.1)
    loft(mob, M, (-0.58, 0.58, -0.34, 0.36), 0.2, (-0.63, 0.63, -0.39, 0.41), 1.1, body, "Fond_Bac")
    for mn, mx in (((-0.645, -0.405, 1.07), (0.645, -0.37, 1.14)), ((-0.645, 0.39, 1.07), (0.645, 0.425, 1.14)),
                   ((-0.645, -0.405, 1.07), (-0.61, 0.425, 1.14)), ((0.61, -0.405, 1.07), (0.645, 0.425, 1.14))):
        obx(mob, M, mn, mx, body)
    obx(mob, M, (-0.6, -0.36, 0.13), (0.6, 0.36, 0.2), "Metal")
    for sx in (-1, 1):
        for sy in (-1, 1):
            obx(mob, M, (sx * 0.5 - 0.04, sy * 0.27 - 0.04, 0.08), (sx * 0.5 + 0.04, sy * 0.27 + 0.04, 0.13), "Metal")
            mob.cyl(P(sx * 0.5 - 0.025, sy * 0.27, 0.075), P(sx * 0.5 + 0.025, sy * 0.27, 0.075), 0.075, "Caoutchouc", segs=8)
        mob.cyl(P(sx * 0.62, 0.0, 0.95), P(sx * 0.7, 0.0, 0.95), 0.05, "Metal", segs=8)
        mob.cyl(P(sx * 0.2, -0.44, 1.0), P(sx * 0.42, -0.44, 1.0), 0.02, body, segs=6)
        for x in (0.2, 0.42):
            obx(mob, M, (sx * x - 0.015, -0.44, 0.98), (sx * x + 0.015, -0.38, 1.02), body)
    mob.cyl(P(-0.55, 0.47, 1.05), P(0.55, 0.47, 1.05), 0.022, body, segs=6)
    for x in (-0.5, 0.5):
        obx(mob, M, (x - 0.015, 0.4, 1.03), (x + 0.015, 0.47, 1.07), body)
    for i, x0 in enumerate((-0.645, 0.0)):
        L = M @ Matrix.Translation((0, 0.43, 1.14)) @ Matrix.Rotation(-opens[i], 4, "X")
        obx(mob, L, (x0 + 0.005, -0.86, 0.0), (x0 + 0.64, 0.0, 0.04), lid)
        obx(mob, L, (x0 + 0.005, -0.86, -0.05), (x0 + 0.64, -0.835, 0.0), lid)
        if opens[i] > 0.15:
            xs = x0 + 0.32
            sac(P(xs, 0.0, 0.88), 0.27, rng)
            if opens[i] > 0.6:
                sac(P(xs + 0.1, 0.1, 1.05), 0.22, rng)
    if plein:
        for k in range(8):
            sac(P(rng.uniform(-0.45, 0.45), rng.uniform(-0.25, 0.25), 0.95 + 0.12 * (k // 3)), rng.uniform(0.2, 0.28), rng)
    salir(b, rng, big=True)


def carton(p, yaw, rng, plat=False):
    M = Matrix.Translation(p) @ Matrix.Rotation(yaw, 4, "Z")
    if plat:
        obx(mob, M, (-0.35, -0.25, 0.0), (0.35, 0.25, 0.012), "Carton")
        return
    s_ = rng.uniform(0.3, 0.45)
    obx(mob, M, (-s_ / 2, -s_ / 2, 0.0), (s_ / 2, s_ / 2, s_ * 0.8), "Carton")
    for a in (-1, 1):
        F = M @ Matrix.Translation((a * s_ / 2, 0, s_ * 0.8)) @ Matrix.Rotation(a * rng.uniform(0.3, 1.2), 4, "Y")
        obx(mob, F, (-0.005, -s_ / 2, 0.0), (0.005, s_ / 2, s_ * 0.45), "Carton")


def flaque(p, r, rng):
    pts = [Vector(p) + Vector((math.cos(a) * r * rng.uniform(0.6, 1.1), math.sin(a) * r * rng.uniform(0.6, 1.1), 0.002))
           for a in (2 * math.pi * k / 9 for k in range(9))]
    mob.prism(pts, (0, 0, 0.002), "Flaque")


def gz(x, y, dz=0.0):
    return Vector((x, y, ground_z(x, y) + dz))


# Coin en bas à droite, au pied de l'échafaudage prolongé : conteneur qui déborde, bac ouvert, bac renversé, sacs
bac660(gz(-9.17, 5.95), math.pi / 2, "Bac_Gris", "Couvercle_Jaune", (0.3, 1.62), rngp)
bac240(gz(-9.35, 4.75), math.pi / 2, "Bac_Vert", "Bac_Vert", 1.95, rngp)
bac240(gz(-9.95, 3.3, 0.27), 0.0, "Bac_Vert", "Couvercle_Jaune", 0.5, rngp, roll=math.pi / 2)
for x, y, r in ((-8.95, 3.12, 0.2), (-9.05, 4.15, 0.23), (-9.55, 4.12, 0.2), (-9.0, 6.85, 0.26), (-9.4, 6.95, 0.22), (-8.9, 7.25, 0.18)):
    sac(gz(x, y), r, rngp)
flaque(gz(-9.0, 6.6), 0.4, rngp)
carton(gz(-9.3, 7.3), 0.4, rngp, plat=True)
carton(gz(-9.6, 7.0), -0.3, rngp)
# À gauche, entre le bout de l'échafaudage et la descente d'eau du bar : conteneur bourré de sacs, sacs au pied
bac660(gz(9.8, 3.4), -math.pi / 2, "Bac_Vert", "Bac_Vert", (1.5, 0.55), rngp, plein=True)
for x, y, r in ((9.15, 3.0, 0.24), (9.1, 3.55, 0.2), (9.25, 3.95, 0.26), (9.05, 4.3, 0.18)):
    sac(gz(x, y), r, rngp)
carton(gz(9.3, 2.85), 0.3, rngp)
flaque(gz(9.2, 3.7), 0.35, rngp)
# Plus haut dans la rue et en bas à gauche
bac240(gz(7.3, -10.5), -math.pi / 2, "Bac_Vert", "Bac_Vert", 0.0, rngp)
bac240(gz(7.3, -11.3), -math.pi / 2 + 0.15, "Bac_Vert", "Couvercle_Jaune", 0.3, rngp)
sac(gz(6.8, -10.9), 0.22, rngp)
bac240(gz(6.95, 9.0), -math.pi / 2 + 0.2, "Bac_Gris", "Bac_Vert", 0.0, rngp)
mob.finish()
DEC.finish(recalc=False)

# --------------------------------------------------------------------------------------------------------------
# Textures et couleurs passées (Blender/Tools/habiller.py), sur tout le décor, objets posés à la main compris
# --------------------------------------------------------------------------------------------------------------
import importlib.util      # noqa: E402
_racine = os.path.normpath(os.path.join(dossier_blocs(), "..", "..", ".."))
_spec = importlib.util.spec_from_file_location("habiller", os.path.join(_racine, "Blender", "Tools", "habiller.py"))
habilleur = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(habilleur)
habilleur.habiller(work, os.path.join(_racine, "Assets", "3D", "fbx", "Maps", "Impasse", "Textures"),
                   {"Sol_Bas": (SX0, SX1, COUPE, SY1), "Sol_Haut": (SX0, SX1, SY0, COUPE)})

# --------------------------------------------------------------------------------------------------------------
# Vérifications : câbles qui ne s'accrochent à rien, puis rapport dans le texte « Impasse_rapport » du .blend
# --------------------------------------------------------------------------------------------------------------
dg = bpy.context.evaluated_depsgraph_get()
trees = [BVHTree.FromObject(o, dg) for o in all_objects(work)
         if o.type == "MESH" and o.get("repere") is None and o.name not in ("Cables", "Decalques") and len(o.data.polygons)]
for p, label in ANCHORS:
    dist = min((t.find_nearest(p)[3] for t in trees if t.find_nearest(p)[0] is not None), default=99.0)
    if dist > 0.06:
        report(f"Câble dans le vide : {label} (à {dist:.2f} m du mur le plus proche)")
txt = bpy.data.texts.get("Impasse_rapport") or bpy.data.texts.new("Impasse_rapport")
txt.clear()
txt.write("Rapport de build_impasse.py\n\n" + ("\n".join(REPORT) if REPORT else "Rien à signaler.") + "\n")
print("[build_impasse] objets :", len(all_objects(work)), "faces :",
      sum(len(o.data.polygons) for o in all_objects(work) if o.type == "MESH"),
      "(hors champ :", sum(len(o.data.polygons) for o in all_objects(c_hors) if o.type == "MESH"), "faces)")
print(f"[build_impasse] {len(REPORT)} avertissement(s), {len(ANCHORS)} accroches de câbles vérifiées")
bpy.ops.wm.save_mainfile()

"""
La place en travaux des modes chacun pour soi (1v1v1, 1v1v1v1), utilisée par variantes.py : des maisons tout autour, un échafaudage
identique contre une façade pour chaque but, et une rue qui part entre deux buts.

Les maisons sont celles d'Impasse.blend, tournées et déplacées d'un bloc (elles restent liées : une maison retouchée là-bas suit ici).
Pour changer la place : PLANS, plus bas, puis relancer variantes.py -- <mode>.
Repère d'un but : u = vers la droite vu du terrain, depuis le milieu du but. Repère d'une rue : r = distance au centre de la place.
"""
import math

import bmesh
import bpy
from mathutils import Matrix, Vector
from mathutils.geometry import delaunay_2d_cdt

# Maisons : préfixe des objets, angle de la normale de la façade qui donne sur la place
MAISONS = {
    "BG": ("Bat_ButGauche", 180), "BD": ("Bat_ButDroite", 0), "MBG": ("Maison_BasGauche", 180), "MBD": ("Maison_BasDroite", 0),
    "MHG": ("Maison_HautGauche", 180), "IG": ("Immeuble_Gauche", 180), "BAR": ("Bar_Droite", 0), "BOU": ("Boutique_ButDroite", 0),
    "ATE": ("Atelier_Droite", 180), "ENT": ("Entrepot_Droite", 180), "TOUR": ("Tour_Droite", 90), "COUR": ("Cour_Gauche", 180),
}
EN_PLUS = {"BG": ("Enseigne_BAR", "Lettres_BAR_A", "Lettres_BAR_B"),
           "COUR": ("Lierre_Mur", "Lierre_Tiges", "Olivier_Feuillage", "Olivier_Tronc", "Chaise_Papet", "Cour_Mur_Usure", "Jardin_Gravier", "Jardin_Sol")}
ACCROCHES = ("Tuyaux", "Cables", "Antennes_Clims", "Panneaux", "Lampadaires", "Herbes_Folles")      # maillages communs, à partager entre les maisons
FACADE = 2.711              # ligne de but -> façade derrière l'échafaudage
RECUL_BAS = 0.5             # l'échafaudage du but du bas recule d'autant : vu de haut, son garde-corps cacherait la ligne de but

# but : (maison, angle du but, u du milieu de la façade, recul) ; rue : (maison, angle de la rue, côté -1 ou 1, r du début, demi-largeur)
# fond : (maison, x, y, angle de la façade)
# En bas de l'écran, une maison cache ce qui est derrière elle : basse et en recul, on voit l'échafaudage entier
PLANS = {
    "1v1v1v1": dict(
        maisons=[
            ("but", "BG", 0, 0.0, 0.0), ("rue", "COUR", -45, -1, 11.4, 2.8), ("rue", "IG", -45, -1, 20.8, 2.8),
            ("but", "BD", -90, 0.0, 0.0), ("rue", "BAR", -45, 1, 11.0, 2.8), ("rue", "BOU", -135, -1, 11.0, 2.8), ("rue", "ENT", -135, -1, 14.3, 2.8),
            ("but", "MBD", 180, 0.0, 0.0), ("rue", "ATE", -135, 1, 11.2, 2.8), ("rue", "ENT", 135, -1, 11.0, 2.8),
            ("but", "BAR", 90, 0.0, 1.9), ("rue", "BOU", 45, 1, 10.8, 2.8), ("rue", "ATE", 45, 1, 14.1, 2.8), ("rue", "ATE", 45, -1, 11.4, 2.8),
            ("rue", "BOU", 135, 1, 11.4, 2.8), ("fond", "MBG", 19.5, -19.5, 135), ("fond", "TOUR", -20.0, -20.0, 45)],
        rues=[(-45, 11.0), (-135, 13.0), (135, 11.0), (45, 11.0)]),
    "1v1v1": dict(
        maisons=[
            ("but", "MHG", -90, 0.0, 0.0), ("rue", "BAR", -30, 1, 11.0, 3.0), ("rue", "BOU", -150, -1, 10.8, 3.0), ("rue", "ENT", -150, -1, 14.1, 3.0),
            ("but", "BG", 30, 0.0, 0.9), ("rue", "COUR", -30, -1, 10.6, 3.0), ("rue", "IG", -30, -1, 20.0, 3.0),
            ("but", "MBD", 150, 0.0, 0.9), ("rue", "ATE", -150, 1, 11.4, 3.0),
            ("rue", "ATE", 90, -1, 11.6, 3.0), ("rue", "BAR", 90, 1, 11.6, 3.0),
            ("fond", "MBG", 23.0, -13.3, 150), ("fond", "TOUR", -23.0, -13.3, 30)],
        rues=[(-30, 10.6), (-150, 12.4), (90, 10.2)]),
}


def tourne(a):
    return Matrix.Rotation(math.radians(a), 4, "Z")


def direction(a):
    a = math.radians(a)
    return Vector((round(math.cos(a), 9), round(math.sin(a), 9), 0))


def boite(ob):
    P = [ob.matrix_world @ Vector(q) for q in ob.bound_box]
    return [min(p.x for p in P), max(p.x for p in P), min(p.y for p in P), max(p.y for p in P)]


class Maison:
    """Une maison posée sur la place : code, déplacement M (Impasse -> place), emprise d'origine"""

    def __init__(self, code, M, emprise):
        self.code, self.M, self.emprise = code, M, emprise
        self.inv = M.inverted()

    def dedans(self, p):
        q = self.inv @ Vector((p[0], p[1], 0))
        x0, x1, y0, y1 = self.emprise
        return x0 < q.x < x1 and y0 < q.y < y1

    def tour(self, m):
        """Contour à m mètres des murs, angles coupés"""
        x0, x1, y0, y1 = self.emprise
        x0, x1, y0, y1, c = x0 - m, x1 + m, y0 - m, y1 + m, 0.55 * m
        P = [(x0 + c, y0), (x1 - c, y0), (x1, y0 + c), (x1, y1 - c), (x1 - c, y1), (x0 + c, y1), (x0, y1 - c), (x0, y0 + c)]
        return [self.M @ Vector((*p, 0)) for p in (P if m else P[::2])]


def placer(plan, a, BASE):
    """Liste des maisons du plan ; a = distance du centre aux lignes de but"""
    out = []
    for sorte, code, *k in plan["maisons"]:
        nom, fa = MAISONS[code]
        x0, x1, y0, y1 = emprise = boite(BASE[nom + "_Murs"])
        pf = Vector({0: (x1, (y0 + y1) / 2, 0), 180: (x0, (y0 + y1) / 2, 0), 90: ((x0 + x1) / 2, y1, 0)}[fa])
        large = (x1 - x0) if fa == 90 else (y1 - y0)
        if sorte == "but":
            n = direction(k[0])
            q, ta = n * (a + FACADE + k[2]) + Vector((n.y, -n.x, 0)) * k[1], k[0] + 180
        elif sorte == "rue":
            e = direction(k[0])
            p = Vector((e.y, -e.x, 0)) * k[1]
            q, ta = e * (k[2] + large / 2) + p * k[3], math.degrees(math.atan2(-p.y, -p.x))
        else:
            q, ta = Vector((k[0], k[1], 0)), k[2]
        out.append(Maison(code, Matrix.Translation(q) @ tourne(round(ta - fa, 6)) @ Matrix.Translation(-pf), emprise))
    return out


def morceaux(ob):
    """Morceaux d'un maillage (reliés par des arêtes) : [boîte, indices, hauteur], sans la peinture des cages"""
    me, W = ob.data, ob.matrix_world
    bombe = {i for f in me.polygons if ob.material_slots[f.material_index].material.name.startswith("D_Bombe") for i in f.vertices}
    pere = list(range(len(me.vertices)))

    def tete(i):
        while pere[i] != i:
            pere[i] = pere[pere[i]]
            i = pere[i]
        return i
    for e in me.edges:
        a, b = (tete(i) for i in e.vertices)
        pere[a] = b
    out = {}
    for v in me.vertices:
        if v.index in bombe:
            continue
        p, k = W @ v.co, tete(v.index)
        b = out.setdefault(k, [[p.x, p.x, p.y, p.y], [], p.z])
        b[2] = max(b[2], p.z)
        b[0] = [min(b[0][0], p.x), max(b[0][1], p.x), min(b[0][2], p.y), max(b[0][3], p.y)]
        b[1].append(v.index)
    return list(out.values())


def extrait(ob, garde, nom):
    """Nouvel objet avec seulement les sommets de garde"""
    me = ob.data.copy()
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.verts.ensure_lookup_table()
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.index not in garde], context="VERTS")
    bm.to_mesh(me)
    bm.free()
    n = bpy.data.objects.new(nom, me)
    n.matrix_world = ob.matrix_world.copy()
    return n


def habillages(codes, BASE, scene):
    """Tuyaux, câbles, antennes, lampes, herbes et salissures accrochés à chaque maison, détachés des maillages communs"""
    emprises = {c: boite(BASE[MAISONS[c][0] + "_Murs"]) for c in MAISONS}
    parts = {c: [] for c in codes}
    for source in (*ACCROCHES, "Decalques"):
        ob = BASE[source]
        tri = {c: set() for c in MAISONS}
        for (x0, x1, y0, y1), l, z in morceaux(ob):
            cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
            d = {c: math.hypot(max(a - cx, 0, cx - b), max(q - cy, 0, cy - r)) for c, (a, b, q, r) in emprises.items()}
            d["COUR"] += 9 if z > 2.9 else 0.2        # ce qui borde la cour en hauteur tient aux maisons voisines
            c = min(d, key=d.get)
            a, b, q, r = emprises[c]
            if d[c] < 1.2 and x0 > a - 1.7 and x1 < b + 1.7 and y0 > q - 1.7 and y1 < r + 1.7:
                tri[c].update(l)
        for c in codes:
            if tri[c]:
                parts[c].append(extrait(ob, tri[c], f"{'Salissures' if source == 'Decalques' else 'Habillage'}_{MAISONS[c][0]}"))
    out = {}
    for c, obs in parts.items():
        out[c] = [o for o in obs if o.name.startswith("Salissures")]
        reste = [o for o in obs if o not in out[c]]
        if len(reste) > 1:                           # un seul objet par maison
            for o in reste:
                scene.collection.objects.link(o)
            with bpy.context.temp_override(active_object=reste[0], selected_editable_objects=reste, object=reste[0], selected_objects=reste):
                bpy.ops.object.join()
            scene.collection.objects.unlink(reste[0])
        out[c] += reste[:1]
        for o in out[c]:
            o.name = o.name.split(".")[0]
    return out


def trottoirs(maisons, interdits, nom, large=0.95, bordure=0.18, H=0.15):
    """Trottoir continu autour des maisons, coupé net par les cages, les barricades et les autres maisons.
    interdits : contours (listes de points) où il n'y a pas de trottoir"""
    dehors, dalle = [m.tour(large) for m in maisons], [m.tour(large - bordure) for m in maisons]
    polys = [m.tour(0) for m in maisons] + dehors + dalle + interdits
    vs, es = [], []
    for p in polys:
        n = len(vs)
        vs += [Vector((q[0], q[1])) for q in p]
        es += [(n + i, n + (i + 1) % len(p)) for i in range(len(p))]
    V, _, F, *_ = delaunay_2d_cdt(vs, es, [], 0, 1e-4)

    def dans(p, poly):
        s = [(b[0] - a[0]) * (p.y - a[1]) - (b[1] - a[1]) * (p.x - a[0]) for a, b in zip(poly, [*poly[1:], poly[0]])]
        return all(v >= 0 for v in s) or all(v <= 0 for v in s)
    bm = bmesh.new()
    bv = [bm.verts.new((p.x, p.y, H)) for p in V]
    for f in F:
        c = sum((V[i] for i in f), Vector((0, 0))) / len(f)
        if any(m.dedans(c) for m in maisons) or any(dans(c, p) for p in interdits) or not any(dans(c, p) for p in dehors):
            continue
        face = bm.faces.new([bv[i] for i in f])
        face.material_index = 0 if any(dans(c, p) for p in dalle) else 1
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces:
        if f.normal.z < 0:
            f.normal_flip()
    bmesh.ops.dissolve_limit(bm, angle_limit=0.01, verts=bm.verts, edges=bm.edges, delimit={"MATERIAL"})
    bords = [e for e in bm.edges if len(e.link_faces) == 1]
    r = bmesh.ops.extrude_edge_only(bm, edges=bords)
    for v in (g for g in r["geom"] if isinstance(g, bmesh.types.BMVert)):
        v.co.z = -0.02
    for f in (g for g in r["geom"] if isinstance(g, bmesh.types.BMFace)):
        f.material_index = 1
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(nom)
    bm.to_mesh(me)
    bm.free()
    me.materials.append(bpy.data.materials["Trottoir"])
    me.materials.append(bpy.data.materials["Bordure"])
    return bpy.data.objects.new(nom, me)


# Chantier en travers de chaque rue : (objet du kit, position en travers, position le long, rotation)
CHANTIERS = [
    [("Vauban", -1.15, 0.0, 4), ("Travaux_AK5", 0.75, -0.35, -8), ("Cone_75", 1.65, -0.1, 0), ("Touret", 1.5, 2.1, 20), ("Palette_Europe", -1.2, 2.0, 12), ("Sac_Sable", -1.1, 1.9, 30, 0.15)],
    [("Separateur_Plastique_Rouge", 0.0, 0.1, -3), ("Separateur_Plastique_Blanc", 1.3, 0.0, 5), ("Cone_75", -0.95, -0.2, 0), ("Brouette", 1.2, 1.9, 60), ("Planches_Vrac", -1.3, 2.2, 85)],
    [("Ganivelle", 0.9, 0.0, -5), ("Cone_75", -0.5, -0.3, 0), ("Cone_50", -1.7, 0.3, 0), ("Conteneur_660L", -1.2, 2.3, 170), ("Palette_Perdue", 1.3, 1.9, -15)],
    [("Vauban", 1.1, 0.1, -6), ("Balisette_J11", -0.4, 0.0, 0), ("Balisette_J11", -1.3, 0.15, 0), ("Fut_Metal", -1.4, 1.8, 0), ("Fut_Metal", -0.8, 2.1, 40), ("Palette_Bleue", 1.2, 2.2, 78)],
]

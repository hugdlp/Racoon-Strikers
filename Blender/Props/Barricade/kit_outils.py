"""
Boîte à outils du kit de barricade : petits maillages propres (quads, pièces fermées) en couleurs unies.
Utilisé par build_kit_barricade.py. Repère d'un objet : posé sur z = 0, centré, face avant vers -Y.
"""
import ast
import math
import random
from contextlib import contextmanager

import bmesh
import bpy
from mathutils import Matrix, Vector, noise

UP = Vector((0, 0, 1))
PALETTE = {}
BRILLANT = {"Vitre", "Metal", "Zinc", "Flaque", "Sac_Poubelle", "Sac_Bleu", "Sac_Transparent", "Email", "Ecran"}


def lire_palette(chemin):
    """Reprend les couleurs de la map (mêmes noms de matériaux : Unity les retrouvera)"""
    for n in ast.parse(open(chemin, encoding="utf-8").read()).body:
        if isinstance(n, ast.Assign) and getattr(n.targets[0], "id", "") == "PALETTE":
            PALETTE.update(ast.literal_eval(n.value))
        elif isinstance(n, ast.Expr) and isinstance(n.value, ast.Call) and ast.unparse(n.value.func) == "PALETTE.update":
            PALETTE.update(ast.literal_eval(n.value.args[0]))


def materiau(nom):
    m = bpy.data.materials.get(nom)
    if m is None:
        m = bpy.data.materials.new(nom)
        if m.node_tree is None:
            m.use_nodes = True
        c = PALETTE[nom]
        m.diffuse_color = (*c, 1.0)
        b = m.node_tree.nodes.get("Principled BSDF")
        if b:
            b.inputs["Base Color"].default_value = (*c, 1.0)
            b.inputs["Roughness"].default_value = 0.35 if nom in BRILLANT else 0.9
    return m


def rrect(w, d, r, z, cx=0.0, cy=0.0, n=3):
    """Contour rectangulaire à coins arrondis, à la hauteur z"""
    r = max(1e-4, min(r, w / 2 - 1e-4, d / 2 - 1e-4))
    out = []
    for k, (sx, sy) in enumerate(((1, 1), (-1, 1), (-1, -1), (1, -1))):
        for i in range(n):
            a = math.pi / 2 * (k + (i / (n - 1) if n > 1 else 0.5))
            out.append(Vector((cx + sx * (w / 2 - r) + r * math.cos(a), cy + sy * (d / 2 - r) + r * math.sin(a), z)))
    return out


def courbe(points, n=5):
    """Polyligne lissée (Catmull-Rom)"""
    P = [Vector(p) for p in points]
    P = [P[0] * 2 - P[1]] + P + [P[-1] * 2 - P[-2]]
    out = []
    for i in range(1, len(P) - 2):
        for k in range(n):
            t = k / n
            out.append(0.5 * (P[i] * 2 + (P[i + 1] - P[i - 1]) * t + (P[i - 1] * 2 - P[i] * 5 + P[i + 1] * 4 - P[i + 2]) * t * t
                              + (P[i] * 3 - P[i - 1] - P[i + 1] * 3 + P[i + 2]) * t ** 3))
    return out + [P[-2]]


def couper(poly, a, b, c):
    """Garde la partie du polygone (x, z) où a x + b z <= c"""
    out = []
    for p, q in zip(poly, poly[1:] + poly[:1]):
        dp, dq = a * p[0] + b * p[1] - c, a * q[0] + b * q[1] - c
        if dp <= 0:
            out.append(p)
        if (dp < 0 < dq) or (dq < 0 < dp):
            t = dp / (dp - dq)
            out.append((p[0] + (q[0] - p[0]) * t, p[1] + (q[1] - p[1]) * t))
    return out


class Geo:
    """Géométrie en construction, avec une pile de repères : with g.at((x, y, z), rz=30): ..."""

    def __init__(self):
        self.v, self.f, self.m, self.M = [], [], [], Matrix()

    @contextmanager
    def at(self, loc=(0, 0, 0), rx=0, ry=0, rz=0, s=1):
        old = self.M
        self.M = old @ Matrix.Translation(loc) @ Matrix.Rotation(math.radians(rz), 4, "Z") @ Matrix.Rotation(math.radians(ry), 4, "Y") \
            @ Matrix.Rotation(math.radians(rx), 4, "X") @ (Matrix.Scale(s, 4) if not isinstance(s, tuple) else Matrix.Diagonal((*s, 1)))
        yield self
        self.M = old

    def add(self, verts, faces, mat):
        k = len(self.v)
        self.v += [self.M @ Vector(p) for p in verts]
        for i, f in enumerate(faces):
            self.f.append([k + j for j in f])
            self.m.append(mat if isinstance(mat, str) else mat[i])

    def map(self, fn, depuis=0):
        """Déforme les sommets (depuis l'indice donné)"""
        self.v = self.v[:depuis] + [Vector(fn(p)) for p in self.v[depuis:]]

    def loft(self, rings, mats, caps=True, boucle=False):
        n, k = len(rings[0]), len(rings)
        verts = [p for r in rings for p in r]
        faces, ms = [], []
        for i in range(k if boucle else k - 1):
            j2 = (i + 1) % k
            for a in range(n):
                b = (a + 1) % n
                faces.append((i * n + a, i * n + b, j2 * n + b, j2 * n + a))
                ms.append(mats if isinstance(mats, str) else mats[i])
        if caps and not boucle:
            faces += [tuple(range(n))[::-1], tuple((k - 1) * n + a for a in range(n))]
            ms += [ms[0], ms[-1]]
        self.add(verts, faces, ms)

    def box(self, cx, cy, z, w, d, h, mat, haut=(1, 1)):
        """Boîte centrée en (cx, cy), posée à z ; haut = facteur du dessus (dépouille)"""
        q = lambda s, t, zz, fx, fy: Vector((cx + s * w / 2 * fx, cy + t * d / 2 * fy, zz))
        self.loft([[q(s, t, z, 1, 1) for s, t in ((-1, -1), (1, -1), (1, 1), (-1, 1))],
                   [q(s, t, z + h, *haut) for s, t in ((-1, -1), (1, -1), (1, 1), (-1, 1))]], mat)

    def plaque(self, poly, y0, y1, mat):
        """Polygone (x, z) épaissi de y0 à y1"""
        n = len(poly)
        v = [Vector((x, y, z)) for y in (y0, y1) for x, z in poly]
        self.add(v, [tuple(range(n)), tuple(range(2 * n - 1, n - 1, -1))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)], mat)

    def tube(self, pts, r, mat, seg=8, boucle=False):
        pts = [Vector(p) for p in pts]
        N, a, rings = len(pts), None, []
        for i, p in enumerate(pts):
            t = (pts[(i + 1) % N] - pts[i - 1]) if boucle else (pts[min(i + 1, N - 1)] - pts[max(i - 1, 0)])
            t.normalize()
            if a is not None:
                a = a - t * a.dot(t)
            if a is None or a.length < 1e-4:
                a = t.cross(UP if abs(t.z) < 0.9 else Vector((1, 0, 0)))
            a = a.normalized()
            b = t.cross(a)
            rr = r[i] if isinstance(r, (list, tuple)) else r
            rings.append([p + (a * math.cos(2 * math.pi * k / seg) + b * math.sin(2 * math.pi * k / seg)) * rr for k in range(seg)])
        self.loft(rings, mat, boucle=boucle)

    def cyl(self, p0, p1, r, mat, seg=12, r1=None):
        self.tube([p0, p1], [r, r if r1 is None else r1], mat, seg)

    def tour(self, prof, mats, seg=20, boucle=False, c=(0, 0)):
        """Pièce tournée autour de z : profil [(rayon, z)]"""
        rings = [[Vector((c[0] + max(r, 1e-4) * math.cos(2 * math.pi * k / seg), c[1] + max(r, 1e-4) * math.sin(2 * math.pi * k / seg), z)) for k in range(seg)] for r, z in prof]
        self.loft(rings, mats, boucle=boucle)

    def boule(self, c, r, mat, sub=2, bruit=0.0, ecrase=(1, 1, 1), graine=0.0, freq=1.7):
        tmp = bmesh.new()
        bmesh.ops.create_icosphere(tmp, subdivisions=sub, radius=1.0)
        tmp.verts.index_update()
        off = Vector((graine * 37, graine * 11, graine * 23))
        vs = []
        for vt in tmp.verts:
            d = vt.co.normalized()
            k = r * (1 + bruit * noise.noise(d * freq + off))
            vs.append(Vector(c) + Vector((d.x * ecrase[0], d.y * ecrase[1], d.z * ecrase[2])) * k)
        self.add(vs, [tuple(v.index for v in f.verts) for f in tmp.faces], mat)
        tmp.free()

    def coussin(self, w, d, h, mat, z=0.0, n=8, carre=0.35, bosse=0.0, graine=0.0):
        """Coussin, matelas, sac : boîte gonflée (superellipsoïde)"""
        rings, m = [], 4 * n
        for i in range(1, n):
            ph = -math.pi / 2 + math.pi * i / n
            cp, sp = math.cos(ph) ** carre, math.copysign(abs(math.sin(ph)) ** (carre * 1.6), math.sin(ph))
            ring = []
            for k in range(m):
                a = 2 * math.pi * (k + 0.5) / m
                x = math.copysign(abs(math.cos(a)) ** carre, math.cos(a)) * cp * w / 2
                y = math.copysign(abs(math.sin(a)) ** carre, math.sin(a)) * cp * d / 2
                ring.append(Vector((x, y, z + h / 2 + sp * h / 2 + bosse * noise.noise(Vector((x * 5 + graine, y * 5, sp))))))
            rings.append(ring)
        self.loft(rings, mat)

    def feuille(self, p, d, n, L, W, mat, tombe=0.15):
        """Feuille fermée (visible des deux côtés) : losange un peu épais, bout qui tombe"""
        p, d, n = Vector(p), Vector(d).normalized(), Vector(n)
        s = d.cross(n)
        if s.length < 1e-3:
            s = d.cross(Vector((0.3, 0.9, 0.1)))
        s.normalize()
        u = s.cross(d).normalized()
        c = p + d * L * 0.45
        self.add([p, c + s * W / 2, p + d * L - UP * L * tombe, c - s * W / 2, c + u * W * 0.14, c - u * W * 0.05],
                 [(0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4), (1, 0, 5), (2, 1, 5), (3, 2, 5), (0, 3, 5)], mat)

    def texte(self, t, h, mat, ep=0.006, gras=0.0, larg=None):
        """Texte dans le plan xz, lisible depuis -Y, centré ; h = hauteur des capitales"""
        cu = bpy.data.curves.new("tmp_texte", "FONT")
        cu.body, cu.size, cu.align_x, cu.align_y = t, h / 0.7, "CENTER", "CENTER"
        cu.extrude, cu.offset, cu.resolution_u = ep / 2, gras, 4
        ob = bpy.data.objects.new("tmp_texte", cu)
        bpy.context.scene.collection.objects.link(ob)
        bpy.context.view_layer.update()
        me = bpy.data.meshes.new_from_object(ob.evaluated_get(bpy.context.evaluated_depsgraph_get()))
        bm = bmesh.new()
        bm.from_mesh(me)
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
        bm.to_mesh(me)
        bm.free()
        xs = [v.co.x for v in me.vertices]
        k = min(1.0, larg / (max(xs) - min(xs))) if larg else 1.0
        self.add([Vector((v.co.x * k, -v.co.z, v.co.y)) for v in me.vertices], [tuple(p.vertices) for p in me.polygons], mat)
        bpy.data.objects.remove(ob)
        bpy.data.curves.remove(cu)
        bpy.data.meshes.remove(me)

    def rayures(self, poly, y0, y1, mat, pas=0.12, angle=45, part=0.5, dec=0.0):
        """Bandes obliques posées sur une plaque (x, z)"""
        a = math.radians(angle)
        nx, nz = math.cos(a), math.sin(a)
        ds = [nx * x + nz * z for x, z in poly]
        k = min(ds) - pas + dec
        while k < max(ds):
            b = couper(couper(poly, nx, nz, k + pas * part), -nx, -nz, -k)
            if len(b) > 2:
                self.plaque(b, y0, y1, mat)
            k += pas


class Prop:
    """Un objet du kit = une collection (marquée asset) ; pièces mobiles = objets enfants de la pièce principale"""

    def __init__(self, nom, famille, infos=""):
        self.nom, self.famille, self.infos, self.pieces = nom, famille, infos, []
        self.rng = random.Random(nom)

    def piece(self, g, suffixe="", origine=(0, 0, 0), biseau=0.0, angle=35, rot=(0, 0, 0), segs=2):
        bm = bmesh.new()
        vs = [bm.verts.new(p) for p in g.v]
        mats = []
        for f, m in zip(g.f, g.m):
            if m not in mats:
                mats.append(m)
            try:
                fa = bm.faces.new([vs[i] for i in f])
            except ValueError:
                continue
            fa.material_index, fa.smooth = mats.index(m), True
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        nom = self.nom + (("." + suffixe) if suffixe else "")
        me = bpy.data.meshes.new(nom)
        bm.to_mesh(me)
        bm.free()
        me.set_sharp_from_angle(angle=math.radians(angle))
        for m in mats:
            me.materials.append(materiau(m))
        ob = bpy.data.objects.new(nom, me)
        ob.location = origine
        ob.rotation_euler = [math.radians(a) for a in rot]
        if self.pieces:
            ob.parent = self.pieces[0]
        if biseau:
            mod = ob.modifiers.new("Biseau", "BEVEL")
            mod.width, mod.segments, mod.limit_method, mod.angle_limit = biseau, segs, "ANGLE", math.radians(40)
        self.pieces.append(ob)
        return ob


REGISTRE = []


def prop(famille, nom, infos=""):
    """Décorateur : enregistre un objet du kit"""
    def deco(fn):
        REGISTRE.append((famille, nom, infos, fn))
        return fn
    return deco

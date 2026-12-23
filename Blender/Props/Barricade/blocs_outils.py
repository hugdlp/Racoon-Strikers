"""
Outils pour monter des blocs de barricade à partir du catalogue : un objet du kit posé = un seul maillage.
Repère d'un bloc : face côté terrain sur le plan y = 0, le bloc est derrière (y > 0), x de 0 à sa longueur, sol à z = 0.
"""
import math

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector
from mathutils.bvhtree import BVHTree

import kit_outils as K


def fusionner(objs, base, nom):
    """Un seul maillage (modificateurs appliqués) à partir de plusieurs objets, dans le repère base"""
    dg = bpy.context.evaluated_depsgraph_get()
    bm, mats, inv = bmesh.new(), [], base.inverted()
    for o in objs:
        me = o.evaluated_get(dg).to_mesh()
        nv, nf = len(bm.verts), len(bm.faces)
        bm.from_mesh(me)
        bm.verts.ensure_lookup_table()
        bm.faces.ensure_lookup_table()
        M = inv @ o.matrix_world
        for v in bm.verts[nv:]:
            v.co = M @ v.co
        for f in bm.faces[nf:]:
            m = o.material_slots[f.material_index].material
            if m not in mats:
                mats.append(m)
            f.material_index = mats.index(m)
        o.evaluated_get(dg).to_mesh_clear()
    me = bpy.data.meshes.new(nom)
    bm.to_mesh(me)
    bm.free()
    for m in mats:
        me.materials.append(m)
    return me


def points(ob, pas=0.05):
    """Sommets + points le long des arêtes longues, en monde"""
    M, me = ob.matrix_world, ob.data
    P = [M @ v.co for v in me.vertices]
    out = list(P)
    for e in me.edges:
        a, b = P[e.vertices[0]], P[e.vertices[1]]
        n = int((b - a).length / pas)
        out += [a.lerp(b, (i + 1) / (n + 1)) for i in range(n)]
    return out


def arbre(ob):
    M = ob.matrix_world
    return BVHTree.FromPolygons([M @ v.co for v in ob.data.vertices], [tuple(p.vertices) for p in ob.data.polygons])


def boite(ob):
    P = [ob.matrix_world @ v.co for v in ob.data.vertices]
    return Vector([min(p[i] for p in P) for i in range(3)]), Vector([max(p[i] for p in P) for i in range(3)])


class Bloc:
    def __init__(self, nom, parent, x0, y0, L, note=""):
        self.nom, self.L, self.o0, self.obs = nom, L, Vector((x0, y0, 0)), []
        self.c = bpy.data.collections.new(nom)
        parent.children.link(self.c)
        self.note = note

    def _lie(self, me, nom):
        ob = bpy.data.objects.new(f"{self.nom}.{nom}", me)
        self.c.objects.link(ob)
        return ob

    def mettre(self, nom, x, av=None, y=None, z=0.0, rx=0, ry=0, rz=0, wx=0, sans=(), seul=None, angles={}, pose=False, contre=None, enfonce=0.0):
        """
        Pose un objet du kit. x = centre ; av = distance entre le plan du terrain et l'avant de l'objet (sinon y = centre) ;
        z = hauteur du dessous ; pose = descend jusqu'à toucher ce qui est déjà là ; contre = direction (dx, dy) où le
        pousser jusqu'au contact ; seul = ne prendre que cette pièce ; wx = bascule finale autour de l'axe x ;
        angles = {pièce: angle de charnière en degrés, ou (rx, ry, rz)}.
        """
        src = [o for o in bpy.data.collections[nom].objects]
        racine = next(o for o in src if o.parent not in src)
        sauve = []
        for o in src:
            for k, a in angles.items():
                if o.name.endswith(k):
                    sauve.append((o, o.rotation_euler.copy()))
                    o.rotation_euler = [math.radians(q) for q in a] if isinstance(a, tuple) else (math.radians(a), 0, 0)
        if sauve:
            bpy.context.view_layer.update()
        if seul:
            pris = [o for o in src if o.name.endswith(seul)]
            base = pris[0].matrix_world
        else:
            pris = [o for o in src if not any(o.name.endswith(s) for s in sans)]
            base = racine.matrix_world
        ob = self._lie(fusionner(pris, base, nom), nom + (("_" + seul.strip(".")) if seul else ""))
        for o, a in sauve:
            o.rotation_euler = a
        if sauve:
            bpy.context.view_layer.update()
        ob.rotation_euler = (Matrix.Rotation(math.radians(wx), 3, "X") @ Euler([math.radians(a) for a in (rx, ry, rz)]).to_matrix()).to_euler()
        bpy.context.view_layer.update()
        mn, mx = boite(ob)
        d = Vector((x - (mn.x + mx.x) / 2, (av - mn.y) if av is not None else (y - (mn.y + mx.y) / 2), z - mn.z))
        ob.location += d + self.o0
        bpy.context.view_layer.update()
        if pose:
            ob.location.z += 3
            bpy.context.view_layer.update()
            self.glisser(ob, (0, 0, -1), 3 + z, enfonce)
        if contre:
            self.glisser(ob, Vector((*contre, 0)).normalized(), 1.0, enfonce)
        self.obs.append(ob)
        return ob

    def glisser(self, ob, d, maxi, enfonce=0.0):
        """Translate ob vers d jusqu'au premier contact avec le bloc"""
        d = Vector(d)
        P, T, best = points(ob), arbre(ob), maxi
        mn, mx = boite(ob)
        for o in self.obs:
            if o is ob:
                continue
            a, b = boite(o)
            if any(abs(d[i]) < 1e-6 and (a[i] > mx[i] or b[i] < mn[i]) for i in range(3)):
                continue
            U = arbre(o)
            for p in P:
                h = U.ray_cast(p, d, best)
                if h[0] is not None:
                    best = min(best, h[3])
            for p in points(o):
                h = T.ray_cast(p, -d, best)
                if h[0] is not None:
                    best = min(best, h[3])
        ob.location += d * (best + (enfonce if best < maxi else 0))
        bpy.context.view_layer.update()
        return best

    def geo(self, g, nom, angle=35):
        """Pièce sur mesure (rubalise, corde, chaîne) dessinée dans le repère du bloc"""
        p = K.Prop(f"{self.nom}.{nom}", "")
        ob = p.piece(g, angle=angle)
        ob.location = self.o0
        self.c.objects.link(ob)
        self.obs.append(ob)
        bpy.context.view_layer.update()
        return ob

    def croisements(self):
        """Paires d'objets qui se traversent : (a, b, profondeur approchée en cm)"""
        out = []
        for i, a in enumerate(self.obs):
            for b in self.obs[i + 1:]:
                (a0, a1), (b0, b1) = boite(a), boite(b)
                if any(a0[k] > b1[k] or b0[k] > a1[k] for k in range(3)):
                    continue
                A, B = arbre(a), arbre(b)
                if not A.overlap(B):
                    continue
                prof = 0.0
                for P, T in ((points(a), B), (points(b), A)):
                    for p in P:
                        co, n, _, d = T.find_nearest(p, 0.3)
                        if co is None or (p - co).dot(n) >= 0 or d <= prof:
                            continue
                        t, k = p.copy(), 0          # vraiment dedans ? parité des traversées
                        while k < 40:
                            h = T.ray_cast(t, Vector((0.31, 0.17, 0.93)))
                            if h[0] is None:
                                break
                            t, k = h[0] + Vector((0.31, 0.17, 0.93)) * 1e-4, k + 1
                        if k % 2:
                            prof = d
                out.append((a.name.split(".", 1)[1], b.name.split(".", 1)[1], round(prof * 100, 1)))
        return out

    def mesures(self):
        bb = [boite(o) for o in self.obs]
        mn = Vector([min(b[0][i] for b in bb) for i in range(3)]) - self.o0
        mx = Vector([max(b[1][i] for b in bb) for i in range(3)]) - self.o0
        return mn, mx

"""Kit de barricade : chaises, tables, pots de plantes, panneaux"""
import math

from kit_outils import Geo, Vector, courbe, noise, prop, rrect, UP

C, T, F, S = "Chaises", "Tables", "Pots", "Panneaux"


# ---------------------------------------------------------------- Chaises (le dossier est vers +Y)
def monobloc(p, mat, casse=False):
    g = Geo()
    g.loft([rrect(0.43, 0.42, 0.06, 0.405), rrect(0.46, 0.45, 0.07, 0.43), rrect(0.44, 0.43, 0.06, 0.445), rrect(0.36, 0.35, 0.05, 0.436)], mat)
    for sx in (-1, 1):
        for sy in (-1, 1):
            if casse and (sx, sy) == (1, -1):
                g.tube([(0.19, -0.19, 0.42), (0.20, -0.205, 0.30), (0.215, -0.20, 0.27)], [0.028, 0.026, 0.012], mat, 8)
                continue
            top, bas = Vector((sx * 0.185, sy * 0.18, 0.42)), Vector((sx * 0.245, sy * 0.245, 0))
            g.tube([bas, top], [0.021, 0.030], mat, 8)
    arc = courbe([(-0.225, 0.20, 0.44), (-0.225, 0.255, 0.66), (-0.17, 0.295, 0.82), (0, 0.31, 0.875), (0.17, 0.295, 0.82), (0.225, 0.255, 0.66), (0.225, 0.20, 0.44)], 4)
    g.tube(arc, 0.021, mat, 8)
    for i in range(5):
        if casse and i in (1, 2):
            continue
        x = -0.14 + 0.07 * i
        z1 = 0.85 - 1.6 * x * x
        g.loft([[Vector((x + sx * 0.019, 0.195 + dy, 0.43)) for sx, dy in ((-1, 0), (1, 0), (1, 0.016), (-1, 0.016))],
                [Vector((x + sx * 0.021, 0.297 + dy, z1)) for sx, dy in ((-1, 0), (1, 0), (1, 0.016), (-1, 0.016))]], mat)
    for s in (-1, 1):
        g.tube(courbe([(s * 0.23, 0.245, 0.64), (s * 0.265, 0.02, 0.655), (s * 0.262, -0.17, 0.645), (s * 0.245, -0.215, 0.58), (s * 0.215, -0.195, 0.43)], 4), 0.020, mat, 8)
    p.piece(g)


prop(C, "Chaise_Monobloc", "plastique de jardin")(lambda p: monobloc(p, "Plastique_Jauni"))
prop(C, "Chaise_Monobloc_Cassee", "un pied et deux lattes en moins")(lambda p: monobloc(p, "Volet_Vert_Passe", True))


def coque(g, w, h, e, mat, creux=0.03, n=8, c=(0, 0, 0), arr=0.25):
    """Panneau cintré (dossier, assise) dans le plan xz, creusé vers +y"""
    f = lambda x: creux * (1 - (2 * x / w) ** 2)
    rings = []
    for i in range(n + 1):
        x = -w / 2 + w * i / n
        k = 1 - arr * abs(2 * x / w) ** 6
        rings.append([Vector(c) + Vector((x, f(x) + y, z * h / 2 * k)) for y, z in ((0, -1), (e, -1), (e, 1), (0, 1))])
    g.loft(rings, mat)


@prop(C, "Chaise_Ecole", "tube et contreplaqué")
def _(p):
    g = Geo()
    for s in (-1, 1):
        g.tube(courbe([(s * 0.20, 0.27, 0.012), (s * 0.185, 0.17, 0.43), (s * 0.175, 0.225, 0.78)], 4), 0.014, "Volet_Bleu_Passe", 8)
        g.tube(courbe([(s * 0.21, -0.23, 0.012), (s * 0.19, -0.165, 0.40), (s * 0.183, -0.08, 0.425), (s * 0.183, 0.17, 0.425)], 4), 0.014, "Volet_Bleu_Passe", 8)
        for y in (0.27, -0.23):
            g.cyl((s * (0.20 if y > 0 else 0.21), y, 0), (s * (0.20 if y > 0 else 0.21), y, 0.03), 0.018, "Caoutchouc", 8)
    g.cyl((-0.195, 0.22, 0.22), (0.195, 0.22, 0.22), 0.011, "Volet_Bleu_Passe", 8)
    with g.at((0, -0.01, 0.445), rx=-90):
        coque(g, 0.40, 0.38, 0.014, "Contreplaque", creux=0.014)
    with g.at((0, 0.185, 0.69), rx=-9):
        coque(g, 0.40, 0.19, 0.014, "Contreplaque", creux=0.03)
    p.piece(g)


@prop(C, "Chaise_Bistrot", "bois courbé, assise ronde")
def _(p):
    g = Geo()
    m = "Bois_Sombre"
    g.tour([(0.185, 0.43), (0.205, 0.437), (0.205, 0.462), (0.17, 0.468), (0.05, 0.458)], [m, m, m, "Cannage"], 24)
    for s in (-1, 1):
        g.tube([(s * 0.19, -0.18, 0), (s * 0.135, -0.13, 0.44)], [0.013, 0.02], m, 8)
    arc = courbe([(-0.20, 0.23, 0), (-0.155, 0.155, 0.44), (-0.18, 0.21, 0.72), (-0.11, 0.245, 0.88), (0.11, 0.245, 0.88), (0.18, 0.21, 0.72), (0.155, 0.155, 0.44), (0.20, 0.23, 0)], 5)
    g.tube(arc, 0.017, m, 8)
    g.tube(courbe([(-0.095, 0.17, 0.46), (-0.10, 0.20, 0.65), (0, 0.228, 0.79), (0.10, 0.20, 0.65), (0.095, 0.17, 0.46)], 5), 0.012, m, 8)
    g.tour([(0.142, 0.205), (0.152, 0.214), (0.142, 0.223), (0.132, 0.214)], m, 24, boucle=True)
    p.piece(g)


@prop(C, "Chaise_Pliante", "métal, repliable")
def _(p):
    g = Geo()
    m = "Volet_Vert_Passe"
    for s in (-1, 1):
        g.tube([(s * 0.21, -0.23, 0), (s * 0.21, 0.09, 0.50), (s * 0.21, 0.24, 0.84)], 0.013, m, 8)
        g.tube([(s * 0.185, 0.25, 0), (s * 0.185, -0.17, 0.44)], 0.013, m, 8)
        g.cyl((s * 0.18, 0.015, 0.243), (s * 0.225, 0.015, 0.243), 0.018, "Metal", 8)
    g.cyl((-0.21, -0.215, 0.025), (0.21, -0.215, 0.025), 0.011, m, 8)
    g.cyl((-0.185, 0.235, 0.025), (0.185, 0.235, 0.025), 0.011, m, 8)
    for i in range(5):
        g.box(0, -0.17 + 0.075 * i, 0.44, 0.40, 0.055, 0.014, "Planche")
    for z, y in ((0.70, 0.185), (0.79, 0.222)):
        with g.at((0, y, z), rx=-23):
            g.box(0, -0.012, 0, 0.42, 0.014, 0.065, "Planche")
    p.piece(g)


@prop(C, "Fauteuil_Bureau", "éventré, un accoudoir en moins")
def _(p):
    g = Geo()
    for i in range(5):
        a = 2 * math.pi * i / 5 + 0.3
        d = Vector((math.cos(a), math.sin(a), 0))
        g.tube([d * 0.03 + UP * 0.12, d * 0.27 + UP * 0.085], [0.032, 0.020], "Caoutchouc", 8)
        n = Vector((-d.y, d.x, 0))
        c = d * 0.275 + UP * 0.035
        for s in (-1, 1):
            g.cyl(c + n * s * 0.008, c + n * s * 0.026, 0.035, "Fond_Bac", 12)
        g.cyl(c, c + UP * 0.04, 0.012, "Metal", 6)
    g.cyl((0, 0, 0.10), (0, 0, 0.25), 0.035, "Caoutchouc", 12)
    g.cyl((0, 0, 0.25), (0, 0, 0.40), 0.020, "Metal_Clair", 12)
    g.box(0, 0, 0.395, 0.24, 0.24, 0.03, "Caoutchouc")
    g.tube(courbe([(0, 0.05, 0.40), (0, 0.27, 0.41), (0, 0.30, 0.55), (0, 0.27, 0.70)], 4), 0.022, "Caoutchouc", 8)
    g.tube(courbe([(0.20, 0.02, 0.41), (0.30, 0.02, 0.43), (0.30, 0.02, 0.60)], 4), 0.016, "Caoutchouc", 8)
    g.loft([rrect(0.06, 0.26, 0.025, 0.60, cx=0.30, cy=-0.02), rrect(0.07, 0.27, 0.03, 0.62, cx=0.30, cy=-0.02), rrect(0.05, 0.25, 0.02, 0.635, cx=0.30, cy=-0.02)], "Caoutchouc")
    p.piece(g)
    a = Geo()
    a.coussin(0.50, 0.50, 0.11, "Tissu_Bleu", n=7, carre=0.42)
    a.boule((0.10, -0.14, 0.10), 0.075, "Mousse", sub=2, bruit=0.7, ecrase=(1.3, 1, 0.35), graine=2)     # mousse qui sort
    p.piece(a, "Assise", (0, 0, 0.42), angle=60)
    b = Geo()
    b.coussin(0.44, 0.52, 0.09, "Tissu_Bleu", n=7, carre=0.42)
    p.piece(b, "Dossier", (0, 0.27, 0.80), rot=(80, 0, 0), angle=60)


@prop(C, "Tabouret_Metal", "tabouret d'atelier")
def _(p):
    g = Geo()
    g.tour([(0.15, 0.60), (0.165, 0.607), (0.165, 0.625), (0.14, 0.632), (0.03, 0.625)], ["Rouille", "Barriere_Rouge", "Barriere_Rouge", "Barriere_Rouge"], 24)
    for i in range(4):
        a = math.pi / 4 + math.pi / 2 * i
        d = Vector((math.cos(a), math.sin(a), 0))
        g.tube([d * 0.215, d * 0.12 + UP * 0.61], 0.014, "Barriere_Rouge", 8)
        g.cyl(d * 0.215, d * 0.212 + UP * 0.03, 0.019, "Caoutchouc", 8)
    g.tour([(0.170, 0.20), (0.180, 0.21), (0.170, 0.22), (0.160, 0.21)], "Barriere_Rouge", 24, boucle=True)
    p.piece(g)


# ---------------------------------------------------------------- Tables
@prop(T, "Table_Plastique", "table de jardin carrée")
def _(p):
    g = Geo()
    m = "Plastique_Jauni"
    g.loft([rrect(0.84, 0.84, 0.09, 0.665), rrect(0.88, 0.88, 0.10, 0.68), rrect(0.88, 0.88, 0.10, 0.70), rrect(0.84, 0.84, 0.09, 0.712)], m)
    g.tour([(0.028, 0.708), (0.028, 0.716)], "Fond_Bac", 12)
    for i in range(6):
        g.box(-0.30 + 0.12 * i, 0, 0.711, 0.014, 0.68, 0.003, "Salissure")
    for sx in (-1, 1):
        for sy in (-1, 1):
            g.tube([(sx * 0.385, sy * 0.385, 0), (sx * 0.345, sy * 0.345, 0.67)], [0.026, 0.040], m, 10)
        g.box(sx * 0.35, 0, 0.60, 0.02, 0.70, 0.07, m)
        g.box(0, sx * 0.35, 0.60, 0.70, 0.02, 0.07, m)
    p.piece(g)


@prop(T, "Table_Bistrot", "guéridon rond, pied en fonte")
def _(p):
    g = Geo()
    g.tour([(0.29, 0.69), (0.31, 0.695), (0.31, 0.72), (0.295, 0.725)], ["Fer_Forge", "Cuivre", "Marbre"], 28)
    g.tour([(0.05, 0.05), (0.035, 0.10), (0.028, 0.16), (0.038, 0.30), (0.026, 0.36), (0.026, 0.60), (0.05, 0.66), (0.14, 0.69)], "Fer_Forge", 14)
    for i in range(3):
        a = 2 * math.pi * i / 3 + math.pi / 2
        d = Vector((math.cos(a), math.sin(a), 0))
        g.tube(courbe([d * 0.02 + UP * 0.15, d * 0.13 + UP * 0.13, d * 0.23 + UP * 0.03, d * 0.27 + UP * 0.02], 4), 0.020, "Fer_Forge", 8)
    p.piece(g)


@prop(T, "Table_Treteaux", "planche sur deux tréteaux, démontable")
def _(p):
    g = Geo()
    for i, m in enumerate(("Planche", "Contreplaque", "Planche")):
        g.box(0, -0.22 + 0.22 * i, 0, 1.5, 0.214, 0.03, m)
    for x in (-0.5, 0.5):
        g.box(x, 0, -0.018, 0.08, 0.60, 0.018, "Bois_Vieux")
    p.piece(g, origine=(0, 0, 0.72), biseau=0.003, segs=1)
    for x in (-0.48, 0.48):
        t = Geo()
        t.box(0, 0, 0.645, 0.06, 0.62, 0.055, "Palette")
        for sy in (-1, 1):
            for sx in (-1, 1):
                with t.at((sx * 0.02, sy * 0.25, 0.67), ry=-sx * 14):
                    t.box(0, 0, -0.69, 0.035, 0.05, 0.69, "Palette")
            t.box(0, sy * 0.25, 0.20, 0.28, 0.018, 0.05, "Palette")
        p.piece(t, "Treteau", (x, 0, -0.72))


@prop(T, "Table_Cuisine", "formica, pieds chromés")
def _(p):
    g = Geo()
    g.loft([rrect(1.02, 0.66, 0.05, 0.70), rrect(1.02, 0.66, 0.05, 0.735)], "Metal_Clair")
    g.loft([rrect(1.0, 0.64, 0.045, 0.735), rrect(1.0, 0.64, 0.045, 0.742)], "Formica_Jaune")
    for sx in (-1, 1):
        for sy in (-1, 1):
            g.tube([(sx * 0.48, sy * 0.30, 0), (sx * 0.43, sy * 0.25, 0.70)], [0.014, 0.020], "Metal_Clair", 10)
            g.cyl((sx * 0.48, sy * 0.30, 0), (sx * 0.478, sy * 0.298, 0.03), 0.02, "Caoutchouc", 8)
    g.box(0, -0.29, 0.62, 0.40, 0.03, 0.08, "Formica_Jaune")
    g.cyl((-0.06, -0.325, 0.66), (0.06, -0.325, 0.66), 0.010, "Metal_Clair", 8)
    p.piece(g)


@prop(T, "Table_Basse", "basse et massive : bonne base de barricade")
def _(p):
    g = Geo()
    g.box(0, 0, 0.36, 0.95, 0.52, 0.045, "Bois_Sombre")
    g.box(0, 0, 0.12, 0.82, 0.40, 0.022, "Bois_Vieux")
    for sx in (-1, 1):
        for sy in (-1, 1):
            g.box(sx * 0.42, sy * 0.21, 0, 0.055, 0.055, 0.36, "Bois_Sombre")
        g.box(sx * 0.42, 0, 0.29, 0.03, 0.38, 0.06, "Bois_Sombre")
        g.box(0, sx * 0.21, 0.29, 0.80, 0.03, 0.06, "Bois_Sombre")
    p.piece(g, biseau=0.005)


# ---------------------------------------------------------------- Pots de plantes
def pot(g, r, h, mat="Pot", c=(0, 0), seg=20):
    g.tour([(r * 0.70, 0), (r * 0.94, h * 0.80), (r * 1.08, h * 0.80), (r * 1.08, h), (r * 0.94, h), (r * 0.90, h * 0.86)], [mat] * 5, seg, c=c)
    g.tour([(r * 0.92, h * 0.84), (r * 0.90, h * 0.90)], "Terre_Sombre", seg, c=c)


def touffe(g, r, c, R_, n, mats, L, W_, z_min=0.0, tombe=0.15, ecr=1.0, tige=None):
    """Boule de feuilles tournées vers l'extérieur"""
    for _ in range(n):
        z = r.uniform(z_min, 1)
        a, k = r.uniform(0, 6.283), math.sqrt(1 - z * z)
        d = Vector((k * math.cos(a), k * math.sin(a), z))
        p = Vector(c) + Vector((d.x, d.y, d.z * ecr)) * R_ * r.uniform(0.55, 1.0)
        v = (d + Vector((r.uniform(-1, 1), r.uniform(-1, 1), r.uniform(-0.6, 0.8))) * 0.55).normalized()
        g.feuille(p, v, (d * 0.6 + UP).normalized(), L * r.uniform(0.75, 1.2), W_, r.choice(mats), tombe)


VERTS = ("Feuillage", "Feuillage", "Feuillage_Clair", "Feuillage_Sombre")


@prop(F, "Pot_Geranium", "terre cuite, géranium de balcon")
def _(p):
    r = p.rng
    g = Geo()
    pot(g, 0.17, 0.27)
    p.piece(g)
    f = Geo()
    f.boule((0, 0, 0.30), 0.12, "Feuillage_Sombre", sub=2, bruit=0.5, ecrase=(1.1, 1.1, 0.8), graine=1)
    touffe(f, r, (0, 0, 0.27), 0.20, 90, VERTS, 0.095, 0.09, tombe=0.1)
    for i in range(8):
        a, k = r.uniform(0, 6.28), r.uniform(0.04, 0.17)
        q = Vector((k * math.cos(a), k * math.sin(a), 0.50 - k * 0.5))
        f.tube([(q.x * 0.5, q.y * 0.5, 0.30), q], 0.005, "Feuillage_Clair", 4)
        f.boule(q, 0.045, "Geranium", sub=1, bruit=0.7, ecrase=(1, 1, 0.75), graine=i)
    p.piece(f, "Plante", angle=50)


@prop(F, "Jardiniere", "bac de fenêtre en plastique")
def _(p):
    r = p.rng
    g = Geo()
    g.loft([rrect(0.70, 0.15, 0.03, 0), rrect(0.76, 0.19, 0.03, 0.17), rrect(0.80, 0.22, 0.04, 0.17), rrect(0.80, 0.22, 0.04, 0.195), rrect(0.74, 0.17, 0.03, 0.195), rrect(0.73, 0.16, 0.03, 0.165)],
           ["Bac_Vert"] * 5)
    g.loft([rrect(0.735, 0.165, 0.03, 0.16), rrect(0.73, 0.16, 0.03, 0.175)], "Terre_Sombre")
    p.piece(g)
    f = Geo()
    for i, x in enumerate((-0.27, -0.09, 0.09, 0.27)):
        if i != 2:
            f.boule((x, 0, 0.21), 0.075, "Feuillage_Sombre", sub=2, bruit=0.6, ecrase=(1.1, 0.95, 0.9), graine=i)
        if i == 2:
            for _ in range(7):                  # celle-là est morte
                a = r.uniform(0, 6.28)
                f.tube([(x, 0, 0.16), (x + 0.05 * math.cos(a), 0.05 * math.sin(a), 0.27), (x + 0.11 * math.cos(a), 0.09 * math.sin(a), 0.25)], [0.006, 0.005, 0.003], "Herbe_Seche", 4)
            continue
        touffe(f, r, (x, 0, 0.18), 0.115, 60, VERTS, 0.085, 0.06, tombe=0.35)
        for _ in range(6):
            a = r.uniform(0, 6.28)
            f.boule((x + 0.09 * math.cos(a), 0.09 * math.sin(a), 0.27 + r.uniform(-0.05, 0.03)), 0.028, ("Geranium", "Tag_Rose", "", "Couvercle_Jaune")[i], sub=1, bruit=0.5, graine=i + a)
    p.piece(f, "Plante", angle=50)


@prop(F, "Bac_Laurier", "gros bac de terrasse en plastique, un vrai mur")
def _(p):
    r = p.rng
    g = Geo()
    g.loft([rrect(0.40, 0.40, 0.03, 0.03), rrect(0.46, 0.46, 0.03, 0.40), rrect(0.50, 0.50, 0.03, 0.40), rrect(0.50, 0.50, 0.03, 0.44), rrect(0.42, 0.42, 0.03, 0.44), rrect(0.42, 0.42, 0.03, 0.39)], "Pot")
    g.loft([rrect(0.43, 0.43, 0.03, 0.37), rrect(0.42, 0.42, 0.03, 0.405)], "Terre_Sombre")
    for sx in (-1, 1):
        for sy in (-1, 1):
            g.box(sx * 0.15, sy * 0.15, 0, 0.07, 0.07, 0.03, "Pot")
    p.piece(g)
    f = Geo()
    for a, k in ((0.3, 0.05), (2.4, 0.07), (4.4, 0.06)):
        f.tube(courbe([(k * math.cos(a), k * math.sin(a), 0.38), (0.6 * k * math.cos(a + 1), 0.6 * k * math.sin(a + 1), 0.60), (2 * k * math.cos(a), 2 * k * math.sin(a), 0.85)], 3), 0.014, "Bois_Vieux", 6)
    f.boule((0, 0, 0.88), 0.24, "Feuillage_Sombre", sub=3, bruit=0.7, ecrase=(1, 1, 1.15), graine=4)
    touffe(f, r, (0, 0, 0.88), 0.32, 260, ("Feuillage_Sombre", "Feuillage", "Feuillage"), 0.15, 0.05, z_min=-0.85, ecr=1.15)
    p.piece(f, "Plante", angle=50)


@prop(F, "Pot_Agave", "piquant : bon haut de barricade")
def _(p):
    r = p.rng
    g = Geo()
    pot(g, 0.19, 0.25)
    p.piece(g)
    f = Geo()
    for i in range(22):
        a, e = i * 2.4, math.radians(12 + 3.3 * i)
        d = Vector((math.cos(a) * math.cos(e), math.sin(a) * math.cos(e), math.sin(e)))
        L = 0.36 - 0.006 * i
        s = Vector((-math.sin(a), math.cos(a), 0))
        u = s.cross(d) * -1
        rings = []
        for t, w in ((0, 0.055), (0.35, 0.075), (0.75, 0.045), (1, 0.004)):
            q = Vector((0, 0, 0.23)) + d * L * t + UP * 0.05 * math.sin(math.pi * t) * math.cos(e)
            rings.append([q - s * w / 2, q - u * w * 0.10, q + s * w / 2, q + u * w * 0.22])
        f.loft(rings, "Olivier" if i % 3 else "Olivier_Clair")
    p.piece(f, "Plante", angle=50)


@prop(F, "Pot_Casse", "terre cuite brisée, motte à l'air")
def _(p):
    r = p.rng
    g = Geo()
    n, m = 20, 7
    haut = [0.27 if 5 < i < 18 else 0.12 + 0.05 * r.random() for i in range(n)]
    haut[5], haut[18] = 0.20, 0.22
    R0 = lambda z: 0.12 + 0.045 * z / 0.27
    rings = []
    for k in (0, 1, 2, 3):
        ring = []
        for i in range(n):
            a = 2 * math.pi * i / n
            z = (0, haut[i], haut[i], 0.02)[k]
            rr = R0(z) - (0.016 if k > 1 else 0)
            ring.append(Vector((rr * math.cos(a), rr * math.sin(a), z)))
        rings.append(ring)
    g.loft(rings, "Pot")
    p.piece(g)
    t = Geo()
    t.tour([(0.090, 0.02), (0.100, 0.10), (0.095, 0.16), (0.06, 0.205), (0.02, 0.215)], "Terre_Sombre", 14)
    t.map(lambda q: q * (1 + 0.10 * noise.noise(q * 14)))
    for i in range(9):
        a = r.uniform(0, 6.28)
        t.tube(courbe([(0, 0, 0.22), (0.05 * math.cos(a), 0.05 * math.sin(a), 0.36), (0.16 * math.cos(a), 0.16 * math.sin(a), 0.40 + r.uniform(-0.08, 0.08))], 3), 0.006, "Herbe_Seche", 4)
    p.piece(t, "Motte", angle=50)
    d = Geo()
    for i in range(5):
        with d.at((0.16 + 0.10 * r.random(), r.uniform(-0.16, 0.12), 0.018), rz=r.uniform(0, 360), rx=r.uniform(-9, 9)):
            q = [(r.uniform(0.04, 0.07) * math.cos(k * 1.4), r.uniform(0.03, 0.06) * math.sin(k * 1.4)) for k in range(4)]
            d.add([Vector((x, y, z)) for z in (-0.007, 0.007) for x, y in q], [(3, 2, 1, 0), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], "Pot")
    for i in range(4):
        d.boule((0.17 + 0.12 * r.random(), r.uniform(-0.14, 0.10), 0.014), r.uniform(0.012, 0.022), "Terre_Sombre", sub=1, bruit=0.6, graine=i)
    p.piece(d, "Debris")


@prop(F, "Plante_Conserve", "grosse boîte de conserve recyclée")
def _(p):
    r = p.rng
    g = Geo()
    prof = [(0.10, 0), (0.104, 0.006)]
    for i in range(12):
        prof.append((0.100 if i % 2 else 0.096, 0.02 + 0.018 * i))
    prof += [(0.104, 0.235), (0.104, 0.245), (0.092, 0.245), (0.092, 0.20)]
    mats = ["Metal_Clair"] * (len(prof) - 1)
    for i in range(3, 12):
        mats[i] = "Tomate"
    g.tour(prof, mats, 20)
    g.tour([(0.095, 0.19), (0.094, 0.215)], "Terre_Sombre", 20)
    p.piece(g)
    f = Geo()
    f.boule((0, 0, 0.28), 0.085, "Feuillage_Sombre", sub=2, bruit=0.6, ecrase=(1, 1, 1.0), graine=8)
    touffe(f, r, (0, 0, 0.28), 0.12, 150, ("Feuillage_Clair", "Feuillage"), 0.075, 0.05, z_min=-0.2, ecr=1.15)
    p.piece(f, "Plante", angle=50)


@prop(F, "Pneu_Plante", "pneu devenu jardinière")
def _(p):
    r = p.rng
    g = Geo()
    pneu(g, 0.32, 0.19)
    g.tour([(0.20, 0.03), (0.21, 0.13)], "Terre_Sombre", 20)
    p.piece(g)
    f = Geo()
    for i in range(34):
        a, k = r.uniform(0, 6.28), 0.16 * math.sqrt(r.random())
        q, h = Vector((k * math.cos(a), k * math.sin(a), 0.12)), r.uniform(0.15, 0.36)
        d = Vector((math.cos(a), math.sin(a), 0)) * h * 0.45
        f.tube([q, q + d * 0.4 + UP * h * 0.7, q + d + UP * h], [0.008, 0.006, 0.001], r.choice(("Herbe", "Herbe", "Herbe_Seche")), 4)
    p.piece(f, "Plante", angle=50)


def pneu(g, R_, l):
    e = R_ * 0.38
    prof = [(R_ - e, l * 0.18), (R_ - e * 0.75, l * 0.04), (R_ - e * 0.18, 0.004), (R_, l * 0.16), (R_, l * 0.84), (R_ - e * 0.18, l - 0.004), (R_ - e * 0.75, l * 0.96), (R_ - e, l * 0.82),
            (R_ - e * 0.8, l * 0.75), (R_ - e * 0.8, l * 0.25)]
    g.tour(prof, "Caoutchouc", 32, boucle=True)
    for i in range(32):                         # crampons
        with g.at(rz=360 * i / 32):
            for z, a in ((l * 0.33, 12), (l * 0.67, -12)):
                with g.at((R_ + 0.002, 0, z), rx=a):
                    g.box(0, 0, -l * 0.13, 0.012, R_ * 0.12, l * 0.26, "Caoutchouc")


# ---------------------------------------------------------------- Panneaux
def pied(p, h=1.25, z_plaque=None):
    """Poteau sur socle lesté : renvoie la hauteur du centre de la plaque"""
    g = Geo()
    g.loft([rrect(0.44, 0.34, 0.05, 0), rrect(0.44, 0.34, 0.05, 0.07), rrect(0.36, 0.26, 0.04, 0.10)], "Caoutchouc")
    g.box(0, 0, 0.10, 0.05, 0.03, h - 0.10, "Echafaudage")
    g.box(0, 0, 0.10, 0.09, 0.07, 0.05, "Metal")
    p.piece(g)


def disque(g, r, mat, y=0.0, e=0.014, seg=32):
    g.cyl((0, y - e / 2, 0), (0, y + e / 2, 0), r, mat, seg)


def rond(r, seg=32, dx=0, dz=0):
    return [(dx + r * math.cos(2 * math.pi * i / seg), dz + r * math.sin(2 * math.pi * i / seg)) for i in range(seg)]


def reg(n, r, a0=0.0):
    return [(r * math.cos(a0 + 2 * math.pi * i / n), r * math.sin(a0 + 2 * math.pi * i / n)) for i in range(n)]


def panneau(h, dessin, infos=""):
    """Panneau sur pied : dessin(g) dessine la plaque centrée, face vers -Y"""
    def f(p):
        pied(p, h)
        g = Geo()
        dessin(g)
        p.piece(g, "Plaque", (0, -0.026, h - 0.22))
    return f


def d_interdit(g):
    disque(g, 0.25, "Panneau_Blanc")
    disque(g, 0.235, "Panneau_Rouge", y=-0.004)
    g.plaque([(-0.17, -0.04), (0.17, -0.04), (0.17, 0.04), (-0.17, 0.04)], -0.016, -0.009, "Panneau_Blanc")


def d_stop(g):
    o = reg(8, 0.27, math.pi / 8)
    g.plaque(o, -0.007, 0.007, "Panneau_Blanc")
    g.plaque([(x * 0.93, z * 0.93) for x, z in o], -0.011, -0.006, "Panneau_Rouge")
    with g.at((0, -0.013, 0)):
        g.texte("STOP", 0.125, "Panneau_Blanc", gras=0.004, larg=0.42)


def d_stationner(g):
    disque(g, 0.25, "Panneau_Rouge")
    disque(g, 0.20, "Panneau_Bleu", y=-0.004)
    with g.at((0, -0.012, 0), ry=45):
        g.plaque([(-0.205, -0.024), (0.205, -0.024), (0.205, 0.024), (-0.205, 0.024)], -0.004, 0.003, "Panneau_Rouge")


def d_fleche(g):
    disque(g, 0.25, "Panneau_Blanc")
    disque(g, 0.235, "Panneau_Bleu", y=-0.004)
    with g.at(ry=40):
        g.plaque([(-0.17, -0.028), (0.03, -0.028), (0.03, -0.10), (0.18, 0), (0.03, 0.10), (0.03, 0.028), (-0.17, 0.028)], -0.016, -0.009, "Panneau_Blanc")


def d_30(g):
    disque(g, 0.25, "Panneau_Rouge")
    disque(g, 0.195, "Panneau_Blanc", y=-0.004)
    with g.at((0, -0.013, 0)):
        g.texte("30", 0.17, "Fer_Forge", gras=0.006, larg=0.30)


prop(S, "Sens_Interdit")(panneau(1.25, d_interdit))
prop(S, "Stop", "arraché du carrefour")(panneau(1.30, d_stop))
prop(S, "Stationnement_Interdit", "panneau bas de chantier")(panneau(0.85, d_stationner))
prop(S, "Fleche_Obligatoire")(panneau(0.80, d_fleche))
prop(S, "Limite_30")(panneau(1.15, d_30))


def trepied(p, w, h, z0=0.0):
    """Chevalet métallique : deux pieds devant, un derrière"""
    g = Geo()
    for s in (-1, 1):
        g.cyl((s * w / 2, -0.02, 0), (s * w * 0.32, 0.02, h), 0.013, "Echafaudage", 8)
    g.cyl((0, 0.40, 0), (0, 0.03, h * 0.92), 0.013, "Echafaudage", 8)
    g.cyl((-w * 0.33, 0.02, h * 0.92), (w * 0.33, 0.02, h * 0.92), 0.012, "Echafaudage", 8)
    g.cyl((-w * 0.45, 0, h * 0.22), (w * 0.45, 0, h * 0.22), 0.010, "Echafaudage", 8)
    p.piece(g)


@prop(S, "Travaux_AK5", "triangle « travaux » sur trépied")
def _(p):
    trepied(p, 0.55, 0.62)
    g = Geo()
    R_ = 0.44
    tri = lambda r: [(r * math.cos(a), r * math.sin(a)) for a in (math.pi / 2, math.pi * 7 / 6, math.pi * 11 / 6)]

    def arrondi(r, c):
        t = tri(r)
        out = []
        for i in range(3):
            a, b, d = Vector(t[i - 1]), Vector(t[i]), Vector(t[(i + 1) % 3])
            out += [tuple(b + (a - b).normalized() * c), tuple(b + (a - b).normalized() * c * 0.35 + (d - b).normalized() * c * 0.35), tuple(b + (d - b).normalized() * c)]
        return out
    g.plaque(arrondi(R_, 0.06), -0.007, 0.007, "Panneau_Rouge")
    g.plaque(arrondi(R_ * 0.72, 0.03), -0.012, -0.006, "Panneau_Jaune")
    n = "Fer_Forge"                             # le bonhomme et son tas
    y0, y1 = -0.017, -0.011
    g.plaque(rond(0.030, 12, 0.005, 0.155), y0, y1, n)
    g.plaque([(-0.045, 0.03), (0.0, 0.02), (0.035, 0.09), (0.02, 0.125), (-0.015, 0.12)], y0, y1, n)
    g.plaque([(-0.045, 0.03), (-0.075, -0.11), (-0.045, -0.11), (-0.012, 0.022)], y0, y1, n)
    g.plaque([(-0.02, 0.028), (0.03, -0.03), (0.022, -0.11), (0.052, -0.11), (0.062, -0.02), (0.005, 0.035)], y0, y1, n)
    g.plaque([(0.015, 0.115), (0.075, 0.045), (0.09, 0.058), (0.035, 0.125)], y0, y1, n)
    g.plaque([(0.03, 0.10), (0.125, -0.06), (0.137, -0.052), (0.042, 0.108)], y0, y1, n)
    g.plaque([(0.085, -0.11), (0.125, -0.055), (0.155, -0.045), (0.20, -0.11)], y0, y1, n)
    p.piece(g, "Plaque", (0, -0.030, 0.46), rot=(-4, 0, 0))


@prop(S, "Route_Barree", "grande plaque jaune sur trépied")
def _(p):
    trepied(p, 0.70, 0.75)
    g = Geo()
    poly = [(-0.45, -0.20), (0.45, -0.20), (0.45, 0.20), (-0.45, 0.20)]
    g.plaque(poly, -0.008, 0.008, "Fer_Forge")
    g.plaque([(x * 0.965, z * 0.92) for x, z in poly], -0.012, -0.007, "Panneau_Jaune")
    for t, z in (("ROUTE", 0.085), ("BARRÉE", -0.085)):
        with g.at((0, -0.014, z)):
            g.texte(t, 0.115, "Fer_Forge", gras=0.004, larg=0.78)
    p.piece(g, "Plaque", (0, -0.035, 0.52), rot=(-4, 0, 0))


@prop(S, "Deviation", "flèche jaune")
def _(p):
    pied(p, 0.95)
    g = Geo()
    f = [(-0.48, -0.11), (0.34, -0.11), (0.50, 0), (0.34, 0.11), (-0.48, 0.11)]
    g.plaque(f, -0.007, 0.007, "Fer_Forge")
    g.plaque([(-0.465, -0.095), (0.335, -0.095), (0.475, 0), (0.335, 0.095), (-0.465, 0.095)], -0.012, -0.006, "Panneau_Jaune")
    with g.at((-0.05, -0.014, 0)):
        g.texte("DÉVIATION", 0.085, "Fer_Forge", gras=0.003, larg=0.70)
    p.piece(g, "Plaque", (0, -0.026, 0.82))


@prop(S, "Chevrons_K8", "panneau de virage : long, bas, très lisible")
def _(p):
    g = Geo()
    for s in (-1, 1):
        g.box(s * 0.42, 0.03, 0.03, 0.045, 0.03, 0.55, "Echafaudage")
        g.box(s * 0.42, 0.03, 0, 0.06, 0.46, 0.035, "Metal")
    p.piece(g)
    c = Geo()
    c.plaque([(-0.62, -0.17), (0.62, -0.17), (0.62, 0.17), (-0.62, 0.17)], -0.008, 0.008, "Panneau_Blanc")
    for i in range(4):
        x = -0.575 + 0.29 * i
        c.plaque([(x, -0.155), (x + 0.13, -0.155), (x + 0.28, 0), (x + 0.13, 0.155), (x, 0.155), (x + 0.15, 0)], -0.014, -0.007, "Panneau_Rouge")
    p.piece(c, "Plaque", (0, -0.0, 0.40))

"""Kit de barricade : le reste de ce qu'on trouve dans la rue"""
import math

from kit_outils import Geo, Vector, courbe, noise, prop, rrect, UP
from kit_mobilier import pneu
from kit_poubelles import planche

D, A = "Encombrants", "Liens"


@prop(D, "Pneu")
def _(p):
    g = Geo()
    pneu(g, 0.32, 0.20)
    p.piece(g)


@prop(D, "Touret", "bobine de câble de chantier")
def _(p):
    g = Geo()
    R_, l = 0.42, 0.50
    for z in (0, l - 0.05):
        g.tour([(R_, z), (R_, z + 0.05), (0.06, z + 0.05), (0.06, z)], "Palette", 28, boucle=True)
        for s in (0, 0.05):
            for i in range(-2, 3):              # joints des planches
                x = i * 0.15
                L = 2 * math.sqrt(R_ ** 2 - x ** 2) - 0.03
                g.box(x, 0, z + s - 0.0025, 0.012, L, 0.005, "Bois_Vieux")
    g.tour([(0.20, 0.05), (0.20, l - 0.05)], "Bois_Vieux", 20)
    for i in range(4):
        a = math.pi / 4 + math.pi / 2 * i
        for z in (-0.004, l - 0.008):
            g.cyl((0.14 * math.cos(a), 0.14 * math.sin(a), z), (0.14 * math.cos(a), 0.14 * math.sin(a), z + 0.014), 0.022, "Rouille", 6)
    g.tour([(0.225, 0.07), (0.245, 0.09), (0.245, 0.25), (0.215, 0.27)], "Gaine", 20)      # reste de câble
    p.piece(g)


@prop(D, "Fut_Metal", "fût de 200 l rouillé")
def _(p):
    g = Geo()
    m, r = "Fut_Bleu", "Rouille"
    prof = [(0.27, 0), (0.285, 0), (0.285, 0.02), (0.272, 0.03), (0.272, 0.27), (0.285, 0.28), (0.285, 0.30), (0.272, 0.31), (0.272, 0.55), (0.285, 0.56), (0.285, 0.58), (0.272, 0.59),
            (0.272, 0.83), (0.285, 0.84), (0.285, 0.86), (0.268, 0.86), (0.266, 0.84), (0.02, 0.84)]
    g.tour(prof, [r, r, r, m, m, m, m, m, m, m, m, m, r, r, r, m, m], 28)
    for x, k in ((0.17, 0.035), (-0.19, 0.022)):
        g.tour([(k, 0.835), (k, 0.856), (k * 0.6, 0.86)], "Metal", 12, c=(x, 0))
    p.piece(g)


@prop(D, "Bidon_Plastique", "bidon bleu à cercle")
def _(p):
    g = Geo()
    m = "Panneau_Bleu"
    g.tour([(0.20, 0), (0.22, 0.02), (0.225, 0.06), (0.225, 0.52), (0.205, 0.56), (0.205, 0.585)], m, 24)
    g.tour([(0.212, 0.58), (0.222, 0.585), (0.222, 0.625), (0.20, 0.645), (0.05, 0.645)], ["Metal_Clair", "Metal_Clair", "Caoutchouc", "Caoutchouc"], 24)
    for s in (-1, 1):
        with g.at((s * 0.225, 0, 0.45), rz=0 if s > 0 else 180):
            g.tube(courbe([(-0.01, -0.06, 0), (0.035, -0.05, 0), (0.035, 0.05, 0), (-0.01, 0.06, 0)], 3), 0.012, "Caoutchouc", 6)
    p.piece(g)


@prop(D, "Jerrican", "tôle verte")
def _(p):
    g = Geo()
    m = "Bac_Vert"
    g.loft([[Vector((x, y, z)) for x, z in ((-0.17, 0.02), (-0.15, 0), (0.15, 0), (0.17, 0.02), (0.17, 0.36), (0.13, 0.42), (-0.15, 0.42), (-0.17, 0.40))] for y in (-0.075, 0.075)], m)
    for s in (-1, 1):
        for a in (1, -1):
            with g.at((0, s * 0.076, 0.21), ry=a * 48):
                g.box(0, 0, -0.012, 0.36, 0.014, 0.024, m)
    for y in (-0.045, 0, 0.045):
        g.tube([(-0.12, y, 0.41), (-0.10, y, 0.465), (0.05, y, 0.465), (0.07, y, 0.41)], 0.010, m, 6)
    with g.at((0.135, 0, 0.41), ry=35):
        g.cyl((0, 0, -0.02), (0, 0, 0.05), 0.032, "Metal", 12)
    p.piece(g, biseau=0.006)


@prop(D, "Bouteille_Gaz", "butane 13 kg")
def _(p):
    g = Geo()
    m = "Butane"
    g.tour([(0.13, 0), (0.135, 0), (0.135, 0.05), (0.125, 0.05), (0.15, 0.08), (0.155, 0.11), (0.155, 0.40), (0.14, 0.46), (0.09, 0.50), (0.03, 0.515)], ["Fer", "Fer", "Fer", m, m, m, m, m, m], 24)
    g.cyl((0, 0, 0.50), (0, 0, 0.56), 0.022, "Cuivre", 10)
    g.cyl((0, 0, 0.56), (0, 0, 0.585), 0.034, "Fond_Bac", 10)
    n = 14
    arc = [(-0.55 * math.pi + 1.5 * math.pi * i / n) for i in range(n + 1)]
    g.loft([[Vector((r_ * math.cos(a), r_ * math.sin(a), z)) for r_, z in ((0.105, 0.485), (0.112, 0.485), (0.118, 0.60), (0.111, 0.60))] for a in arc], m)
    p.piece(g)


@prop(D, "Matelas", "taché, à dresser contre")
def _(p):
    g = Geo()
    g.coussin(1.85, 0.85, 0.17, "Matelas", n=9, carre=0.16)
    s_ = lambda t: math.copysign(abs(t) ** 0.16, t)
    for sg in (-1, 1):                          # passepoil, posé sur le contour du coussin
        g.tube([Vector((s_(math.cos(a)) * 0.977 * 0.925, s_(math.sin(a)) * 0.977 * 0.425, 0.085 + sg * 0.0712)) for a in [2 * math.pi * (i + 0.5) / 36 for i in range(36)]], 0.010, "Volet_Bleu_Passe", 6, boucle=True)
    r = p.rng
    for x, y, k in ((0.3, 0.1, 0.17), (-0.45, -0.12, 0.12), (0.52, -0.2, 0.07)):
        n = 14
        poly = [(x + k * (1 + 0.5 * noise.noise(Vector((math.cos(a) * 1.5, math.sin(a) * 1.5, x)))) * math.cos(a), y + k * 0.8 * (1 + 0.5 * noise.noise(Vector((math.cos(a) * 1.5, math.sin(a) * 1.5, y)))) * math.sin(a)) for a in [2 * math.pi * i / n for i in range(n)]]
        g.add([Vector((u, v, z)) for z in (0.160, 0.1735) for u, v in poly], [tuple(range(n - 1, -1, -1)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)], "Tache_Matelas")
    p.piece(g, angle=50)


@prop(D, "Canape", "deux places, coussin éventré")
def _(p):
    m = "Tissu_Brun"
    g = Geo()
    with g.at((0, 0, 0.07)):
        g.coussin(1.45, 0.75, 0.26, m, n=7, carre=0.18)
    with g.at((0, 0.30, 0.12), rx=-10):
        g.coussin(1.40, 0.22, 0.66, m, n=8, carre=0.32)
    for s in (-1, 1):
        with g.at((s * 0.70, 0, 0.07)):
            g.coussin(0.20, 0.78, 0.50, m, n=7, carre=0.30)
        for y in (-0.30, 0.30):
            g.cyl((s * 0.62, y, 0), (s * 0.62, y, 0.11), 0.022, "Bois_Sombre", 8, r1=0.034)
    p.piece(g, angle=60)
    for i, s in enumerate((-1, 1)):
        c = Geo()
        c.coussin(0.61, 0.56, 0.17, m, n=7, carre=0.34, bosse=0.03, graine=i * 4)
        if s > 0:
            c.boule((-0.08, -0.12, 0.15), 0.10, "Mousse", sub=2, bruit=0.8, ecrase=(1.5, 0.8, 0.35), graine=1)
        p.piece(c, "Coussin", (s * 0.305, -0.08, 0.29), rot=(0, 0, 4 * s), angle=60)


@prop(D, "Machine_A_Laver", "hublot ouvert")
def _(p):
    g = Geo()
    g.box(0, 0, 0.02, 0.60, 0.56, 0.83, "Email")
    g.box(0, 0, 0.85, 0.61, 0.57, 0.025, "Email")
    for sx in (-1, 1):
        for sy in (-1, 1):
            g.cyl((sx * 0.25, sy * 0.23, 0), (sx * 0.25, sy * 0.23, 0.03), 0.025, "Caoutchouc", 8)
    g.box(0, -0.283, 0.725, 0.56, 0.012, 0.10, "Beton_1950")
    g.box(-0.18, -0.291, 0.735, 0.17, 0.010, 0.08, "Email")
    for x in (0.08, 0.20):
        g.cyl((x, -0.285, 0.775), (x, -0.315, 0.775), 0.030, "Metal_Clair", 14)
    with g.at((0, -0.28, 0.42), rx=90):
        g.tour([(0.205, 0), (0.205, 0.022), (0.165, 0.022), (0.150, -0.06), (0.01, -0.062)], ["Metal_Clair", "Metal_Clair", "Caoutchouc", "Fond_Bac"], 28)
    for x, z, w, h in ((-0.22, 0.10, 0.08, 0.16), (0.24, 0.05, 0.10, 0.10)):
        g.box(x, -0.281, z, w, 0.004, h, "Rouille")
    p.piece(g, biseau=0.012)
    h = Geo()
    with h.at((-0.205, -0.01, 0), rx=90):
        h.tour([(0.205, 0), (0.205, 0.025), (0.19, 0.035), (0.15, 0.035), (0.13, 0.0), (0.02, -0.035)], ["Email", "Email", "Metal_Clair", "Vitre", "Vitre"], 28)
    p.piece(h, "Hublot", (0.205, -0.30, 0.42), rot=(0, 0, 118))


@prop(D, "Frigo_Top", "petit frigo, porte entrouverte")
def _(p):
    g = Geo()
    w, d, h, e = 0.52, 0.50, 0.84, 0.035
    g.box(0, d / 2 - e / 2, 0.03, w, e, h, "Email")
    for s in (-1, 1):
        g.box(s * (w / 2 - e / 2), 0, 0.03, e, d, h, "Email")
    for z in (0.03, 0.03 + h - e):
        g.box(0, 0, z, w, d, e, "Email")
    for z in (0.30, 0.54):
        for i in range(6):
            y = -0.19 + 0.075 * i
            g.cyl((-w / 2 + 0.02, y, z), (w / 2 - 0.02, y, z), 0.006, "Metal_Clair", 5)
    g.box(0, 0, 0, w * 0.9, d * 0.9, 0.03, "Fond_Bac")
    p.piece(g, biseau=0.008)
    c = Geo()
    c.box(-w / 2, -0.026, 0, w, 0.05, h, "Email")
    c.box(-w / 2, 0.004, 0.03, w - 0.05, 0.02, h - 0.06, "Beton_1950")
    c.box(-w + 0.05, -0.062, h * 0.55, 0.025, 0.022, 0.24, "Metal_Clair")
    p.piece(c, "Porte", (w / 2, -d / 2 - 0.004, 0.03), rot=(0, 0, 38), biseau=0.010)


@prop(D, "Tele_Cathodique", "écran fendu")
def _(p):
    g = Geo()
    m = "Conteneur_Interieur"
    q = lambda w, h, y, z0=0.02: [Vector((v.x, y, z0 + h / 2 + v.y)) for v in rrect(w, h, 0.03, 0)]
    g.loft([q(0.58, 0.46, -0.20), q(0.58, 0.46, -0.06), q(0.50, 0.40, 0.02, 0.04), q(0.30, 0.26, 0.20, 0.08), q(0.27, 0.22, 0.22, 0.09)], m)
    with g.at((-0.045, -0.205, 0.255)):
        rings = []
        for k, y in ((1.0, 0.006), (0.96, -0.012), (0.70, -0.026), (0.35, -0.033)):
            rings.append([Vector((v.x * k, y, v.y * k)) for v in rrect(0.42, 0.36, 0.05, 0)])
        g.loft(rings, "Ecran")
    for i, z in enumerate((0.40, 0.33)):
        g.cyl((0.225, -0.20, z), (0.225, -0.225, z), 0.020, "Metal", 12)
    for i in range(6):
        g.box(0.225, -0.203, 0.08 + 0.028 * i, 0.07, 0.008, 0.012, "Fond_Bac")
    for s in (-1, 1):
        g.box(s * 0.2, -0.08, 0, 0.05, 0.16, 0.022, "Caoutchouc")
        g.tube([(0, 0.05, 0.42), (s * 0.20, 0.09, 0.86)], [0.006, 0.004], "Metal_Clair", 5)
    y = -0.243                                  # fêlure
    pt = [(-0.06, 0.29), (-0.13, 0.36), (-0.15, 0.40)], [(-0.06, 0.29), (0.03, 0.33), (0.10, 0.31)], [(-0.06, 0.29), (-0.04, 0.20), (0.01, 0.14)], [(-0.06, 0.29), (-0.17, 0.25)]
    for li in pt:
        g.tube([(x, y + 0.10 * ((x + 0.045) ** 2 + (z - 0.255) ** 2) * 6, z) for x, z in li], 0.0035, "Papier", 4)
    p.piece(g)


@prop(D, "Caisse_Biere", "plastique rouge, 24 trous")
def _(p):
    g = Geo()
    w, d, h, e = 0.42, 0.30, 0.27, 0.014
    m = "Barriere_Rouge"
    g.box(0, 0, 0, w, d, e, m)
    for sx in (-1, 1):
        for sy in (-1, 1):
            g.box(sx * (w / 2 - 0.02), sy * (d / 2 - 0.02), e, 0.04, 0.04, h - e, m)
    for z, hh in ((e, 0.12), (h - 0.05, 0.05)):
        for s in (-1, 1):
            g.box(0, s * (d / 2 - e / 2), z, w - 0.06, e, hh, m)
            g.box(s * (w / 2 - e / 2), 0, z, e, d - 0.06, hh, m)
    for i in range(1, 6):
        g.box(-w / 2 + w * i / 6, 0, e, 0.006, d - 0.03, 0.10, m)
    for i in range(1, 4):
        g.box(0, -d / 2 + d * i / 4, e, w - 0.03, 0.006, 0.10, m)
    p.piece(g)
    b = Geo()
    for i, j in ((0, 0), (1, 2), (3, 1), (4, 3), (5, 0), (2, 3)):
        x, y = -w / 2 + w * (i + 0.5) / 6, -d / 2 + d * (j + 0.5) / 4
        b.tour([(0.028, 0.02), (0.030, 0.03), (0.030, 0.15), (0.013, 0.20), (0.013, 0.24), (0.016, 0.243), (0.016, 0.255)], ["Verre_Brun"] * 5 + ["Metal_Clair"], 12, c=(x, y))
    p.piece(b, "Bouteilles")


@prop(D, "Sac_Sable")
def _(p):
    g = Geo()
    g.coussin(0.58, 0.32, 0.15, "Toile", n=8, carre=0.5, bosse=0.03, graine=2)
    for s in (-1, 1):
        g.loft([[Vector((s * 0.27, y, 0.075 + z)) for y, z in ((-0.07, -0.02), (0.07, -0.02), (0.07, 0.02), (-0.07, 0.02))],
                [Vector((s * 0.33, y, 0.07 + z)) for y, z in ((-0.12, -0.008), (0.12, -0.008), (0.12, 0.008), (-0.12, 0.008))]], "Toile")
    p.piece(g, angle=60)


@prop(D, "Parpaing", "seul béton du kit : un raton peut le porter")
def _(p):
    g = Geo()
    w, d, h, e = 0.50, 0.20, 0.20, 0.032
    for s in (-1, 1):
        g.box(0, s * (d / 2 - e / 2), 0, w, e, h, "Beton_Bloc_Sombre")
    for x in (-w / 2 + e / 2, 0, w / 2 - e / 2):
        g.box(x, 0, 0, e, d - 2 * e, h, "Beton_Bloc_Sombre")
    p.piece(g)


@prop(D, "Escabeau", "bois taché de peinture")
def _(p):
    a = Geo()
    m = "Planche"
    H, inc = 1.15, 17
    for s in (-1, 1):
        a.box(s * 0.20, 0, -H, 0.03, 0.065, H, m)
    for i in range(4):
        with a.at((0, -0.02, -H + 0.24 * (i + 1)), rx=-inc):
            a.box(0, 0, 0, 0.38, 0.10, 0.022, m)
    p.piece(a, origine=(0, -0.02, H * math.cos(math.radians(inc)) + 0.012), rot=(-inc, 0, 0))
    b = Geo()
    for s in (-1, 1):
        b.box(s * 0.17, 0, -H, 0.026, 0.045, H, m)
    for z in (0.15, 0.62):
        b.box(0, 0.012, -H + z, 0.36, 0.016, 0.05, m)
    p.piece(b, "Appui", (0, 0.035, 0.0), rot=(2 * inc, 0, 0))
    t = Geo()
    t.box(0, 0.01, 0, 0.46, 0.22, 0.024, m)
    t.box(0.08, -0.02, 0.023, 0.10, 0.09, 0.003, "Panneau_Bleu")
    p.piece(t, "Tablette", (0, 0, 0.0), rot=(inc, 0, 0))


@prop(D, "Porte_Vieille", "porte dégondée, à coucher en rempart")
def _(p):
    g = Geo()
    m, w, h = "Volet_Vert_Passe", 0.72, 1.85
    g.plaque([(-w / 2, 0), (w / 2, 0), (w / 2, h), (-w / 2, h)], -0.016, 0.016, m)
    for a, b in ((0.0, 0.16), (0.80, 0.93), (h - 0.14, h)):
        g.plaque([(-w / 2, a), (w / 2, a), (w / 2, b), (-w / 2, b)], -0.024, 0.024, m)
    for x in (-w / 2 + 0.055, w / 2 - 0.055, 0):
        g.plaque([(x - 0.055, 0.005), (x + 0.055, 0.005), (x + 0.055, h - 0.005), (x - 0.055, h - 0.005)], -0.0235, 0.0235, m)
    for s in (-1, 1):
        g.cyl((w / 2 - 0.06, 0, 0.98), (w / 2 - 0.06, s * 0.06, 0.98), 0.012, "Cuivre", 8)
        g.boule((w / 2 - 0.06, s * 0.075, 0.98), 0.030, "Cuivre", sub=2)
        g.box(w / 2 - 0.06, s * 0.025, 0.88, 0.05, 0.006, 0.16, "Cuivre")
    for z in (0.25, 1.55):
        g.box(-w / 2 - 0.012, 0, z, 0.03, 0.03, 0.10, "Rouille")
    g.plaque([(-0.30, 0.03), (-0.05, 0.02), (-0.10, 0.10), (-0.22, 0.13), (-0.31, 0.09)], -0.0255, -0.022, "Bois_Vieux")   # peinture partie
    p.piece(g)


@prop(D, "Volet_Bois", "persienne décrochée")
def _(p):
    g = Geo()
    m, w, h = "Volet_Bleu_Passe", 0.48, 1.20
    for s in (-1, 1):
        g.box(s * (w / 2 - 0.03), 0, 0, 0.06, 0.036, h, m)
    for z in (0, h / 2 - 0.035, h - 0.07):
        g.box(0, 0, z, w - 0.12, 0.036, 0.07, m)
    r = p.rng
    for z0 in (0.07, h / 2 + 0.035):
        for i in range(9):
            if (z0 > 0.1 and i in (3, 4)) or (z0 < 0.1 and i == 7):
                continue
            with g.at((0, 0, z0 + 0.028 + 0.053 * i), rx=38, ry=r.uniform(-1, 1) if i != 5 else 7):
                g.box(0, 0, -0.004, w - 0.115, 0.045, 0.008, m)
    p.piece(g)


@prop(D, "Brouette")
def _(p):
    g = Geo()
    m = "Bac_Vert"
    n = len(g.v)
    e = 0.012
    g.loft([rrect(0.34, 0.38, 0.05, 0.28, cy=0.0), rrect(0.58, 0.80, 0.08, 0.55, cy=-0.02), rrect(0.62, 0.84, 0.09, 0.555, cy=-0.02), rrect(0.62, 0.84, 0.09, 0.57, cy=-0.02),
            rrect(0.58 - e, 0.80 - e, 0.08, 0.57, cy=-0.02), rrect(0.34 - e, 0.38 - e, 0.05, 0.295)], [m, m, m, m, "Fond_Bac"])
    for s in (-1, 1):
        g.tube(courbe([(s * 0.055, -0.52, 0.17), (s * 0.13, -0.22, 0.262), (s * 0.20, 0.25, 0.30), (s * 0.25, 0.55, 0.50), (s * 0.25, 0.80, 0.55)], 4), 0.017, "Rouille", 8)
        g.cyl((s * 0.25, 0.72, 0.534), (s * 0.25, 0.86, 0.562), 0.024, "Caoutchouc", 8)
        g.tube([(s * 0.18, 0.14, 0.28), (s * 0.23, 0.26, 0.02), (s * 0.21, 0.36, 0.02), (s * 0.215, 0.36, 0.36)], 0.014, "Rouille", 8)
    with g.at((-0.04, -0.52, 0.17), ry=90):
        g.tour([(0.10, 0), (0.15, 0.005), (0.17, 0.025), (0.17, 0.055), (0.15, 0.075), (0.10, 0.08)], "Caoutchouc", 24)
        g.tour([(0.10, -0.004), (0.10, 0.084)], "Metal", 16)
    g.cyl((-0.075, -0.52, 0.17), (0.075, -0.52, 0.17), 0.012, "Metal", 8)
    p.piece(g)


@prop(D, "Valise", "vieille valise sanglée")
def _(p):
    g = Geo()
    m = "Cuir"
    g.loft([[Vector((v.x, y, 0.21 + v.y)) for v in rrect(0.60 * k, 0.42 * k, 0.05, 0)] for y, k in ((-0.09, 0.96), (-0.08, 1), (-0.004, 1), (0.004, 1), (0.08, 1), (0.09, 0.96))], [m, m, "Bois_Sombre", m, m])
    for x in (-0.17, 0.17):
        for s in (-1, 1):
            g.box(x, s * 0.092, 0.0, 0.035, 0.008, 0.422, "Bois_Sombre")
        g.box(x, 0, 0.418, 0.035, 0.19, 0.008, "Bois_Sombre")
        g.box(x, -0.098, 0.30, 0.048, 0.008, 0.042, "Cuivre")
    g.tube(courbe([(-0.08, 0, 0.42), (-0.065, 0, 0.465), (0.065, 0, 0.465), (0.08, 0, 0.42)], 4), 0.013, "Bois_Sombre", 8)
    p.piece(g)


@prop(D, "Radiateur_Fonte")
def _(p):
    g = Geo()
    m = "Encadrement"
    n = 8
    for i in range(n):
        x = -0.28 + 0.08 * i
        g.loft([rrect(0.045, 0.14, 0.02, 0.09, cx=x), rrect(0.062, 0.17, 0.028, 0.13, cx=x), rrect(0.062, 0.17, 0.028, 0.60, cx=x), rrect(0.045, 0.14, 0.02, 0.64, cx=x)], m)
        if i in (0, n - 1):
            for y in (-0.05, 0.05):
                g.cyl((x, y, 0), (x, y, 0.12), 0.013, m, 8, r1=0.024)
    for z in (0.16, 0.57):
        g.cyl((-0.34, 0, z), (0.34, 0, z), 0.028, m, 10)
    g.cyl((0.33, 0, 0.16), (0.40, 0, 0.16), 0.016, "Cuivre", 8)
    g.cyl((0.38, 0, 0.16), (0.38, 0, 0.23), 0.024, "Fond_Bac", 10)
    p.piece(g)


@prop(D, "Baignoire_Bebe", "bassine en plastique")
def _(p):
    g = Geo()
    m = "Tag_Rose"
    g.loft([rrect(0.52, 0.30, 0.12, 0, n=5), rrect(0.68, 0.42, 0.18, 0.22, n=5), rrect(0.76, 0.50, 0.21, 0.225, n=5), rrect(0.76, 0.50, 0.21, 0.24, n=5), rrect(0.66, 0.40, 0.17, 0.24, n=5), rrect(0.50, 0.28, 0.11, 0.018, n=5)], m)
    p.piece(g)


# ---------------------------------------------------------------- Liens : ce qui fait tenir la barricade
def ruban(g, pts, l, mats, pas, normale=(0, -1, 0), e=0.004, vrille=0.0):
    """Bande plate le long d'une courbe, couleurs alternées"""
    pts = [Vector(q) for q in pts]
    run, rings, ms = 0.0, [], []
    for i, q in enumerate(pts):
        t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        n = Vector(normale)
        n = (n - t * n.dot(t)).normalized()
        w = t.cross(n)
        a = vrille * i / (len(pts) - 1)
        w, n = w * math.cos(a) + n * math.sin(a), n * math.cos(a) - w * math.sin(a)
        ring = [q + w * l / 2 + n * e / 2, q - w * l / 2 + n * e / 2, q - w * l / 2 - n * e / 2, q + w * l / 2 - n * e / 2]
        if rings:
            run += (q - pts[i - 1]).length
            ms.append(mats[int(run / pas) % len(mats)])
        rings.append(ring)
    g.loft(rings, ms)


RW = ("Barriere_Rouge", "Barriere_Blanc")
ch = lambda L, s, z, n=30: [(-L / 2 + L * i / n, 0, z - s * 4 * (i / n) * (1 - i / n)) for i in range(n + 1)]


@prop(A, "Rubalise_Tendue", "2 m, à étirer ou plier")
def _(p):
    g = Geo()
    ruban(g, ch(2.0, 0.07, 0.6), 0.075, RW, 0.13, vrille=0.5)
    p.piece(g)


@prop(A, "Rubalise_Pendante", "nœud et bouts qui volent")
def _(p):
    g = Geo()
    ruban(g, courbe([(0, 0, 0.62), (0.05, -0.03, 0.45), (-0.02, -0.02, 0.25), (0.06, 0, 0.08), (0.20, -0.02, 0.01)], 7), 0.075, RW, 0.11, vrille=1.4)
    ruban(g, courbe([(0, 0, 0.62), (-0.10, -0.02, 0.50), (-0.13, 0, 0.36), (-0.22, -0.02, 0.27)], 7), 0.075, RW, 0.11, vrille=-1.2)
    g.boule((0, 0, 0.62), 0.045, "Barriere_Rouge", sub=2, bruit=0.7, ecrase=(1, 0.8, 1))
    p.piece(g)


@prop(A, "Rubalise_Enroulee", "deux tours autour d'un poteau (r = 5 cm)")
def _(p):
    g = Geo()
    n = 44
    ruban_ = [(0.055 * math.cos(a), 0.055 * math.sin(a), 0.05 + 0.02 * a) for a in [2 * math.pi * 2.3 * i / n for i in range(n + 1)]]
    pts = [Vector(q) for q in ruban_]
    rings, ms, run = [], [], 0.0
    for i, q in enumerate(pts):
        o = Vector((q.x, q.y, 0)).normalized()
        ring = [q + UP * 0.037 + o * 0.004, q - UP * 0.037 + o * 0.004, q - UP * 0.037, q + UP * 0.037]
        if rings:
            run += (q - pts[i - 1]).length
            ms.append(RW[int(run / 0.11) % 2])
        rings.append(ring)
    g.loft(rings, ms)
    p.piece(g)


@prop(A, "Rouleau_Rubalise")
def _(p):
    g = Geo()
    n = 24
    prof = [(0.038, 0), (0.085, 0), (0.085, 0.075), (0.038, 0.075)]
    rings = [[Vector((r_ * math.cos(2 * math.pi * k / n), r_ * math.sin(2 * math.pi * k / n), z)) for r_, z in prof] for k in range(n)]
    g.loft(rings, [RW[(k // 3) % 2] for k in range(n)], boucle=True)
    g.tour([(0.034, -0.002), (0.040, -0.002), (0.040, 0.077), (0.034, 0.077)], "Carton", 20, boucle=True)
    ruban(g, courbe([(0.0, -0.087, 0.0375), (0.15, -0.095, 0.0375), (0.30, -0.06, 0.0375), (0.42, -0.10, 0.0375)], 5), 0.075, RW, 0.07, normale=(0, -1, 0))
    p.piece(g)


@prop(A, "Scotch_Gros", "bande grise qui colle deux objets")
def _(p):
    g = Geo()
    ruban(g, courbe([(-0.17, -0.004, 0.10), (0, -0.012, 0.11), (0.17, -0.004, 0.10)], 5), 0.055, ("Scotch_Gris",), 1)
    ruban(g, courbe([(-0.13, -0.010, 0.04), (0.02, -0.018, 0.10), (0.15, -0.010, 0.17)], 5), 0.055, ("Scotch_Gris",), 1)
    p.piece(g)


@prop(A, "Corde", "corde nouée, bouts lâches")
def _(p):
    g = Geo()
    g.tube(ch(1.5, 0.12, 0.5, 24), 0.013, "Toile", 7)
    for x in (-0.75, 0.75):
        g.boule((x, 0, 0.5), 0.036, "Toile", sub=2, bruit=0.8)
        g.tube(courbe([(x, 0, 0.5), (x + 0.03, -0.03, 0.40), (x - 0.02, -0.02, 0.30)], 4), 0.012, "Toile", 7)
    p.piece(g)


@prop(A, "Chaine_Cadenas")
def _(p):
    g = Geo()
    pts = ch(1.0, 0.10, 0.4, 22)
    for i in range(22):
        a, b = Vector(pts[i]), Vector(pts[i + 1])
        d = (b - a).normalized()
        with g.at((a + b) / 2, ry=-math.degrees(math.atan2(d.z, d.x))):
            with g.at(rx=90 * (i % 2) + 20):
                g.tube([(0.034 * math.cos(t), 0.017 * math.sin(t), 0) for t in [2 * math.pi * k / 10 for k in range(10)]], 0.0065, "Metal", 5, boucle=True)
    with g.at((0, 0, 0.215)):
        g.box(0, 0, 0, 0.07, 0.03, 0.055, "Cuivre")
        g.tube(courbe([(-0.022, 0, 0.05), (-0.022, 0, 0.085), (0, 0, 0.105), (0.022, 0, 0.085), (0.022, 0, 0.05)], 3), 0.007, "Metal_Clair", 6)
    p.piece(g)


@prop(A, "Bache_Bleue", "à jeter par-dessus un tas")
def _(p):
    n, w, d = 18, 1.5, 1.1
    haut = lambda x, y: 0.34 * math.exp(-((x / 0.42) ** 4 + (y / 0.30) ** 4)) + 0.05 * (1 + noise.noise(Vector((x * 5, y * 5, 1)))) + 0.05 * math.sin(9 * math.atan2(y, x + 1e-6)) * min(1, (x * x + y * y) * 2)
    g = Geo()
    m = n + 1
    P = lambda i, j: (-w / 2 + w * i / n, -d / 2 + d * j / n)
    v = [Vector((*P(i, j), max(0.012, haut(*P(i, j))) + dz)) for dz in (0.0, -0.008) for i in range(m) for j in range(m)]
    f = [(i * m + j, (i + 1) * m + j, (i + 1) * m + j + 1, i * m + j + 1) for i in range(n) for j in range(n)]
    k = m * m
    f += [tuple(k + a for a in reversed(q)) for q in f]
    bord = [i * m for i in range(m)] + [n * m + j for j in range(1, m)] + [i * m + n for i in range(n - 1, -1, -1)] + [j for j in range(n - 1, 0, -1)]
    f += [(a, k + a, k + b, b) for a, b in zip(bord, bord[1:] + bord[:1])]
    g.add(v, f, "Bache_Bleue")
    p.piece(g, angle=70)

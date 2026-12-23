"""Kit de barricade : poubelles, sacs, cartons, palettes"""
import math

from kit_outils import Geo, Vector, courbe, noise, prop, rrect, UP

B, C, L_ = "Poubelles", "Cartons", "Palettes"


def bac(p, w, d, h, corps, couv, ouvert=0, roue=0.10):
    """Bac roulant : cuve creuse, couvercle séparé (pivot sur la charnière), roues et poignée derrière (+Y)"""
    g = Geo()
    k, e = 0.80, 0.018
    dy = d * 0.05                               # l'avant est plus incliné que l'arrière
    zb = roue * 0.55
    g.loft([rrect(w * k, d * k, 0.05, zb, cy=dy), rrect(w * 0.93, d * 0.94, 0.05, h * 0.80, cy=dy * 0.2), rrect(w, d, 0.05, h * 0.83),
            rrect(w, d, 0.05, h * 0.90), rrect(w * 1.06, d * 1.05, 0.05, h * 0.90), rrect(w * 1.06, d * 1.05, 0.05, h * 0.935),
            rrect(w - 2 * e, d - 2 * e, 0.045, h * 0.935), rrect(w * k - 2 * e, d * k - 2 * e, 0.04, zb + 0.05, cy=dy)],
           [corps] * 6 + ["Fond_Bac"])
    for s in (-1, 1):                           # nervures avant, roues, montants arrière
        yf = lambda z: -d * k / 2 + dy + (-d * 0.47 + dy * 0.2 + d * k / 2 - dy) * (z - zb) / (h * 0.80 - zb)      # face avant, inclinée
        g.loft([rrect(0.03, 0.022, 0.004, z, cx=s * w * 0.22, cy=yf(z) - 0.004, n=2) for z in (h * 0.28, h * 0.70)], corps)
        g.cyl((s * w * 0.40, d * 0.44, roue), (s * (w * 0.40 + 0.055), d * 0.44, roue), roue, "Caoutchouc", 16)
        g.cyl((s * (w * 0.40 + 0.045), d * 0.44, roue), (s * (w * 0.40 + 0.062), d * 0.44, roue), roue * 0.45, "Metal", 10)
        g.box(s * w * 0.33, d * 0.50 + 0.02, h * 0.80, 0.05, 0.07, 0.09, corps)
    g.cyl((-w * 0.42, d * 0.44, roue), (w * 0.42, d * 0.44, roue), 0.014, "Metal", 8)
    g.cyl((-w * 0.36, d * 0.56, h * 0.88), (w * 0.36, d * 0.56, h * 0.88), 0.017, corps, 8)
    p.piece(g, biseau=0.004, segs=1)
    c = Geo()                                   # couvercle, dans le repère de sa charnière (arrière haut)
    D = d * 1.08
    c.loft([rrect(w * 1.09, D, 0.05, 0, cy=-D / 2), rrect(w * 1.09, D, 0.05, 0.03, cy=-D / 2), rrect(w * 0.98, D * 0.90, 0.05, 0.055, cy=-D / 2),
            rrect(w * 0.80, D * 0.70, 0.05, 0.075, cy=-D / 2)], couv)
    c.box(0, -D - 0.012, 0.0, w * 0.5, 0.05, 0.026, couv)
    for s in (-1, 1):
        c.cyl((s * w * 0.33 - 0.04, 0.02, 0.012), (s * w * 0.33 + 0.04, 0.02, 0.012), 0.02, couv, 10)
    p.piece(c, "Couvercle", (0, d * 0.525, h * 0.94), rot=(-ouvert, 0, 0))


prop(B, "Bac_120L")(lambda p: bac(p, 0.46, 0.50, 0.92, "Bac_Vert", "Bac_Vert"))
prop(B, "Bac_240L_Ouvert")(lambda p: bac(p, 0.57, 0.68, 1.06, "Bac_Vert", "Couvercle_Jaune", ouvert=235))
prop(B, "Bac_Bas_80L", "petit bac gris, passe sous la ligne des 50 cm couché")(lambda p: bac(p, 0.42, 0.42, 0.68, "Bac_Gris", "Bac_Gris", ouvert=20, roue=0.08))


@prop(B, "Conteneur_660L", "gros bac à 4 roues, deux couvercles")
def _(p):
    g = Geo()
    w, d, h, e = 1.32, 0.76, 1.08, 0.022
    g.loft([rrect(w * 0.86, d * 0.72, 0.07, 0.17), rrect(w * 0.97, d * 0.93, 0.07, h * 0.80), rrect(w, d, 0.07, h * 0.82), rrect(w, d, 0.07, h * 0.90),
            rrect(w * 1.04, d * 1.06, 0.07, h * 0.90), rrect(w * 1.04, d * 1.06, 0.07, h * 0.94), rrect(w - 2 * e, d - 2 * e, 0.06, h * 0.94),
            rrect(w * 0.86 - 2 * e, d * 0.72 - 2 * e, 0.05, 0.22)], ["Bac_Vert"] * 6 + ["Fond_Bac"])
    for x in (-0.42, -0.14, 0.14, 0.42):
        for s in (-1, 1):
            yf = lambda z: s * (d * 0.36 + d * 0.105 * (z - 0.17) / (h * 0.80 - 0.17) + 0.006)
            g.loft([rrect(0.05, 0.026, 0.005, z, cx=x, cy=yf(z), n=2) for z in (0.32, 0.80)], "Bac_Vert")
    for sx in (-1, 1):
        g.tube([(sx * w * 0.50, -0.16, h * 0.80), (sx * w * 0.555, -0.16, h * 0.80), (sx * w * 0.555, 0.16, h * 0.80), (sx * w * 0.50, 0.16, h * 0.80)], 0.018, "Metal", 8)
        for sy in (-1, 1):
            x, y = sx * w * 0.36, sy * d * 0.27
            g.box(x, y, 0.13, 0.10, 0.10, 0.05, "Metal")
            g.cyl((x - 0.028, y, 0.085), (x + 0.028, y, 0.085), 0.085, "Caoutchouc", 16)
            for s in (-1, 1):
                g.box(x + s * 0.042, y, 0.07, 0.010, 0.07, 0.08, "Metal")
    p.piece(g, biseau=0.005, segs=1)
    for i, (x, a) in enumerate(((-w * 0.262, 100), (w * 0.262, 0))):
        c = Geo()
        D, W2 = d * 1.10, w * 0.515
        n = 7
        rings = []
        for x_ in (-W2 / 2, W2 / 2):
            arc = [(-D * k / n, 0.02 + 0.13 * math.sin(math.pi * k / n)) for k in range(n + 1)]
            rings.append([Vector((x_, y, z)) for y, z in arc] + [Vector((x_, y * 0.985 - 0.005, z - 0.022)) for y, z in reversed(arc)])
        c.loft(rings, "Bac_Vert" if i else "Bac_Gris")
        c.box(0, -D - 0.015, 0.0, 0.2, 0.05, 0.022, "Bac_Vert" if i else "Bac_Gris")
        p.piece(c, "Couvercle", (x, d * 0.53, h * 0.94), rot=(-a, 0, 0))


@prop(B, "Poubelle_Metal", "vieille poubelle en tôle, couvercle à poignée")
def _(p):
    g = Geo()
    prof = [(0.185, 0), (0.185, 0.03), (0.175, 0.04)]
    for i in range(1, 10):
        prof.append((0.18 + 0.05 * i / 10 + (0.007 if i % 2 else -0.004), 0.04 + 0.52 * i / 10))
    prof += [(0.245, 0.58), (0.250, 0.61), (0.232, 0.61), (0.165, 0.055)]
    g.tour(prof, ["Zinc_Vieux"] * (len(prof) - 2) + ["Fond_Bac"], 24)
    for s in (-1, 1):
        with g.at((s * 0.235, 0, 0.46), rz=0 if s > 0 else 180):
            g.tube(courbe([(0, -0.07, 0), (0.05, -0.06, -0.01), (0.05, 0.06, -0.01), (0, 0.07, 0)], 4), 0.011, "Zinc_Vieux", 6)
    p.piece(g)
    c = Geo()
    c.tour([(0.268, -0.02), (0.268, 0.015), (0.24, 0.03), (0.15, 0.062), (0.05, 0.075)], "Zinc_Vieux", 24)
    c.tube(courbe([(-0.07, 0, 0.06), (-0.055, 0, 0.115), (0.055, 0, 0.115), (0.07, 0, 0.06)], 4), 0.012, "Zinc_Vieux", 6)
    p.piece(c, "Couvercle", (0.05, -0.02, 0.622), rot=(0, 9, 0))


@prop(B, "Corbeille_Vigipirate", "anneau sur poteau et sac transparent")
def _(p):
    g = Geo()
    g.cyl((0, 0.24, 0), (0, 0.24, 1.0), 0.028, "Bac_Vert", 12)
    g.box(0, 0.24, 0, 0.2, 0.2, 0.012, "Bac_Vert")
    g.tour([(0.225, 0.86), (0.225, 0.90), (0.205, 0.90), (0.205, 0.86)], "Bac_Vert", 24, boucle=True)
    g.box(0, 0.232, 0.86, 0.05, 0.05, 0.04, "Bac_Vert")
    p.piece(g)
    s = Geo()
    prof = [(0.05, 0.27), (0.14, 0.28), (0.19, 0.36), (0.20, 0.55), (0.21, 0.77), (0.243, 0.76), (0.243, 0.80), (0.234, 0.912), (0.198, 0.912), (0.190, 0.80), (0.180, 0.50), (0.12, 0.32)]
    s.tour(prof, "Sac_Transparent", 24)
    s.map(lambda q: q + Vector((q.x, q.y, 0)) * 0.13 * noise.noise(q * 7) * (1 if q.z < 0.85 else 0.2))
    for i in range(9):
        r = p.rng
        s.boule((r.uniform(-0.09, 0.09), r.uniform(-0.09, 0.09), 0.42 + 0.055 * i), r.uniform(0.06, 0.085), r.choice(("Carton", "Papier", "Barriere_Rouge", "Bac_Vert")), sub=1, bruit=0.6, graine=i)
    p.piece(s, "Sac")


@prop(B, "Poubelle_Pedale", "poubelle de cuisine jetée")
def _(p):
    g = Geo()
    g.tour([(0.15, 0), (0.155, 0.03), (0.148, 0.035), (0.148, 0.42), (0.156, 0.43), (0.156, 0.45), (0.138, 0.45), (0.13, 0.05)],
           ["Caoutchouc", "Email", "Email", "Caoutchouc", "Caoutchouc", "Fond_Bac", "Fond_Bac"], 24)
    g.box(0, -0.18, 0.012, 0.09, 0.09, 0.014, "Caoutchouc")
    g.box(0, 0.165, 0.405, 0.10, 0.035, 0.065, "Caoutchouc")     # charnière
    p.piece(g)
    c = Geo()
    c.tour([(0.157, 0), (0.157, 0.02), (0.13, 0.045), (0.07, 0.062), (0.02, 0.066)], "Email", 24, c=(0, -0.155))
    p.piece(c, "Couvercle", (0, 0.155, 0.452), rot=(-55, 0, 0))


def sac(g, r, h, mat, graine, noue=True, c=(0, 0, 0), penche=0.0):
    """Sac poubelle : ventre mou posé par terre, plis qui se resserrent au col, nœud"""
    seg, zs = 28, [0, 0.02, 0.10, 0.25, 0.42, 0.58, 0.72, 0.82, 0.89, 0.93]
    rs = [0.62, 0.80, 0.95, 1.0, 0.97, 0.84, 0.60, 0.36, 0.17, 0.10]
    if noue:
        zs += [0.96, 1.02, 1.08]
        rs += [0.08, 0.17, 0.24]
    rings = []
    for z, k in zip(zs, rs):
        t = min(z, 1)
        ring = []
        for i in range(seg):
            a = 2 * math.pi * i / seg
            pli = 0.22 * t ** 2 * math.cos(a * 7 + graine) + 0.10 * t * math.cos(a * 11 + graine * 2)
            q = Vector((math.cos(a), math.sin(a), 0))
            bo = 0.30 * noise.noise(Vector((q.x * 1.6 + graine, q.y * 1.6, z * 2.4))) + 0.12 * noise.noise(Vector((q.x * 4 + graine, q.y * 4, z * 6)))
            rr = r * k * (1 + pli + bo)
            ring.append(Vector(c) + Vector((q.x * rr + penche * t * t * r, q.y * rr, z * h * (1 + 0.10 * (bo if z > 0.05 else 0)))))
        rings.append(ring)
    g.loft(rings, mat)
    if noue:
        z = 0.945 * h
        g.tour([(r * 0.10, z - 0.012), (r * 0.15, z), (r * 0.10, z + 0.012)], mat, 12, c=(c[0] + penche * 0.89 * r, c[1]))


def un_sac(r, h, mat, gr, **k):
    def f(p):
        g = Geo()
        sac(g, r, h, mat, gr, **k)
        p.piece(g, angle=60)
    return f


prop(B, "Sac_Noir_Gros")(un_sac(0.30, 0.58, "Sac_Poubelle", 1.0))
prop(B, "Sac_Noir_Affaisse")(un_sac(0.36, 0.40, "Sac_Poubelle", 4.0, penche=0.5))
prop(B, "Sac_Bleu")(un_sac(0.25, 0.50, "Sac_Bleu", 7.0))


@prop(B, "Sac_Eventre", "sac déchiré, contenu qui sort")
def _(p):
    r = p.rng
    g = Geo()
    sac(g, 0.30, 0.42, "Sac_Poubelle", 9.0, noue=False, penche=-0.35)
    g.tour([(0.13, 0.17), (0.15, 0.20), (0.09, 0.235)], "Fond_Bac", 9, c=(0.20, -0.10))
    p.piece(g, angle=60)
    d = Geo()
    for i in range(14):                         # ça s'étale en éventail depuis la déchirure
        a, dist = -0.35 + 1.1 * math.sin(i * 2.4), 0.10 + 0.024 * i
        x, y = 0.19 + dist * math.cos(a), -0.08 + dist * math.sin(a)
        k = i % 4
        with d.at((x, y, 0.035), rz=r.uniform(0, 360)):
            if k == 0:
                d.boule((0, 0, 0.01), 0.045, "Papier", sub=2, bruit=0.8, graine=i)
            elif k == 1:
                d.cyl((-0.06, 0, 0), (0.06, 0, 0), 0.032, r.choice(("Metal_Clair", "Barriere_Rouge")), 12)
            elif k == 2:
                d.tube([(-0.11, 0, 0), (0.03, 0, 0), (0.07, 0, 0), (0.13, 0, 0)], [0.035, 0.035, 0.013, 0.013], "Bac_Vert", 12)
            else:
                d.box(0, 0, -0.03, 0.13, 0.09, 0.05, "Carton")
    p.piece(d, "Contenu")


# ---------------------------------------------------------------- Cartons
def boite(p, w, d, h, rabats=(0, 0, 0, 0), ferme=False, mat="Carton", marque=True, deforme=None):
    """Carton creux ; rabats = angle d'ouverture (0 = fermé, 90 = vertical, 200 = pendant) avant, arrière, gauche, droite"""
    e = 0.009
    g = Geo()
    g.loft([rrect(w, d, 0.002, 0, n=2), rrect(w, d, 0.002, h * 0.5, n=2), rrect(w, d, 0.002, h, n=2), rrect(w - 2 * e, d - 2 * e, 0.002, h, n=2),
            rrect(w - 2 * e, d - 2 * e, 0.002, e, n=2)], ["Carton", "Carton", "Carton", "Carton_Interieur"])
    if marque:
        for i, x in enumerate((-0.05, 0.02)):   # flèches « haut »
            with g.at((w * 0.30 + x * min(1, w / 0.5), -d / 2 - 0.002, h * 0.55), s=min(1, w / 0.5)):
                g.plaque([(-0.008, 0), (0.008, 0), (0.008, 0.06), (0.024, 0.06), (0, 0.095), (-0.024, 0.06), (-0.008, 0.06)], -0.002, 0.003, "Bois_Sombre")
    if ferme:
        g.box(0, 0, h + 2 * e, 0.06, d + 0.006, 0.003, "Scotch_Carton")
        for s in (-1, 1):
            g.box(0, s * (d / 2 + 0.0015), h * 0.72, 0.06, 0.003, h * 0.28 + 2 * e + 0.003, "Scotch_Carton")
    if deforme:
        g.map(deforme)
    p.piece(g)
    cotes = (("Rabat_Av", (0, -d / 2, h), 0, w, d / 2), ("Rabat_Ar", (0, d / 2, h), 180, w, d / 2),
             ("Rabat_G", (-w / 2, 0, h), -90, d, w / 2), ("Rabat_D", (w / 2, 0, h), 90, d, w / 2))
    for i, ((nom, o, rz, long, prof), a) in enumerate(zip(cotes, rabats)):
        if a is None:
            continue
        r = Geo()
        dz = e if i < 2 else 0                  # les rabats avant / arrière passent par-dessus
        # deux moitiés qui se rejoignent au milieu ; pivot sur l'arête du carton
        poly = [(-long / 2 + 0.004, 0), (long / 2 - 0.004, 0), (long / 2 - 0.012, prof), (-long / 2 + 0.012, prof)]
        r.add([Vector((x, y, z)) for z in (dz, dz + e) for x, y in poly], [(3, 2, 1, 0), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], "Carton")
        ob = p.piece(r, nom, o)
        ob.rotation_euler = (math.radians(a), 0, math.radians(rz))
        if deforme:
            ob.location = deforme(Vector(o))


prop(C, "Carton_Ferme", "scotché")(lambda p: boite(p, 0.50, 0.38, 0.34, ferme=True))
prop(C, "Carton_Petit")(lambda p: boite(p, 0.30, 0.24, 0.20, ferme=True))
prop(C, "Carton_Ouvert")(lambda p: boite(p, 0.52, 0.40, 0.36, (205, 125, 165, 75)))
prop(C, "Carton_Long", "emballage de télé")(lambda p: boite(p, 1.05, 0.20, 0.62, ferme=True))


def _mou(q):
    t = q.z / 0.36
    return Vector((q.x * (1 + 0.10 * math.sin(math.pi * t)) + 0.13 * t * t, q.y * (1 + 0.16 * math.sin(math.pi * t)), q.z * (0.62 - 0.35 * q.x + 0.12 * q.y)))


prop(C, "Carton_Ecrase", "s'est affaissé, pris la pluie")(lambda p: boite(p, 0.52, 0.40, 0.36, (28, 215, None, 60), deforme=_mou))


@prop(C, "Carton_Aplati", "déplié, à poser contre ou à plat")
def _(p):
    g = Geo()
    x = 0.0
    for i, w in enumerate((0.40, 0.52, 0.40, 0.52)):
        for z0, z1 in ((0, 0.19), (0.198, 0.56), (0.568, 0.76)):
            if (i, z0) == (2, 0.568):
                continue
            m = 0.006
            g.box(x + w / 2 - 0.92, (z0 + z1) / 2 - 0.38, 0.0 + 0.006 * (i % 2), w - m, z1 - z0, 0.010, "Carton")
        x += w
    g.box(0, 0, 0.004, 1.82, 0.35, 0.007, "Carton_Interieur")
    p.piece(g)


@prop(C, "Carton_Bazar", "carton de déménagement plein de bricoles")
def _(p):
    boite(p, 0.56, 0.42, 0.36, (215, 150, 200, 215))
    r = p.rng
    d = Geo()
    d.boule((0.02, 0.02, 0.24), 0.21, "Basket_Rouge", sub=2, bruit=0.7, ecrase=(1.05, 0.78, 0.55), graine=3)
    d.boule((-0.13, -0.05, 0.30), 0.12, "Panneau_Bleu", sub=2, bruit=0.8, ecrase=(1, 0.8, 0.7), graine=5)
    with d.at((0.14, 0.06, 0.28), ry=22, rx=-12):
        d.tube([(0, 0, 0), (0, 0, 0.20), (0, 0, 0.26), (0, 0, 0.33)], [0.04, 0.04, 0.015, 0.015], "Bac_Vert", 12)
    with d.at((-0.10, 0.10, 0.24), ry=-18, rz=20):
        d.box(0, 0, 0, 0.16, 0.05, 0.24, "Panneau_Rouge")
        d.box(0, 0, 0.012, 0.166, 0.040, 0.216, "Papier")
    with d.at((0.15, -0.10, 0.30), ry=35):      # lampe de chevet
        d.cyl((0, 0, -0.08), (0, 0, 0.10), 0.014, "Metal", 8)
        d.tour([(0.10, 0.08), (0.055, 0.20)], "Couvercle_Jaune", 16)
    p.piece(d, "Contenu", angle=50)


# ---------------------------------------------------------------- Palettes et planches
def planche(g, L, w, e, mat, r=None, casse=0.0):
    """Planche le long de x, posée à z = 0 dans le repère courant ; casse = part manquante au bout +x (cassure en dents)"""
    x1 = L / 2 - L * casse
    if not casse:
        g.box(0, 0, 0, L, w, e, mat)
        return
    n = 5
    bout = [(x1 + (r.uniform(-0.05, 0.05)), -w / 2 + w * i / n) for i in range(n + 1)]
    poly = [(-L / 2, -w / 2)] + bout + [(-L / 2, w / 2)]
    m = len(poly)
    g.add([Vector((x, y, z)) for z in (0, e) for x, y in poly],
          [tuple(range(m - 1, -1, -1)), tuple(range(m, 2 * m))] + [(i, (i + 1) % m, m + (i + 1) % m, m + i) for i in range(m)], mat)


def palette(p, L=1.2, D=0.8, bois=("Palette", "Palette", "Palette_Grise"), dessus=5, des="Palette", casses={}, manque=(), clous=True):
    """Palette type Europe : longueur en x. casses = {n° de planche du dessus: part cassée}"""
    r = p.rng
    g = Geo()
    e, h = 0.022, 0.078
    ys = (-D / 2 + 0.05, 0, D / 2 - 0.05)
    for y in ys:                                # semelles, dés, traverses
        with g.at((0, y, 0)):
            planche(g, L, 0.10, e, r.choice(bois))
        for x in (-L / 2 + 0.0725, 0, L / 2 - 0.0725):
            g.box(x, y, e, 0.145, 0.10, h, des)
    for x in (-L / 2 + 0.0725, 0, L / 2 - 0.0725):
        g.box(x, 0, e + h, 0.145, D, e, r.choice(bois))
    z = 2 * e + h
    for i in range(dessus):
        if i in manque:
            continue
        w = 0.145 if i % 2 == 0 else 0.10
        y = -D / 2 + 0.0725 + (D - 0.145) * i / (dessus - 1)
        with g.at((0, y, z), rz=r.uniform(-0.8, 0.8)):
            planche(g, L, w, e, r.choice(bois), r, casses.get(i, 0))
            if clous:
                for x in (-L / 2 + 0.07, 0) + (() if casses.get(i) else (L / 2 - 0.07,)):
                    for s in (-1, 1):
                        g.cyl((x, s * w * 0.25, e - 0.002), (x, s * w * 0.25, e + 0.003), 0.007, "Rouille", 6)
    p.piece(g)


prop(L_, "Palette_Europe")(lambda p: palette(p))
prop(L_, "Palette_Cassee", "planches cassées et manquantes")(lambda p: palette(p, bois=("Palette_Grise", "Palette_Grise", "Palette"), des="Palette_Grise", casses={0: 0.35, 3: 0.55}, manque=(2,)))
prop(L_, "Palette_Bleue")(lambda p: palette(p, bois=("Palette_Bleue",), des="Palette_Bleue"))
prop(L_, "Demi_Palette")(lambda p: palette(p, L=0.8, D=0.6))


@prop(L_, "Palette_Perdue", "palette légère à chevrons")
def _(p):
    r = p.rng
    g = Geo()
    for y in (-0.42, 0, 0.42):
        g.box(0, y, 0.016, 1.0, 0.045, 0.085, "Palette")
    for i, x in enumerate((-0.44, -0.15, 0.15, 0.44)):
        g.box(x, 0, 0, 0.09, 0.92, 0.016, r.choice(("Palette", "Palette_Grise")))
    for i in range(7):
        with g.at((-0.455 + 0.91 * i / 6, 0, 0.101), rz=r.uniform(-1.5, 1.5)):
            g.box(0, 0, 0, 0.085, 0.95, 0.016, r.choice(("Palette", "Palette", "Palette_Grise")))
    p.piece(g)


@prop(L_, "Planches_Vrac", "tas de planches et chevrons")
def _(p):
    r = p.rng
    for i in range(8):
        g = Geo()
        L = r.uniform(0.9, 1.7)
        planche(g, L, r.uniform(0.09, 0.17), 0.026, r.choice(("Planche", "Bois_Vieux", "Palette_Grise", "Palette")), r, 0.12 if i % 3 == 0 else 0)
        p.piece(g, "Planche", (r.uniform(-0.12, 0.12), r.uniform(-0.17, 0.17), 0.027 * i), rot=(0, 0, r.uniform(-14, 14)))


@prop(L_, "Cagette", "cageot de marché")
def _(p):
    r = p.rng
    g = Geo()
    w, d, h = 0.56, 0.36, 0.20
    for sx in (-1, 1):
        for sy in (-1, 1):
            g.box(sx * (w / 2 - 0.015), sy * (d / 2 - 0.015), 0, 0.03, 0.03, h + 0.05, "Planche")
    for z in (0.03, 0.12):
        for s in (-1, 1):
            g.box(0, s * (d / 2 + 0.004), z, w, 0.008, 0.07, r.choice(("Palette", "Planche")))
            g.box(s * (w / 2 + 0.004), 0, z, 0.008, d, 0.07, r.choice(("Palette", "Planche")))
    for i in range(6):
        g.box(-w / 2 + 0.045 + (w - 0.09) * i / 5, 0, 0.016, 0.07, d - 0.01, 0.008, "Palette")
    p.piece(g)

"""Kit de barricade : barrières transportables et plots de chantier"""
import math

from kit_outils import Geo, Vector, courbe, noise, prop, rrect, UP

B, P = "Barrieres", "Plots"
R, W = "Barriere_Rouge", "Barriere_Blanc"


# ---------------------------------------------------------------- Barrières
def vauban(p, L=1.9, H=1.05, manque=(), plie=0.0, tordu=()):
    g = Geo()
    c = 0.10
    x = L / 2
    cadre = [(-x, 0.2), (-x, H - c), (-x + c * 0.3, H - c * 0.3), (-x + c, H), (-0.06, H), (0, H), (0.06, H), (x - c, H), (x - c * 0.3, H - c * 0.3), (x, H - c), (x, 0.2)]
    if not plie:
        cadre = [q for q in cadre if abs(q[0]) > 0.07]
    g.tube([(a, 0, b) for a, b in cadre], 0.021, "Echafaudage", 8)
    g.tube([(a, 0, 0.2) for a in ((-x, -0.06, 0, 0.06, x) if plie else (-x, x))], 0.021, "Echafaudage", 8)
    n = 13
    for i in range(1, n):
        if i in manque:
            continue
        a = -x + L * i / n
        if i in tordu:
            g.tube(courbe([(a, 0, 0.2), (a + 0.05, -0.09, 0.55), (a - 0.02, 0, H)], 3), 0.011, "Echafaudage", 6)
        else:
            g.cyl((a, 0, 0.2), (a, 0, H), 0.011, "Echafaudage", 6)
    if plie:
        g.map(lambda q: (q.x if q.x < 0 else q.x * math.cos(plie), q.y + max(0, q.x) * math.sin(plie), q.z - 0.10 * max(0, q.x) * q.z))
    for s in (-1, 1):                           # pieds
        a = s * (x - 0.28)
        co, si = (math.cos(plie), math.sin(plie)) if s > 0 else (1, 0)
        with g.at((a * co, a * si if s > 0 else 0, 0), rz=math.degrees(plie) if s > 0 else 0):
            g.tube([(0, -0.27, 0.02), (0, -0.24, 0.05), (0, -0.05, 0.2), (0, 0.05, 0.2), (0, 0.24, 0.05), (0, 0.27, 0.02)], 0.019, "Echafaudage", 8)
    if not plie:                                # crochets d'assemblage
        for z in (0.45, 0.8):
            g.tube([(x, 0, z), (x + 0.06, 0, z), (x + 0.06, 0, z - 0.07)], 0.010, "Echafaudage", 6)
            g.tube([(-x, -0.02, z), (-x - 0.045, -0.02, z), (-x - 0.045, 0.02, z), (-x, 0.02, z)], 0.009, "Echafaudage", 6)
    p.piece(g)


prop(B, "Vauban", "barrière de police en tube")(lambda p: vauban(p))
prop(B, "Vauban_Courte")(lambda p: vauban(p, L=1.25, H=0.95))
prop(B, "Vauban_Pliee", "percutée : pliée, barreaux manquants")(lambda p: vauban(p, manque=(4, 9), plie=0.55, tordu=(5, 6, 8)))


@prop(B, "Barriere_Travaux_Plastique", "barrière légère à lisses rouge et blanc")
def _(p):
    g = Geo()
    for x in (-0.47, 0.47):
        g.box(x, 0, 0.10, 0.07, 0.05, 0.85, W)
    for i, z in enumerate((0.72, 0.47, 0.22)):
        poly = [(-0.5, z), (0.5, z), (0.5, z + 0.19), (-0.5, z + 0.19)]
        g.plaque(poly, -0.022, 0.022, W)
        for a, b in ((-0.030, -0.021), (0.021, 0.030)):
            g.rayures(poly, a, b, R, pas=0.25, angle=0 if i != 1 else 35, dec=0.06 if i == 2 else 0)
    p.piece(g, biseau=0.006)
    for x in (-0.47, 0.47):
        f = Geo()
        f.box(0, 0, 0, 0.13, 0.62, 0.07, "Caoutchouc", haut=(0.8, 0.86))
        f.box(0, 0, 0.07, 0.10, 0.12, 0.06, "Caoutchouc", haut=(0.9, 0.9))
        p.piece(f, "Pied", (x, 0, 0), biseau=0.01)


def separateur(p, mat, clair):
    """Séparateur plastique creux (vide, un raton le pousse) : pied large, taille cintrée, trous de fourche"""
    g = Geo()
    L = 1.0
    prof = [(0.23, 0.0), (0.23, 0.10), (0.20, 0.16), (0.12, 0.42), (0.105, 0.74), (0.09, 0.78)]
    poly = [(-y, z) for y, z in prof] + [(y, z) for y, z in reversed(prof)]
    xs = [-0.5, -0.47, -0.30, -0.26, -0.06, -0.02, 0.02, 0.06, 0.26, 0.30, 0.47, 0.5]
    creux = [0.94, 1, 1, 0.80, 0.80, 1, 1, 0.80, 0.80, 1, 1, 0.94]
    rings = []
    for x, k in zip(xs, creux):                 # nervures en creux sur les flancs
        rings.append([Vector((x * L, y * (k if 0.12 < z < 0.7 or k > 0.9 else 1), z)) for y, z in poly])
    g.loft(rings, mat)
    for s in (-1, 1):
        g.tour([(0.045, 0.775), (0.045, 0.80), (0.038, 0.81)], clair, 12, c=(s * 0.28, 0))
    for y in (-0.231, 0.231):
        for x in (-0.25, 0.25):
            g.box(x, y, 0.02, 0.20, 0.012, 0.075, "Fond_Bac")
    g.box(0.515, 0, 0.18, 0.04, 0.05, 0.42, mat)     # tenon d'emboîtement
    p.piece(g, biseau=0.008)


prop(B, "Separateur_Plastique_Rouge", "baliseur à remplir d'eau, vide")(lambda p: separateur(p, R, W))
prop(B, "Separateur_Plastique_Blanc")(lambda p: separateur(p, W, R))


@prop(B, "Treteau_Raye", "chevalet en bois, planche rayée")
def _(p):
    g = Geo()
    for x in (-0.62, 0.62):
        for s in (-1, 1):
            with g.at((x, s * 0.03, 0.80), rx=s * 20):
                g.box(0, 0, -0.85, 0.075, 0.032, 0.90, "Planche")
        g.box(x, 0, 0.24, 0.03, 0.42, 0.07, "Bois_Vieux")
    p.piece(g, biseau=0.004)
    for z, s, d in ((0.62, -1, 0), (0.33, -1, 0.1)):
        h = Geo()
        poly = [(-0.8, -0.09), (0.8, -0.09), (0.8, 0.09), (-0.8, 0.09)]
        h.plaque(poly, -0.014, 0.014, W)
        h.rayures(poly, -0.020, -0.013, R, pas=0.30, angle=40, dec=d)
        h.rayures(poly, 0.013, 0.020, R, pas=0.30, angle=40, dec=d)
        p.piece(h, "Planche", (0, -0.17 if z > 0.5 else -0.265, z), rot=(-20, 0, 0))


@prop(B, "Barriere_Regard", "protège une plaque d'égout ouverte : 3 volets sur charnières")
def _(p):
    def volet():
        g = Geo()
        w, h = 0.95, 0.92
        g.tube([(0, 0, 0), (0, 0, h), (w, 0, h), (w, 0, 0)], 0.018, "Panneau_Jaune", 8)
        g.cyl((0, 0, 0.32), (w, 0, 0.32), 0.014, "Panneau_Jaune", 8)
        poly = [(0.04, 0.60), (w - 0.04, 0.60), (w - 0.04, 0.84), (0.04, 0.84)]
        g.plaque(poly, -0.008, 0.008, W)
        g.rayures(poly, -0.014, -0.007, R, pas=0.24, angle=45)
        g.rayures(poly, 0.007, 0.014, R, pas=0.24, angle=45)
        for z in (0.2, 0.75):
            g.cyl((0, 0, z), (0, 0, z + 0.07), 0.026, "Metal", 8)
        return g
    p.piece(volet(), origine=(-0.475, -0.3, 0))
    p.piece(volet(), "Volet_G", (0, 0, 0), rot=(0, 0, 112))
    p.piece(volet(), "Volet_D", (0.95, 0, 0), rot=(0, 0, 68))


@prop(B, "Barriere_Extensible", "accordéon de lattes entre deux poteaux")
def _(p):
    g = Geo()
    L, n = 1.7, 6
    for s in (-1, 1):
        g.box(s * L / 2, 0, 0.03, 0.06, 0.06, 0.95, R)
        g.box(s * L / 2, 0, 0.0, 0.10, 0.52, 0.045, R)
        for y in (-0.23, 0.23):
            g.box(s * L / 2, y, 0.0, 0.11, 0.05, 0.05, "Caoutchouc")
    pas = L / n
    for i in range(-1, n + 1):
        for s, y in ((1, -0.014), (-1, 0.014)):
            x0, x1, z0, z1 = i * pas, (i + 2) * pas, 0.16, 0.90
            a, b = max(0.0, -x0 / (x1 - x0)), min(1.0, (L - x0) / (x1 - x0))
            if b - a < 0.2:
                continue
            q = lambda t: Vector((-L / 2 + x0 + (x1 - x0) * t, y, z0 + (z1 - z0) * (t if s > 0 else 1 - t)))
            u, v = q(a), q(b)
            d = (v - u).normalized()
            t = Vector((-d.z, 0, d.x)) * 0.021
            g.plaque([((k).x, (k).z) for k in (u - t, v - t, v + t, u + t)], y - 0.007, y + 0.007, W if i % 2 else R)
            m = (u + v) / 2
            g.cyl((m.x, -0.026, m.z), (m.x, 0.026, m.z), 0.013, "Metal", 8)
    p.piece(g)


@prop(B, "Grille_Chantier", "panneau grillagé sur plots en plastique")
def _(p):
    g = Geo()
    L, H, z0 = 1.8, 1.15, 0.12
    g.tube([(-L / 2, 0, 0.02), (-L / 2, 0, H), (L / 2, 0, H), (L / 2, 0, 0.02)], 0.022, "Echafaudage", 8)
    g.cyl((-L / 2, 0, z0), (L / 2, 0, z0), 0.018, "Echafaudage", 8)
    for i in range(1, 15):
        x = -L / 2 + L * i / 15
        g.cyl((x, 0, z0), (x, 0, H), 0.006, "Echafaudage", 5)
    for i in range(1, 6):
        z = z0 + (H - z0) * i / 6
        g.cyl((-L / 2, 0.008, z), (L / 2, 0.008, z), 0.006, "Echafaudage", 5)
    p.piece(g)
    for s in (-1, 1):
        f = Geo()
        f.loft([rrect(0.24, 0.60, 0.05, 0), rrect(0.24, 0.60, 0.05, 0.06), rrect(0.17, 0.50, 0.04, 0.13)], "Cone_Orange")
        for y in (-0.16, 0, 0.16):
            f.tour([(0.036, 0.12), (0.036, 0.137)], "Fond_Bac", 10, c=(0, y))
        p.piece(f, "Plot", (s * L / 2, 0, 0))


@prop(B, "Palissade_Planches", "planches de récup' clouées")
def _(p):
    r = p.rng
    g = Geo()
    x = -0.75
    while x < 0.68:
        w, h = r.uniform(0.11, 0.19), r.uniform(0.72, 1.12)
        with g.at((x + w / 2, r.uniform(-0.01, 0.01), r.uniform(0, 0.05)), ry=r.uniform(-3, 3)):
            bout = [(w / 2, h - r.uniform(0, 0.05)), (r.uniform(-0.02, 0.03), h + r.uniform(-0.04, 0.05)), (-w / 2, h - r.uniform(0, 0.08))]
            m = r.choice(("Planche", "Planche", "Bois_Vieux", "Palette_Grise", "Volet_Bleu_Passe"))
            g.plaque([(-w / 2, 0), (w / 2, 0)] + bout, -0.013, 0.013, m)
            for z in (0.24, 0.62):
                g.cyl((0, -0.018, z), (0, 0, z), 0.009, "Rouille", 6)
        x += w + r.uniform(0.006, 0.035)
    for z, a in ((0.22, 1), (0.60, -2)):
        with g.at((0, 0.031, z), ry=a):
            g.box(0, 0, 0, 1.52, 0.036, 0.08, "Bois_Vieux")
    for sx in (-0.5, 0.45):                     # jambes de force
        with g.at((sx, 0.05, 0.62), rx=33):
            g.box(0, 0.03, -0.73, 0.06, 0.035, 0.74, "Palette")
    p.piece(g, biseau=0.003, segs=1)


@prop(B, "Ganivelle", "clôture de lattes de châtaignier et fil de fer")
def _(p):
    r = p.rng
    g = Geo()
    n = 17
    for i in range(n):
        x = -0.8 + 1.6 * i / (n - 1)
        if i == 11:
            continue
        h = r.uniform(0.80, 0.98)
        with g.at((x, 0.02 * math.sin(i * 0.8), 0), ry=r.uniform(-4, 4), rz=r.uniform(-20, 20)):
            g.loft([rrect(0.045, 0.024, 0.008, 0, n=2), rrect(0.045, 0.024, 0.008, h - 0.07, n=2), rrect(0.008, 0.008, 0.002, h, n=2)],
                   r.choice(("Bois_Vieux", "Palette_Grise", "Planche")))
    for z in (0.22, 0.70):
        for k in (0, math.pi):
            g.tube([(-0.83 + 1.66 * i / 34, 0.02 * math.sin(i * 0.4) + 0.021 * math.sin(i * math.pi / 2 + k), z) for i in range(35)], 0.005, "Fer", 4)
    p.piece(g)


# ---------------------------------------------------------------- Plots
def cone(g, h, bandes=2, base=None, trou=True):
    base = base or h * 0.62
    e = h * 0.055
    g.loft([rrect(base, base, base * 0.12, 0), rrect(base, base, base * 0.12, e * 0.6), rrect(base * 0.92, base * 0.92, base * 0.1, e)], "Caoutchouc")
    r0, r1 = base * 0.36, h * 0.045
    R_ = lambda z: r0 + (r1 - r0) * (z - e) / (h - e)
    zs = [(e, None), (e + h * 0.03, "Cone_Orange")]
    marques = {1: ((0.45, 0.68),), 2: ((0.34, 0.52), (0.64, 0.80))}[bandes]
    for a, b in marques:
        zs += [(h * a, "Cone_Orange"), (h * b, W)]
    zs.append((h, "Cone_Orange"))
    prof, mats = [(r0 * 1.12, e)], []
    for z, m in zs[1:]:
        prof.append((R_(z), z))
        mats.append(m)
    prof += [(r1 * 0.55, h), (r1 * 0.55, h - 0.05 * h)] if trou else [(r1 * 0.6, h + 0.004)]
    mats += ["Cone_Orange", "Fond_Bac"] if trou else ["Cone_Orange"]
    g.tour(prof, mats, 20)


def un_cone(h, bandes, fn=None):
    def f(p):
        g = Geo()
        cone(g, h, bandes)
        if fn:
            g.map(fn)
        p.piece(g)
    return f


prop(P, "Cone_30")(un_cone(0.32, 1))
prop(P, "Cone_50")(un_cone(0.52, 2))
prop(P, "Cone_75")(un_cone(0.76, 2))


def _ecrase(q):
    k = max(0.0, q.z - 0.10)
    a = min(1.9, k * 4.4)                       # la pointe s'enroule sur le côté
    r_ = 0.227
    f = 1 - 0.35 * min(1, k * 4)
    if k <= 0:
        return (q.x, q.y, q.z * 0.8)
    return (r_ * (1 - math.cos(a)) + q.x * math.cos(a) * 1.05, q.y * 1.15, 0.08 + r_ * math.sin(a) * 0.82 - q.x * math.sin(a) * f)


def _ecrase_boite(p):
    g = Geo()
    # plus d'anneaux pour que le pli soit propre
    base = 0.32
    g.loft([rrect(base, base, 0.04, 0), rrect(base, base, 0.04, 0.02), rrect(base * 0.92, base * 0.92, 0.035, 0.03)], "Caoutchouc")
    n = len(g.v)
    prof, mats = [], []
    for i in range(19):
        z = 0.03 + 0.50 * i / 18
        prof.append((0.118 * (1 - z / 0.60) + 0.012, z))
        if i:
            t = (i - 0.5) / 18
            mats.append(W if 0.30 < t < 0.50 or 0.64 < t < 0.80 else "Cone_Orange")
    g.tour(prof, mats, 18)
    g.map(_ecrase, n)
    p.piece(g)


prop(P, "Cone_Ecrase", "roulé dessus, pointe pliée")(_ecrase_boite)


@prop(P, "Cone_Lampe", "cône avec feu clignotant")
def _(p):
    g = Geo()
    cone(g, 0.60, 2)
    p.piece(g)
    f = Geo()
    f.box(0, 0, 0, 0.13, 0.075, 0.12, "Panneau_Jaune")
    f.cyl((0, -0.045, 0.17), (0, 0.045, 0.17), 0.085, "Fond_Bac", 18)
    for s in (-1, 1):
        f.cyl((0, s * 0.04, 0.17), (0, s * 0.062, 0.17), 0.072, "Sodium", 18, r1=0.052)
    p.piece(f, "Lampe", (0, 0, 0.595), biseau=0.006)


@prop(P, "Balise_K5c", "balise plate à chevrons sur socle")
def _(p):
    g = Geo()
    g.loft([rrect(0.42, 0.30, 0.05, 0), rrect(0.42, 0.30, 0.05, 0.05), rrect(0.30, 0.18, 0.04, 0.09)], "Caoutchouc")
    p.piece(g)
    b = Geo()
    poly = [(-0.12, 0), (0.12, 0), (0.12, 0.80), (0.09, 0.85), (-0.09, 0.85), (-0.12, 0.80)]
    b.plaque(poly, -0.018, 0.018, W)
    haut = [(-0.105, 0.12), (0.105, 0.12), (0.105, 0.80), (-0.105, 0.80)]
    b.rayures(haut, -0.025, -0.017, R, pas=0.22, angle=50)
    b.rayures(haut, 0.017, 0.025, R, pas=0.22, angle=50)
    p.piece(b, "Panneau", (0, 0, 0.08), rot=(0, 0, 0), biseau=0.004)


@prop(P, "Balisette_J11", "balise cylindrique blanche à bandes")
def _(p):
    g = Geo()
    prof = [(0.13, 0), (0.13, 0.025), (0.085, 0.045), (0.085, 0.30), (0.089, 0.305), (0.089, 0.42), (0.085, 0.425), (0.085, 0.50),
            (0.089, 0.505), (0.089, 0.62), (0.085, 0.625), (0.085, 0.70), (0.07, 0.735), (0.03, 0.75)]
    v = "Bac_Vert"
    g.tour(prof, [v, v, v, v, W, v, v, v, W, v, v, v, v], 20)
    p.piece(g)


@prop(P, "Potelet_Chaine", "poteau rouge et blanc, bout de chaîne")
def _(p):
    g = Geo()
    g.tour([(0.16, 0), (0.16, 0.04), (0.13, 0.065), (0.026, 0.075)], "Caoutchouc", 20)
    g.tour([(0.024, 0.07 + 0.13 * i) for i in range(7)], [R if i % 2 == 0 else W for i in range(6)], 12)
    z = 0.07 + 0.13 * 6
    g.tour([(0.024, z), (0.042, z + 0.01), (0.042, z + 0.045), (0.015, z + 0.065)], R, 12)
    p.piece(g)
    c = Geo()
    for i in range(8):                          # maillons ovales alternés
        with c.at((0.012 * i, 0, -0.052 * i), rz=90 * (i % 2), ry=-13):
            c.tube([(0.017 * math.cos(t), 0, 0.034 * math.sin(t)) for t in [2 * math.pi * k / 10 for k in range(10)]], 0.006, R if i % 2 else W, 5, boucle=True)
    p.piece(c, "Chaine", (0.05, 0, z + 0.0))

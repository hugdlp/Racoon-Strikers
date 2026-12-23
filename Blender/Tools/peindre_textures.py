"""
Peint les textures d'une map : aplats à 2 ou 3 valeurs et traits d'encre (Bible DA), couleurs délavées.

  python Blender/Tools/peindre_textures.py [--seulement Crepi,Sol]
  python Blender/Tools/peindre_textures.py --variante 2v2,1v1v1,1v1v1v1      (sols des autres modes, d'après sol_<mode>.json)

- T_<Matiere>.png : matières qui se répètent. Presque blanches : la teinte vient de la couleur du matériau (multipliée), donc
  la même texture sert au crépi crème, ocre ou rose.
- Sol_*.png : le sol de la rue peint d'un seul tenant, d'après sol.json écrit par build_impasse.py (rapiéçages, plaques).
- D_<Saleté>.png : décalques transparents ; les coulures larges sont extraites de la photo docs/DA/ref/mur_coulures.jpg.
Python du système (numpy, Pillow), pas celui de Blender. Une texture repeinte à la main : ajouter son nom dans A_LA_MAIN.
"""
import argparse
import json
import math
import os
import random
from concurrent.futures import ProcessPoolExecutor

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageOps

RACINE = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
MAP = "Impasse"
SORTIE = os.path.join(RACINE, "Assets", "3D", "fbx", "Maps", MAP, "Textures")
REF = os.path.join(RACINE, "docs", "DA", "ref")
SOL_JSON = os.path.join(RACINE, "Blender", "Maps", MAP, "sol.json")
CALME = 0.22               # force des taches du goudron sur le terrain (1 = autant que dans la rue) : le palet doit se lire d'abord
A_LA_MAIN = set()          # noms de fichiers sans extension que ce script ne doit plus réécrire
N = 1024


# ---------------------------------------------------------------------------------------------- outils de peinture
def graine(nom):
    return np.random.default_rng(int.from_bytes(nom.encode()[:12].ljust(12, b"x"), "little") % 2**63)


def bruit(rng, h, w, ch, cw, boucle=True):
    """Bruit doux dans [0, 1], ch x cw cases ; boucle : raccord bord à bord"""
    g = rng.random((ch, cw), dtype=np.float32)
    m = 3
    g = np.pad(g, m, mode="wrap" if boucle else "reflect")
    im = Image.fromarray(g).resize((round(w * (cw + 2 * m) / cw), round(h * (ch + 2 * m) / ch)), Image.BICUBIC)
    a = np.asarray(im)
    y, x = round(h * m / ch), round(w * m / cw)
    return a[y:y + h, x:x + w]


def fbm(rng, h, w, ch, cw, n=4, boucle=True):
    if h * w > 3e6 and max(ch, cw) * 2 ** n < min(h, w) / 2:      # grandes images : calculé en petit puis agrandi, le seuil reste net
        a = fbm(rng, h // 4 + 1, w // 4 + 1, ch, cw, n, boucle)
        return np.clip(np.asarray(Image.fromarray(a).resize((w, h), Image.BICUBIC)), 0, 1)
    s, amp, tot = 0, 1.0, 0.0
    for k in range(n):
        s = s + amp * bruit(rng, h, w, min(h, ch * 2 ** k), min(w, cw * 2 ** k), boucle)
        tot += amp
        amp *= 0.5
    s = s / tot
    lo, hi = np.percentile(s[::7, ::7], (1, 99))
    return np.clip((s - lo) / (hi - lo), 0, 1)


def net(a, seuil, doux=0.012):
    """Bord net mais lissé sur un ou deux pixels : une tache peinte, pas un dégradé"""
    return np.clip((a - seuil) / doux + 0.5, 0, 1)


def pose(img, masque, couleur, force=1.0):
    m = (masque * force)[..., None]
    img *= 1 - m
    img += m * np.asarray(couleur, np.float32)


def feuille(h, w, c=(1, 1, 1)):
    return np.ones((h, w, 3), np.float32) * np.asarray(c, np.float32)


class Encre:
    """Traits dessinés deux fois plus grand puis réduits ; boucle : répétés aux bords"""

    def __init__(self, h, w, boucle=True, k=2):
        self.h, self.w, self.k, self.boucle = h, w, k, boucle
        self.im = Image.new("L", (w * k, h * k), 0)
        self.d = ImageDraw.Draw(self.im)

    def decalages(self, pts, r):
        if not self.boucle:
            return [(0, 0)]
        xs, ys = [p[0] for p in pts], [p[1] for p in pts]
        dx = [0] + ([self.w] if min(xs) - r < 0 else []) + ([-self.w] if max(xs) + r > self.w else [])
        dy = [0] + ([self.h] if min(ys) - r < 0 else []) + ([-self.h] if max(ys) + r > self.h else [])
        return [(a, b) for a in dx for b in dy]

    def trait(self, pts, l0, l1=None, v=255):
        """Trait de pinceau : épaisseur l0 au départ, l1 au bout, un peu irrégulière"""
        l1 = l0 if l1 is None else l1
        n = len(pts)
        for ox, oy in self.decalages(pts, max(l0, l1)):
            for i in range(n - 1):
                (xa, ya), (xb, yb) = pts[i], pts[i + 1]
                ra, rb = ((l0 + (l1 - l0) * j / max(1, n - 1)) / 2 for j in (i, i + 1))
                L = math.hypot(xb - xa, yb - ya) or 1
                nx, ny = -(yb - ya) / L, (xb - xa) / L
                q = [(xa + nx * ra, ya + ny * ra), (xb + nx * rb, yb + ny * rb), (xb - nx * rb, yb - ny * rb), (xa - nx * ra, ya - ny * ra)]
                self.d.polygon([((x + ox) * self.k, (y + oy) * self.k) for x, y in q], fill=v)
                if rb * self.k > 1:
                    c = ((xb + ox) * self.k, (yb + oy) * self.k)
                    self.d.ellipse([c[0] - rb * self.k, c[1] - rb * self.k, c[0] + rb * self.k, c[1] + rb * self.k], fill=v)

    def poly(self, pts, v=255):
        for ox, oy in self.decalages(pts, 2):
            self.d.polygon([((x + ox) * self.k, (y + oy) * self.k) for x, y in pts], fill=v)

    def point(self, x, y, r, v=255, plat=1.0):
        for ox, oy in self.decalages([(x, y)], r):
            cx, cy = (x + ox) * self.k, (y + oy) * self.k
            self.d.ellipse([cx - r * self.k, cy - r * self.k * plat, cx + r * self.k, cy + r * self.k * plat], fill=v)

    def fin(self):
        return np.asarray(self.im.resize((self.w, self.h), Image.BOX), np.float32) / 255


def zigzag(rnd, x, y, ang, L, pas, devie=0.45):
    pts = [(x, y)]
    fait = 0
    while fait < L:
        s = pas * rnd.uniform(0.5, 1.4)
        a = ang + rnd.uniform(-devie, devie)
        x, y = x + math.cos(a) * s, y + math.sin(a) * s
        pts.append((x, y))
        fait += s
    return pts


def fissure(rnd, e, x, y, ang, L, l0, pas=9, branches=0.09):
    """Fissure : trait qui s'amincit, avec des branches plus fines"""
    pts = zigzag(rnd, x, y, ang, L, pas)
    e.trait(pts, l0, l0 * 0.25)
    for i, p in enumerate(pts[2:-2]):
        if rnd.random() < branches and L > pas * 5:
            fissure(rnd, e, *p, ang + rnd.choice((-1, 1)) * rnd.uniform(0.5, 1.2), L * rnd.uniform(0.15, 0.4) * (1 - i / len(pts)) + pas * 2, l0 * 0.6, pas, 0.04)
    return pts


def flou(a, rayon):
    im = Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(rayon))
    return np.asarray(im, np.float32) / 255


def eclats(rng, h, w, cases, seuil, boucle=True):
    a = fbm(rng, h, w, cases, cases, 4, boucle)
    return net(a, seuil), net(a, seuil - 0.03) - net(a, seuil)     # l'éclat, et son liseré


# ------------------------------------------------------------------------------------------------ matières
def crepi():
    """Enduit : taches larges de deux valeurs, coups de taloche, griffures (mur_enduit_trous). 4 m"""
    rng, rnd = graine("crepi"), random.Random("crepi")
    i = feuille(N, N)
    a, b = fbm(rng, N, N, 3, 3, 5), fbm(rng, N, N, 5, 4, 5)
    pose(i, net(a, 0.62), (0.90, 0.885, 0.86))
    pose(i, net(b, 0.76), (0.945, 0.92, 0.875))
    pose(i, net(fbm(rng, N, N, 4, 4, 5), 0.86), (0.835, 0.82, 0.795))
    c = Encre(N, N)
    for _ in range(150):                                   # coups de taloche, en arcs
        x, y, r, a0 = rnd.uniform(0, N), rnd.uniform(0, N), rnd.uniform(25, 90), rnd.uniform(0, 6.3)
        c.trait([(x + r * math.cos(a0 + t / 7), y + r * 0.6 * math.sin(a0 + t / 7)) for t in range(8)], rnd.uniform(2, 6), 1)
    pose(i, c.fin(), (0.90, 0.88, 0.85), 0.42)
    g = Encre(N, N)
    for _ in range(26):
        x, y = rnd.uniform(0, N), rnd.uniform(0, N)
        g.trait(zigzag(rnd, x, y, rnd.uniform(-0.5, 0.5) + rnd.choice((0, 1.4)), rnd.uniform(10, 45), 8, 0.25), 1.6, 0.6)
    for _ in range(70):
        g.point(rnd.uniform(0, N), rnd.uniform(0, N), rnd.uniform(0.8, 2.4))
    fissure(rnd, g, 180, 60, 1.25, 330, 2.6)
    fissure(rnd, g, 700, 620, 0.5, 210, 2.2)
    pose(i, g.fin(), (0.40, 0.37, 0.34), 0.75)
    return i


def beton():
    """Béton, mortier, ciment : plus gris et plus piqué que le crépi. 3 m"""
    rng, rnd = graine("beton"), random.Random("beton")
    i = feuille(N, N)
    pose(i, net(fbm(rng, N, N, 4, 4, 5), 0.58), (0.905, 0.905, 0.895))
    pose(i, net(fbm(rng, N, N, 3, 6, 5), 0.80), (0.82, 0.815, 0.80))
    g = Encre(N, N)
    for _ in range(330):
        g.point(rnd.uniform(0, N), rnd.uniform(0, N), rnd.uniform(0.7, 2.8))
    for _ in range(3):
        fissure(rnd, g, rnd.uniform(0, N), rnd.uniform(0, N), rnd.uniform(0, 6.3), rnd.uniform(150, 330), 2.6)
    pose(i, g.fin(), (0.45, 0.44, 0.42), 0.7)
    return i


def pierre():
    """Pierre calcaire : facettes, éclats, hachures d'encre dans les creux. 1.5 m"""
    rng, rnd = graine("pierre"), random.Random("pierre")
    i = feuille(N, N)
    pose(i, net(fbm(rng, N, N, 6, 6, 4), 0.55), (0.90, 0.88, 0.85))
    pose(i, net(fbm(rng, N, N, 8, 8, 4), 0.80), (0.79, 0.77, 0.73))
    g = Encre(N, N)
    for _ in range(34):                                    # petits paquets de hachures
        x, y, a = rnd.uniform(0, N), rnd.uniform(0, N), rnd.uniform(0.6, 1.0)
        for k in range(rnd.randint(3, 6)):
            L = rnd.uniform(14, 34)
            g.trait([(x + k * 9, y + k * 2), (x + k * 9 + L * math.cos(a), y + k * 2 + L * math.sin(a))], 2.4, 0.6)
    for _ in range(120):
        g.point(rnd.uniform(0, N), rnd.uniform(0, N), rnd.uniform(1, 4), plat=0.7)
    pose(i, g.fin(), (0.42, 0.39, 0.35), 0.6)
    return i


def tuile():
    """Tuile canal (x = longueur) : traînées de pluie, lichen gris-vert et ocre, bout sali. 1 m"""
    rng, rnd = graine("tuile"), random.Random("tuile")
    i = feuille(N, N)
    pose(i, net(fbm(rng, N, N, 14, 3, 4), 0.55), (0.87, 0.85, 0.84))
    pose(i, net(fbm(rng, N, N, 20, 3, 4), 0.80), (0.72, 0.70, 0.70))
    m, l = eclats(rng, N, N, 9, 0.83)
    pose(i, m, (0.86, 0.90, 0.78))
    pose(i, l, (0.55, 0.52, 0.48), 0.6)
    g = Encre(N, N)
    for _ in range(90):
        x, y = rnd.uniform(0, N), rnd.uniform(0, N)
        g.trait(zigzag(rnd, x, y, rnd.uniform(-0.12, 0.12), rnd.uniform(20, 120), 16, 0.12), 2.4, 0.6)
    for _ in range(160):
        g.point(rnd.uniform(0, N), rnd.uniform(0, N), rnd.uniform(1, 3.4))
    pose(i, g.fin(), (0.42, 0.36, 0.33), 0.55)
    return i


def _veines(rng, rnd, i, n, force, coul):
    """Veines du bois : lignes qui ondulent dans le sens x et contournent quelques noeuds"""
    y = np.arange(N, dtype=np.float32)[:, None] / N
    x = np.arange(N, dtype=np.float32)[None, :] / N
    d = 0.05 * (bruit(rng, N, N, 5, 3) - 0.5) + 0.012 * (bruit(rng, N, N, 18, 6) - 0.5)
    e = Encre(N, N)
    for _ in range(6):
        cx, cy, r = rnd.random(), rnd.random(), rnd.uniform(0.012, 0.022)
        dx = (x - cx + 0.5) % 1 - 0.5
        dy = (y - cy + 0.5) % 1 - 0.5
        d = d + dy * 1.6 * np.exp(-(dx * dx / 0.006 + dy * dy / (r * r * 5)))
        e.point(cx * N, cy * N, r * N * 0.55, plat=0.6)
    f = (y + d) * n
    ligne = np.abs(f - np.round(f))
    ep = 0.05 + 0.10 * bruit(rng, N, N, n, 5)
    m = np.clip((ep - ligne) / 0.05, 0, 1) * net(bruit(rng, N, N, n * 2, 7), 0.42, 0.1)
    pose(i, m, coul, force)
    pose(i, e.fin(), (0.42, 0.34, 0.28), 0.85)


def bois():
    """Bois brut (x = fil du bois). 2 m x 2 m"""
    rng, rnd = graine("bois"), random.Random("bois")
    i = feuille(N, N)
    pose(i, net(fbm(rng, N, N, 22, 2, 3), 0.55), (0.90, 0.88, 0.86))
    pose(i, net(fbm(rng, N, N, 30, 3, 3), 0.82), (0.77, 0.75, 0.73))
    _veines(rng, rnd, i, 44, 0.55, (0.50, 0.43, 0.37))
    g = Encre(N, N)
    for _ in range(14):                                    # gerces
        g.trait(zigzag(rnd, rnd.uniform(0, N), rnd.uniform(0, N), 0, rnd.uniform(60, 220), 22, 0.05), 3.4, 0.6)
    pose(i, g.fin(), (0.28, 0.23, 0.20), 0.8)
    return i


def bois_peint():
    """Volets et portes : peinture passée qui s'écaille, le bois gris dessous. 2 m"""
    rng, rnd = graine("bois peint"), random.Random("bois peint")
    i = feuille(N, N)
    pose(i, net(fbm(rng, N, N, 16, 3, 4), 0.62), (0.92, 0.92, 0.91))
    a = fbm(rng, N, N, 22, 7, 4)
    pose(i, net(a, 0.80) - net(a, 0.835), (0.50, 0.48, 0.45), 0.8)
    pose(i, net(a, 0.835), (0.80, 0.74, 0.66))
    _veines(rng, rnd, i, 30, 0.16, (0.55, 0.52, 0.48))
    return i


def metal_peint():
    """Tôle et fer peints : grands aplats, rayures, éclats de rouille cernés. 2 m"""
    rng, rnd = graine("metal"), random.Random("metal")
    i = feuille(N, N)
    pose(i, net(fbm(rng, N, N, 3, 4, 4), 0.64), (0.92, 0.92, 0.91))
    a = fbm(rng, N, N, 12, 12, 4)
    pose(i, net(a, 0.875) - net(a, 0.905), (0.45, 0.36, 0.30), 0.9)
    pose(i, net(a, 0.905), (0.74, 0.52, 0.38))
    g = Encre(N, N)
    for _ in range(40):
        g.trait(zigzag(rnd, rnd.uniform(0, N), rnd.uniform(0, N), rnd.uniform(-0.35, 0.35), rnd.uniform(20, 130), 30, 0.08), 1.8, 0.5)
    pose(i, g.fin(), (0.55, 0.53, 0.51), 0.6)
    return i


def zinc():
    """Zinc, galva, inox : reflets en bandes et voile blanc. 1 m"""
    rng, rnd = graine("zinc"), random.Random("zinc")
    i = feuille(N, N, (0.93, 0.93, 0.93))
    pose(i, net(fbm(rng, N, N, 10, 2, 4), 0.62), (1, 1, 1))
    pose(i, net(fbm(rng, N, N, 12, 3, 4), 0.80), (0.79, 0.785, 0.775))
    a = fbm(rng, N, N, 9, 9, 4)
    pose(i, net(a, 0.93), (0.76, 0.60, 0.48))
    g = Encre(N, N)
    for _ in range(40):
        g.trait(zigzag(rnd, rnd.uniform(0, N), rnd.uniform(0, N), 0, rnd.uniform(30, 150), 30, 0.06), 1.8, 0.5)
    pose(i, g.fin(), (0.55, 0.55, 0.55), 0.5)
    return i


def rouille():
    """Fer rouillé : trois bruns en plaques. 1 m"""
    rng = graine("rouille")
    i = feuille(N, N)
    pose(i, net(fbm(rng, N, N, 7, 7, 5), 0.50), (0.80, 0.74, 0.70))
    pose(i, net(fbm(rng, N, N, 9, 9, 5), 0.74), (1.0, 0.82, 0.66))
    pose(i, net(fbm(rng, N, N, 12, 12, 4), 0.86), (0.52, 0.46, 0.43))
    return i


def plastique():
    """Plastique passé au soleil : voile clair, frottements. 1 m"""
    rng, rnd = graine("plastique"), random.Random("plastique")
    i = feuille(N, N, (0.94, 0.94, 0.94))
    pose(i, net(fbm(rng, N, N, 3, 3, 4), 0.60), (1, 1, 1))
    pose(i, net(fbm(rng, N, N, 4, 5, 4), 0.86), (0.84, 0.83, 0.80))
    g = Encre(N, N)
    for _ in range(46):
        a = rnd.uniform(-0.5, 0.5)
        g.trait(zigzag(rnd, rnd.uniform(0, N), rnd.uniform(0, N), a, rnd.uniform(15, 110), 26, 0.06), 2.6, 0.5)
    pose(i, g.fin(), (0.62, 0.60, 0.57), 0.55)
    return i


def carton():
    """Carton : cannelures à peine visibles, plis, auréoles d'humidité. 1 m"""
    rng, rnd = graine("carton"), random.Random("carton")
    i = feuille(N, N)
    y = np.arange(N, dtype=np.float32)[:, None]
    pose(i, np.broadcast_to(net(np.sin(y / N * 2 * math.pi * 64), 0.72, 0.4), (N, N)), (0.93, 0.92, 0.90), 0.55)
    a = fbm(rng, N, N, 3, 3, 4)
    pose(i, net(fbm(rng, N, N, 3, 3, 4), 0.66), (0.93, 0.915, 0.89))
    pose(i, net(a, 0.87), (0.88, 0.85, 0.81))
    pose(i, net(a, 0.87) - net(a, 0.885), (0.70, 0.64, 0.58), 0.8)     # bord de l'auréole
    g = Encre(N, N)
    for _ in range(18):
        g.trait(zigzag(rnd, rnd.uniform(0, N), rnd.uniform(0, N), rnd.uniform(0, 6.3), rnd.uniform(40, 200), 34, 0.18), 2.6, 0.7)
    pose(i, g.fin(), (0.55, 0.48, 0.41), 0.6)
    return i


def tissu():
    """Tissu, toile, cuir : trame hachurée, taches, plis. 1 m"""
    rng, rnd = graine("tissu"), random.Random("tissu")
    i = feuille(N, N)
    yy, xx = np.mgrid[0:N, 0:N].astype(np.float32) / N * 2 * math.pi
    pose(i, net(np.sin((xx + yy) * 60), 0.8, 0.5), (0.88, 0.87, 0.86), 0.45)
    pose(i, net(fbm(rng, N, N, 4, 4, 4), 0.62), (0.90, 0.885, 0.865))
    a = fbm(rng, N, N, 5, 5, 4)
    pose(i, net(a, 0.86), (0.76, 0.72, 0.66))
    g = Encre(N, N)
    for _ in range(22):
        g.trait(zigzag(rnd, rnd.uniform(0, N), rnd.uniform(0, N), rnd.uniform(0, 6.3), rnd.uniform(40, 140), 18, 0.2), 4, 0.6)
    pose(i, g.fin(), (0.58, 0.55, 0.52), 0.6)
    return i


def film():
    """Sac poubelle, bâche, caoutchouc : sombre avec des plis clairs (la couleur du matériau est éclaircie d'autant). 1 m"""
    rng, rnd = graine("film"), random.Random("film")
    i = feuille(N, N, (0.44, 0.44, 0.45))
    pose(i, net(fbm(rng, N, N, 5, 5, 4), 0.55), (0.36, 0.36, 0.37))
    pose(i, net(fbm(rng, N, N, 7, 5, 4), 0.80), (0.55, 0.55, 0.57))
    g = Encre(N, N)
    for _ in range(46):
        g.trait(zigzag(rnd, rnd.uniform(0, N), rnd.uniform(0, N), rnd.uniform(0.9, 2.2), rnd.uniform(40, 190), 24, 0.22), 7, 0.6)
    pose(i, g.fin(), (0.72, 0.73, 0.77), 0.8)
    return i


def vitre():
    """Vitre sale : sombre, reflets obliques, poussière. 2 m (couleur éclaircie d'autant)"""
    rng, rnd = graine("vitre"), random.Random("vitre")
    i = feuille(N, N, (0.34, 0.36, 0.38))
    g = Encre(N, N)
    for x in (120, 330, 390, 800):
        l = rnd.uniform(16, 70)
        g.poly([(x, 0), (x + l, 0), (x + l + N * 0.5, N), (x + N * 0.5, N)])
    pose(i, g.fin(), (0.52, 0.56, 0.58), 0.8)
    pose(i, net(fbm(rng, N, N, 4, 4, 5), 0.68), (0.62, 0.61, 0.57), 0.45)
    return i


def _goudron(rng, rnd, h, w, ppm, boucle):
    """Goudron nu, en valeurs autour de 1 : usure en plaques, gravillons, piqûres"""
    m = max(1, round(w / ppm / 2.6)), max(1, round(h / ppm / 2.6))
    i = feuille(h, w)
    pose(i, net(fbm(rng, h, w, m[1], m[0], 5, boucle), 0.55), (0.945, 0.94, 0.935))
    pose(i, net(fbm(rng, h, w, m[1] * 2, m[0] * 2, 5, boucle), 0.83), (0.885, 0.88, 0.87))
    pose(i, net(fbm(rng, h, w, m[1], m[0], 5, boucle), 0.86), (1.045, 1.04, 1.03))
    g, c = Encre(h, w, boucle), Encre(h, w, boucle)
    surf = h * w / ppm ** 2
    for _ in range(int(surf * 26)):
        g.point(rnd.uniform(0, w), rnd.uniform(0, h), rnd.uniform(0.003, 0.009) * ppm)
    for _ in range(int(surf * 15)):
        c.point(rnd.uniform(0, w), rnd.uniform(0, h), rnd.uniform(0.004, 0.011) * ppm)
    pose(i, g.fin(), (0.70, 0.69, 0.68), 0.7)
    pose(i, c.fin(), (1.16, 1.15, 1.12), 0.7)
    return i


def goudron():
    i = _goudron(graine("goudron"), random.Random("goudron"), N, N, N / 5, True)
    g, rnd = Encre(N, N), random.Random("goudron f")
    for _ in range(4):
        fissure(rnd, g, rnd.uniform(0, N), rnd.uniform(0, N), rnd.uniform(0, 6.3), rnd.uniform(160, 420), 3.2)
    pose(i, g.fin(), (0.40, 0.39, 0.38), 0.85)
    return i / 1.16


def dalle():
    """Dalles calcaires, trottoirs : polies au milieu, noircies. 2 m"""
    rng, rnd = graine("dalle"), random.Random("dalle")
    i = feuille(N, N)
    pose(i, net(fbm(rng, N, N, 5, 5, 5), 0.56), (0.89, 0.88, 0.86))
    pose(i, net(fbm(rng, N, N, 6, 6, 5), 0.78), (0.77, 0.76, 0.73))
    pose(i, net(fbm(rng, N, N, 8, 8, 4), 0.90), (0.72, 0.74, 0.62))        # mousse
    g = Encre(N, N)
    for _ in range(6):
        fissure(rnd, g, rnd.uniform(0, N), rnd.uniform(0, N), rnd.uniform(0, 6.3), rnd.uniform(60, 260), 3)
    for _ in range(150):
        g.point(rnd.uniform(0, N), rnd.uniform(0, N), rnd.uniform(1, 4))
    pose(i, g.fin(), (0.42, 0.40, 0.37), 0.7)
    return i


def terre():
    rng, rnd = graine("terre"), random.Random("terre")
    i = feuille(N, N)
    pose(i, net(fbm(rng, N, N, 5, 5, 5), 0.52), (0.88, 0.86, 0.83))
    pose(i, net(fbm(rng, N, N, 7, 7, 5), 0.80), (0.75, 0.72, 0.68))
    g = Encre(N, N)
    for _ in range(420):
        g.point(rnd.uniform(0, N), rnd.uniform(0, N), rnd.uniform(1, 5), plat=0.7)
    pose(i, g.fin(), (0.60, 0.57, 0.53), 0.6)
    return i


MATIERES = {"T_Crepi": crepi, "T_Beton": beton, "T_Pierre": pierre, "T_Tuile": tuile, "T_Bois": bois, "T_Bois_Peint": bois_peint,
            "T_Metal_Peint": metal_peint, "T_Zinc": zinc, "T_Rouille": rouille, "T_Plastique": plastique, "T_Carton": carton,
            "T_Tissu": tissu, "T_Film": film, "T_Vitre": vitre, "T_Goudron": goudron, "T_Dalle": dalle, "T_Terre": terre}


# ------------------------------------------------------------------------------------------------ sol d'un seul tenant
EQUIPES = {1: (0.16, 0.45, 0.95), -1: (0.93, 0.20, 0.16)}      # but des bleus en +x (à gauche à l'écran), des rouges en -x ; mêmes teintes que Bombe_* dans build_impasse.py
COULEURS = (EQUIPES[1], EQUIPES[-1], (0.21, 0.75, 0.30), (0.96, 0.78, 0.14))      # par équipe : bleus, rouges, verts, jaunes
FOND_BUT = 9.88                # |x| du fond du rectangle de but, aligné sur celui du plateau de la cage
BOMBE = (0.93, 0.20, 0.47)      # rose fluo de chantier : aucune équipe n'a cette couleur


def main_levee(rnd, pts, pas=0.22, tremble=0.018):
    """Suite de points (mètres) tracée à main levée : ondule lentement, ne tombe jamais tout à fait juste"""
    out, dx, dy = [], 0.0, 0.0
    for (ax, ay), (bx, by) in zip(pts, pts[1:]):
        n = max(1, int(math.hypot(bx - ax, by - ay) / pas))
        for k in range(n):
            dx, dy = dx * 0.75 + rnd.gauss(0, tremble) * 0.7, dy * 0.75 + rnd.gauss(0, tremble) * 0.7
            out.append((ax + (bx - ax) * k / n + dx, ay + (by - ay) * k / n + dy))
    return out + [pts[-1]]


def bombe(i, rng, rnd, X, Y, ppm, traits, couleur=BOMBE, force=0.86):
    """Peinture à la bombe : coeur opaque, brouillard autour, crachotis, départ et arrêt du jet plus chargés. traits = [(points, largeur)]"""
    tous = [p for t, _ in traits for p in t]
    m = 0.45
    xs, ys = [X(p[0]) for p in tous], [Y(p[1]) for p in tous]
    x0, y0 = max(0, int(min(xs) - m * ppm)), max(0, int(min(ys) - m * ppm))
    x1, y1 = min(i.shape[1], int(max(xs) + m * ppm)), min(i.shape[0], int(max(ys) + m * ppm))
    h, w = y1 - y0, x1 - x0
    coeur, voile, points = (Encre(h, w, False, 1) for _ in range(3))
    for t, l in traits:
        q = [(X(x) - x0, Y(y) - y0) for x, y in t]
        coeur.trait(q, l * 0.70 * ppm, l * rnd.uniform(0.5, 0.7) * ppm)
        voile.trait(q, l * 1.25 * ppm, l * 1.1 * ppm)
        for x, y in (q[0], q[-1]):
            coeur.point(x, y, l * rnd.uniform(0.40, 0.52) * ppm)
        long_ = sum(math.dist(a, b) for a, b in zip(t, t[1:]))
        for _ in range(int(long_ * 85)):
            k = rnd.randrange(len(q) - 1)
            f = rnd.random()
            points.point(q[k][0] + (q[k + 1][0] - q[k][0]) * f + rnd.gauss(0, l * 0.85) * ppm, q[k][1] + (q[k + 1][1] - q[k][1]) * f + rnd.gauss(0, l * 0.85) * ppm,
                         rnd.uniform(0.002, 0.0085) * ppm)
        for _ in range(int(long_ * 0.35)):                    # grosses gouttes tombées de la buse
            x, y = rnd.choice(q)
            points.point(x + rnd.gauss(0, 0.09) * ppm, y + rnd.gauss(0, 0.09) * ppm, rnd.uniform(0.010, 0.022) * ppm)
    c = np.clip(flou(coeur.fin(), 0.011 * ppm) * 1.25, 0, 1)
    n = fbm(rng, h, w, max(2, int(h / ppm * 1.3)), max(2, int(w / ppm * 1.3)), 4, False)
    use = 1 - 0.55 * net(n, 0.66, 0.10) - 0.30 * net(n, 0.86, 0.05)          # usée par les pattes : par plaques
    a = np.maximum(c * use, flou(voile.fin(), 0.040 * ppm) * 0.26)
    a = np.maximum(a, points.fin() * 0.75) * force
    pose(i[y0:y1, x0:x1], a, couleur)


def terrain_bombe(i, d, rng, rnd, X, Y, ppm):
    """Le terrain tracé par les ratons : limites en rose, bande du milieu hachurée (les joueurs n'y entrent pas), buts aux couleurs des équipes"""
    fx, fy = d["terrain"]
    md, bt = d["mediane"], d["but"]
    ml = lambda *p, t=0.018: main_levee(rnd, p, tremble=t)
    L = 0.085
    x_, y_ = fx - 0.20, fy - 0.24
    T = []
    for s in (-1, 1):
        T.append((ml((s * -x_ - 0.10 * s, s * y_), (s * x_ + 0.16 * s, s * y_ - 0.03)), L))                     # longueurs, qui dépassent aux coins
        for t in (-1, 1):
            T.append((ml((s * x_, t * (y_ + 0.12)), (s * x_ + 0.02, t * (bt + 0.16))), L))                      # largeurs, jusqu'aux buts
        T.append((ml((s * md, -y_ - 0.08), (s * md, y_ + 0.08)), L))                                            # bande du milieu
        R = 0.10
        B = [(ml((s * (fx - 0.10), -bt - 0.08), (s * (fx - 0.08), bt + 0.08)), R * 1.2),                        # ligne de but, repassée deux fois
             (ml((s * (fx - 0.19), bt + 0.03), (s * (fx - 0.17), -bt + 0.06)), R * 0.8),
             (ml((s * (fx - 0.12), -bt), (s * (FOND_BUT + 0.05), -bt - 0.02)), R),
             (ml((s * (fx - 0.12), bt), (s * (FOND_BUT + 0.05), bt + 0.02)), R),
             (ml((s * FOND_BUT, -bt - 0.05), (s * FOND_BUT, bt + 0.05)), R)]
        bombe(i, rng, rnd, X, Y, ppm, B, EQUIPES[s], 0.92)
    y = -y_ + 0.25
    while y < y_ - 0.75:
        T.append((ml((-md + 0.10, y + rnd.uniform(-0.04, 0.04)), (md - 0.10, y + 0.55 + rnd.uniform(-0.04, 0.04)), t=0.010), L * 0.62))
        y += 0.62
    bombe(i, rng, rnd, X, Y, ppm, T)
    # Autour de la bouche d'égout : rond et flèche, « ça vient d'ici »
    cx, cy, r = d["trou"]
    e = [(cx + (r + 0.24) * math.cos(a), cy + (r + 0.24) * math.sin(a)) for a in np.linspace(0.6, 0.6 + 6.283 + 0.5, 26)]
    f = [ml((cx - 0.84, cy - 0.52), (cx - 0.86, cy + 0.42), t=0.008), ml((cx - 0.62, cy + 0.12), (cx - 0.86, cy + 0.46), (cx - 1.10, cy + 0.14), t=0.006)]
    bombe(i, rng, rnd, X, Y, ppm, [(main_levee(rnd, e, 1, 0.012), L)] + [(q, L) for q in f])


def terrain_cotes(i, d, rng, rnd, X, Y, ppm):
    """Même marquage que terrain_bombe pour un terrain à N côtés : tour en rose, bandes interdites hachurées, buts aux couleurs des équipes"""
    ml = lambda *p, t=0.018: main_levee(rnd, p, tremble=t)
    md, bt, L, R, T = d["mediane"], d["but"], 0.085, 0.10, []
    for c in d["cotes"]:
        nx, ny = math.cos(math.radians(c["angle"])), math.sin(math.radians(c["angle"]))
        P = lambda u, p: (nx * (c["a"] + p) + ny * u, ny * (c["a"] + p) - nx * u)      # u le long du côté, p en profondeur (dehors > 0)
        h = c["h"] - 0.10
        if c["equipe"] is None:
            T.append((ml(P(-h, -0.21), P(h + 0.05, -0.23)), L))
            continue
        for s in (-1, 1):
            T.append((ml(P(s * h, -0.20), P(s * (bt + 0.16), -0.18)), L))
        f = FOND_BUT - 7.65
        B = [(ml(P(-bt - 0.08, -0.10), P(bt + 0.08, -0.08)), R * 1.2), (ml(P(bt + 0.03, -0.19), P(-bt + 0.06, -0.17)), R * 0.8),
             (ml(P(-bt, -0.12), P(-bt - 0.02, f + 0.05)), R), (ml(P(bt, -0.12), P(bt + 0.02, f + 0.05)), R), (ml(P(-bt - 0.05, f), P(bt + 0.05, f)), R)]
        bombe(i, rng, rnd, X, Y, ppm, B, COULEURS[c["equipe"]], 0.92)
    cotes = {c["angle"]: c for c in d["cotes"]}
    k = md / math.tan(math.pi / len(d["bandes"])) if len(d["bandes"]) > 2 else 0.0       # deux bandes voisines se rejoignent là
    for n, a in enumerate(d["bandes"]):
        nx, ny, bout = math.cos(math.radians(a)), math.sin(math.radians(a)), cotes[a]["a"] - 0.14
        P = lambda u, p: (nx * p + ny * u, ny * p - nx * u)
        for s in (-1, 1):
            T.append((ml(P(s * md, k), P(s * md, bout)), L))
        p = k + 0.35 if k else (0.12 if n else 0.30)
        while p < bout - 0.65:
            T.append((ml(P(-md + 0.10, p + rnd.uniform(-0.04, 0.04)), P(md - 0.10, p + 0.55 * (1 if ny >= 0 or k else -1) + rnd.uniform(-0.04, 0.04)), t=0.010), L * 0.62))
            p += 0.62
    bombe(i, rng, rnd, X, Y, ppm, T)
    cx, cy, r = d["trou"]
    s = -d["fleche"]
    e = [(cx + (r + 0.24) * math.cos(a), cy + (r + 0.24) * math.sin(a)) for a in np.linspace(0.6, 0.6 + 6.283 + 0.5, 26)]
    f = [ml((cx - s * 0.84, cy - 0.52), (cx - s * 0.86, cy + 0.42), t=0.008), ml((cx - s * 0.62, cy + 0.12), (cx - s * 0.86, cy + 0.46), (cx - s * 1.10, cy + 0.14), t=0.006)]
    bombe(i, rng, rnd, X, Y, ppm, [(main_levee(rnd, e, 1, 0.012), L)] + [(q, L) for q in f])


def sol(petit=False, variante=None):
    """Terrain et rue : rapiéçages aux bords nets, joints de bitume, fissures le long des bords, usure du passage"""
    d = json.load(open(SOL_JSON if variante is None else SOL_JSON.replace("sol.json", f"sol_{variante}.json"), encoding="utf-8"))
    x0, x1, y0, y1 = d["zone"]                       # mètres ; le haut de l'image = y1
    ppm = d.get("ppm", 204.8) / (2 if petit else 1)
    w, h = round((x1 - x0) * ppm), round((y1 - y0) * ppm)
    rng, rnd = graine("sol"), random.Random("sol")
    X, Y = (lambda x: (x - x0) * ppm), (lambda y: (y1 - y) * ppm)
    if variante is None:
        fx, fy = d["terrain"]
        dist = lambda x, y: np.minimum(fx - np.abs(x), fy - np.abs(y))
    else:                                            # terrain à N côtés : distance au bord, positive dedans
        N_ = [(math.cos(math.radians(c["angle"])), math.sin(math.radians(c["angle"])), c["a"]) for c in d["cotes"]]

        def dist(x, y):
            m = N_[0][2] - (x * N_[0][0] + y * N_[0][1])
            for nx, ny, a in N_[1:]:
                m = np.minimum(m, a - (x * nx + y * ny))
            return m
    val = _goudron(rng, rnd, h, w, ppm, False)
    fond = feuille(h, w, (0.520, 0.505, 0.480))      # rue
    xx = (np.arange(w, dtype=np.float32) / ppm + x0)[None, :]
    yy = (y1 - np.arange(h, dtype=np.float32) / ppm)[:, None]
    # Terrain : usé jusqu'au gris clair, avec un bord mangé au lieu d'une ligne droite
    bord = dist(xx, yy).astype(np.float32)
    onde = fbm(rng, h, w, 32, 16, 4, False)
    use = net(bord + (onde - 0.5) * 0.45, -0.02, 0.012)
    pose(fond, use, (0.660, 0.640, 0.605))
    # Le passage : le coeur du terrain est poli, les bords gardent la crasse poussée contre les barricades
    dedans_t = net(bord, 0.25, 0.4)[..., None]
    val = 1 + (val - 1) * (0.55 + (CALME - 0.55) * dedans_t)
    crasse = net(0.42 - np.abs(bord) + (fbm(rng, h, w, 60, 30, 3, False) - 0.5) * 0.7, 0.0, 0.03)
    pose(fond, crasse, (0.545, 0.525, 0.490), 0.75)
    teintes = {0: ((0.575, 0.560, 0.532), (0.625, 0.607, 0.575)), 1: ((0.445, 0.435, 0.420), (0.575, 0.560, 0.535)),
               2: ((0.375, 0.370, 0.365), (0.50, 0.488, 0.47))}
    encre, joint, clair = Encre(h, w, False, 1), Encre(h, w, False, 1), Encre(h, w, False, 1)
    for xa, xb, ya, yb, age in d["rapiecages"]:
        if xb < x0 or xa > x1 or yb < y0 or ya > y1:
            continue
        dedans = dist((xa + xb) / 2, (ya + yb) / 2) > 0
        # bord scié mais mangé : le contour ondule d'un ou deux centimètres
        coins = [(xa, ya), (xb, ya), (xb, yb), (xa, yb)]
        pts = []
        for (ax, ay), (bx, by) in zip(coins, coins[1:] + coins[:1]):
            n = max(2, int(math.hypot(bx - ax, by - ay) / 0.12))
            for k in range(n):
                j = 0.010 if k else 0.0
                pts.append((X(ax + (bx - ax) * k / n + rnd.uniform(-j, j)), Y(ay + (by - ay) * k / n + rnd.uniform(-j, j))))
        e = Encre(h, w, False, 1)
        e.poly(pts)
        b = e.im.getbbox()
        if b is None:
            continue
        s = np.s_[b[1]:b[3], b[0]:b[2]]
        m = np.asarray(e.im.crop(b), np.float32) / 255
        t = np.asarray(teintes[age][1 if dedans else 0], np.float32)
        z = fond[s]
        pose(z, m, t)
        bb = fbm(rng, m.shape[0], m.shape[1], max(1, int(m.shape[0] / ppm)), max(1, int(m.shape[1] / ppm)), 4, False)
        if not dedans:
            pose(z, m * net(bb, 0.62), t * 1.06)
        # trait d'encre du bord, interrompu, plus gras par endroits ; vieux joint de bitume sur certains côtés
        ferme = pts + pts[:1]
        k = 0
        while k < len(ferme) - 1:
            n = rnd.randint(3, 14)
            if rnd.random() < 0.82:
                encre.trait(ferme[k:k + n + 1], rnd.uniform(0.007, 0.018) * ppm, rnd.uniform(0.004, 0.012) * ppm)
            k += n
        if age and not dedans and rnd.random() < 0.6:
            c = rnd.randrange(4)
            (ax, ay), (bx, by) = coins[c], coins[(c + 1) % 4]
            n = max(3, int(math.hypot(bx - ax, by - ay) / 0.25))
            joint.trait([(X(ax + (bx - ax) * q / n + rnd.uniform(-0.02, 0.02)), Y(ay + (by - ay) * q / n + rnd.uniform(-0.02, 0.02))) for q in range(n + 1)],
                        0.07 * ppm, 0.045 * ppm)
        # le goudron se fend le long du bord
        if rnd.random() < 0.6:
            q = rnd.choice(pts)
            fissure(rnd, encre, *q, rnd.uniform(0, 6.3), rnd.uniform(0.4, 1.4) * ppm, 0.013 * ppm, 0.07 * ppm)
    # Fissures : longues dans la rue, rares et fines sur le terrain
    for _ in range(46):
        x, y = rnd.uniform(x0, x1), rnd.uniform(y0, y1)
        t = dist(x, y) > -0.3
        if t and rnd.random() < 0.55:
            continue
        L = rnd.uniform(0.6, 1.6) if t else rnd.uniform(1.0, 3.6)
        a = rnd.uniform(0, 6.3)
        fissure(rnd, encre, X(x), Y(y), a, L * ppm, (0.011 if t else 0.018) * ppm, 0.075 * ppm)
    for _ in range(4):                               # faïençage : goudron craquelé en écailles
        cx, cy = rnd.uniform(-5.5, 6), rnd.choice((rnd.uniform(-22, -7), rnd.uniform(6.5, 10.5)))
        for _ in range(16):
            fissure(rnd, encre, X(cx + rnd.gauss(0, 0.35)), Y(cy + rnd.gauss(0, 0.35)), rnd.uniform(0, 6.3), rnd.uniform(0.25, 0.7) * ppm, 0.010 * ppm, 0.06 * ppm, 0.2)
    # Joints de bitume serpentins : on a bouché les vieilles fissures
    for x, y, a, L in ((-5.2, -11.0, 0.25, 4.2), (1.0, -8.4, 1.2, 3.0), (-6.6, 8.4, 0.1, 5.0), (3.6, 9.2, -0.25, 4.2), (-1.5, -18.0, 0.9, 5.0)):
        joint.trait(zigzag(rnd, X(x), Y(y), -a, L * ppm, 0.3 * ppm, 0.5), 0.055 * ppm, 0.035 * ppm)
    # Reste de marquage : un emplacement de livraison effacé, à cheval sur la rue (peinture écaillée)
    marque = Encre(h, w, False, 1)
    for a, b in (((-5.4, -13.2), (-5.4, -8.0)), ((-3.2, -13.2), (-3.2, -8.0)), ((-5.4, -13.2), (-3.2, -13.2)), ((-5.4, -13.2), (-3.2, -8.0)),
                 ((6.0, 6.6), (6.0, 11.0)), ((3.7, 6.6), (6.0, 6.6))):
        marque.trait([(X(a[0]), Y(a[1])), (X(b[0]), Y(b[1]))], 0.11 * ppm)
    m = marque.fin() * net(fbm(rng, h, w, 90, 45, 4, False), 0.50, 0.03)
    i = fond * val * np.asarray((0.835, 0.845, 0.85), np.float32)      # gris moyen (le soleil de la scène le réchauffe) : les ratons se détachent dessus
    hors = 1 - use
    if variante is not None:                         # la rue continue sous le terrain élargi : ni marquage ni bitume dessus
        m = m * (0 if d.get("place") else hors)
    pose(i, m, (0.80, 0.775, 0.70), 0.62)
    j = joint.fin() if variante is None else joint.fin() * hors
    pose(i, j, (0.285, 0.28, 0.278), 0.92)
    # Taches : huile qui a goutté, auréoles d'eau séchée, chewing-gums
    a = fbm(rng, h, w, 44, 22, 5, False)
    pose(i, net(a, 0.90) * hors, (0.40, 0.385, 0.365), 0.55)
    pose(i, (net(a, 0.80) - net(a, 0.812)) * hors, (0.43, 0.41, 0.385), 0.45)
    g = Encre(h, w, False, 1)
    for _ in range(420):
        x, y = rnd.uniform(x0, x1), rnd.uniform(y0, y1)
        if dist(x, y) > 0:
            continue
        g.point(X(x), Y(y), rnd.uniform(0.010, 0.026) * ppm, plat=rnd.uniform(0.6, 1))
    pose(i, g.fin(), (0.79, 0.77, 0.73), 0.75)
    (terrain_bombe if variante is None else terrain_cotes)(i, d, graine("bombe"), random.Random("bombe"), X, Y, ppm)
    # Encre des fissures, avec un liseré clair d'un côté : la lèvre de la fissure prend le soleil
    e = encre.fin()
    dec = max(1, round(0.008 * ppm))
    lev = np.clip(np.roll(e, (dec, dec), (0, 1)) - e, 0, 1)
    pose(i, lev, (0.74, 0.72, 0.68), 0.22)
    pose(i, e, (0.225, 0.215, 0.205), 0.84)
    i = np.clip(i, 0, 1)
    coupe = round((y1 - d["coupe"]) * ppm)          # deux fichiers : le terrain (détaillé) et le haut de la rue
    fin = "" if variante is None else "_" + variante
    if d.get("place"):                               # place : le terrain et les rues autour, un fichier par morceau
        return {n: i[round((y1 - d_) * ppm):round((y1 - c) * ppm), round((a - x0) * ppm):round((b - x0) * ppm)] for n, (a, b, c, d_) in d["fichiers"].items()}
    return {"Sol_Bas" + fin: i[:coupe], "Sol_Haut" + fin: i[coupe:]}


# ------------------------------------------------------------------------------------------------ décalques (RVBA)
def rgba(rvb, a):
    return np.dstack([np.broadcast_to(np.asarray(rvb, np.float32), a.shape + (3,)), a]).astype(np.float32)


def paliers(a, seuils, valeurs, doux=0.03):
    """Dégradé -> aplats : c'est ce qui fait passer la photo à la peinture"""
    s, avant = np.zeros_like(a), 0.0
    for t, v in zip(seuils, valeurs):
        s += net(a, t, doux) * (v - avant)
        avant = v
    return s


def coulure_large():
    """Coulures de pollution et de calcaire, prises sur la photo mur_coulures et mises en aplats. 5 m de large"""
    im = ImageOps.exif_transpose(Image.open(os.path.join(REF, "mur_coulures.jpg"))).convert("L")
    W, H = im.size
    im = im.crop((int(0.03 * W), int(0.045 * H), int(0.97 * W), int(0.74 * H))).resize((2048 + 256, 1024), Image.LANCZOS)
    a = np.asarray(im.filter(ImageFilter.MedianFilter(5)), np.float32) / 255
    r = np.linspace(0, 1, 256, dtype=np.float32)[None, :]             # raccord horizontal
    a = np.hstack([a[:, 2048:] * (1 - r) + a[:, :256] * r, a[:, 256:2048]])
    propre = np.percentile(a[-200:], 70)
    noir = np.clip((propre - a) / propre, 0, 1)
    v = np.linspace(0, 1, 1024, dtype=np.float32)[:, None]            # 0 en haut
    doux = flou(noir, 2.2)
    noir = doux * np.clip(1.35 - v * 0.95, 0, 1)
    al = paliers(noir, (0.13, 0.27, 0.42), (0.22, 0.42, 0.62))
    moy = flou(a, 22)
    blanc = net(a - moy, 0.105, 0.03) * np.clip(1.1 - v, 0, 1)
    c = rgba((0.27, 0.255, 0.235), al)
    m = blanc[..., None]
    c[..., :3] = c[..., :3] * (1 - m) + m * np.asarray((0.90, 0.885, 0.85), np.float32)
    c[..., 3] = np.maximum(c[..., 3], blanc * 0.7)
    c[-3:, :, 3] = 0
    return c


def coulure_fine():
    """Quatre coulures étroites côte à côte (appui de fenêtre, boîtier, tuyau) : blanches, teintées par le matériau"""
    rnd, h, w = random.Random("coulure fine"), 1024, 1024
    s = np.zeros((h, w), np.float32)
    for v in range(4):
        for passe, (n, force) in enumerate(((5, 0.34), (8, 0.62))):
            e = Encre(h, w, False)
            for _ in range(n):
                x = 256 * v + 128 + rnd.triangular(-96, 96, 0)
                L = h * rnd.uniform(0.35, 0.96) * (1 - abs(x - 256 * v - 128) / 210)
                l0 = rnd.uniform(26, 52) if not passe else rnd.uniform(6, 20)
                pts = [(x + rnd.uniform(-2, 2), L * k / 14) for k in range(15)]
                e.trait(pts, l0, l0 * 0.12)
            s = np.maximum(s, e.fin() * force)
    s[-3:] = 0
    return rgba((1, 1, 1), s)


def salissure():
    """Pied de mur : humidité qui remonte, auréole au bord, éclaboussures (soubassements de ruelle_ocre). 4 m de large"""
    rng, rnd, h, w = graine("salissure"), random.Random("salissure"), 512, 2048
    v = np.linspace(1, 0, h, dtype=np.float32)[:, None]               # 0 au sol
    ond = bruit(rng, 1, w, 1, 9)[0][None, :] * 0.30 + bruit(rng, 1, w, 1, 34)[0][None, :] * 0.10
    f = fbm(rng, h, w, 5, 20, 4)
    n1 = 0.42 + ond - v + (f - 0.5) * 0.22
    n2 = 0.10 + ond * 0.8 - v + (f - 0.5) * 0.25
    al = net(n1, 0, 0.012) * 0.30 + net(n2, 0, 0.012) * 0.26
    al = np.maximum(al, (net(n1, 0, 0.012) - net(n1, 0.022, 0.012)) * 0.55)
    e = Encre(h, w)
    for _ in range(300):
        y = h - abs(rnd.gauss(0, 0.24)) * h
        e.point(rnd.uniform(0, w), max(8, y), rnd.uniform(1, 5))
    for _ in range(26):
        e.trait(zigzag(rnd, rnd.uniform(0, w), h * rnd.uniform(0.35, 0.9), rnd.uniform(-0.3, 0.3), rnd.uniform(30, 130), 20, 0.12), 3, 0.6)
    al = np.maximum(al, e.fin() * 0.5)
    c = rgba((0.30, 0.275, 0.235), al)
    m = (net(fbm(rng, h, w, 6, 24, 4), 0.72) * net(0.20 - v, 0, 0.1))[..., None]      # mousse au ras du sol
    c[..., :3] = c[..., :3] * (1 - m) + m * np.asarray((0.34, 0.37, 0.24), np.float32)
    c[:3, :, 3] = 0
    return c


def trait_bombe():
    """Trois traits de bombe horizontaux (blancs, teintés par le matériau) pour peindre sur les volumes : 0.24 m de haut"""
    rng, rnd, h, w = graine("trait"), random.Random("trait"), 128, 2048
    out = []
    for _ in range(3):
        i = np.zeros((h, w, 3), np.float32)
        ppm = 128 / 0.24
        t = [(0.03 + (w / ppm - 0.06) * k / 20, 0.12 + rnd.gauss(0, 0.004)) for k in range(21)]
        bombe(i, rng, rnd, lambda x: x * ppm, lambda y: y * ppm, ppm, [(t, 0.10)], (1, 1, 1), 0.95)
        out.append(i[..., 0])
    a = np.vstack(out)
    a[:, :2] = a[:, -2:] = 0
    return rgba((1, 1, 1), a)


DECALQUES = {"D_Bombe": trait_bombe, "D_Coulure_Large": coulure_large, "D_Coulure_Fine": coulure_fine, "D_Salissure": salissure}


# ------------------------------------------------------------------------------------------------
def ecrire(nom, a):
    if nom in A_LA_MAIN:
        return f"{nom} : gardée (repeinte à la main)"
    a = (np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8)
    if nom.startswith("Sol_Haut") and a.shape[1] > 2048:
        a = np.asarray(Image.fromarray(a).resize((2048, round(a.shape[0] * 2048 / a.shape[1])), Image.LANCZOS))
    if nom.startswith(("Sol_Gauche", "Sol_Droite")):
        a = np.asarray(Image.fromarray(a).resize((a.shape[1] // 2, a.shape[0] // 2), Image.LANCZOS))
    Image.fromarray(a).save(os.path.join(SORTIE, nom + ".png"), compress_level=6)
    l = a[::4, ::4, :3] / 255
    return f"{nom} {a.shape[1]}x{a.shape[0]} moyenne {np.where(l <= 0.04045, l / 12.92, ((l + 0.055) / 1.055) ** 2.4).mean():.3f}"


def tache(nom):
    if nom.startswith("Sol"):                        # « Sol » ou « Sol:<mode> »
        return "\n".join(ecrire(k, v) for k, v in sol(variante=nom.partition(":")[2] or None).items())
    return ecrire(nom, {**MATIERES, **DECALQUES}[nom]())


if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("--seulement", default="")
    p.add_argument("--variante", default="", help="modes séparés par des virgules : ne peint que leurs sols")
    p.add_argument("--matieres", action="store_true", help="peint aussi les matières T_* (inutiles en couleurs unies)")
    args = p.parse_args()
    os.makedirs(SORTIE, exist_ok=True)
    noms = [*(MATIERES if args.matieres else ()), *DECALQUES] + (["Sol"] if os.path.exists(SOL_JSON) else [])
    if args.seulement:
        noms = [n for n in noms if any(q.lower() in n.lower() for q in args.seulement.split(","))]
    if args.variante:
        noms = ["Sol:" + v for v in args.variante.split(",")]
    noms.sort(key=lambda n: n != "Sol")              # le plus long d'abord
    infos = os.path.join(SORTIE, "textures.json")      # moyennes (linéaires), pour que habiller.py compense l'assombrissement
    moy = json.load(open(infos, encoding="utf-8")) if os.path.exists(infos) else {}
    with ProcessPoolExecutor(max_workers=5) as ex:
        for r in ex.map(tache, noms):
            print("[textures]", r)
            moy.update({q.split()[0]: float(q.split()[-1]) for q in r.splitlines() if q.startswith("T_") and "moyenne" in q})
    if moy:
        json.dump(moy, open(infos, "w", encoding="utf-8"), indent=1, sort_keys=True)

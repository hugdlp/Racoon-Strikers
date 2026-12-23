"""Les blocs de barricade. m = Bloc.mettre ; repère : terrain côté -Y, face du bloc sur y = 0 (voir blocs_outils.py)"""
import math

from kit_divers import ruban, RW
from kit_outils import Geo, Vector


def rubalise(b, p0, p1, fleche=0.08, vrille=0.6, nom="Rubalise"):
    g = Geo()
    p0, p1 = Vector(p0), Vector(p1)
    n = 26
    ruban(g, [p0.lerp(p1, i / n) - Vector((0, 0, fleche * 4 * (i / n) * (1 - i / n))) for i in range(n + 1)], 0.075, RW, 0.13, vrille=vrille)
    for p in (p0, p1):
        g.boule(p, 0.032, RW[0], sub=2, bruit=0.6)
    b.geo(g, nom)


def chaine(b, p0, p1, fleche=0.12):
    g = Geo()
    p0, p1 = Vector(p0), Vector(p1)
    n = round((p1 - p0).length / 0.052)
    P = [p0.lerp(p1, i / n) - Vector((0, 0, fleche * 4 * (i / n) * (1 - i / n))) for i in range(n + 1)]
    for i in range(n):
        d = (P[i + 1] - P[i]).normalized()
        with g.at((P[i] + P[i + 1]) / 2, ry=-math.degrees(math.atan2(d.z, d.x)), rz=0):
            with g.at(rx=90 * (i % 2)):
                g.tube([(0.034 * math.cos(t), 0.017 * math.sin(t), 0) for t in [2 * math.pi * k / 10 for k in range(10)]], 0.006, RW[i % 2], 5, boucle=True)
    b.geo(g, "Chaine")


# ------------------------------------------------------------------ Les 6 blocs de Hugo, corrigés
def a_matelas(b):
    m = b.mettre
    m("Balise_K5c", 0.21, av=0.0)
    m("Treteau_Raye", 1.24, av=0.0)
    m("Canape", 1.15, y=0.36, rx=-95, ry=-4, seul=".Coussin")
    m("Matelas", 1.12, y=1.3, rx=105, contre=(0, -1))
    m("Poubelle_Metal", 2.60, y=0.34, ry=69, rz=-33, seul=".Couvercle", contre=(-1, 0))
    rubalise(b, (0.27, 0.13, 0.84), (1.85, 0.30, 0.82), 0.07)


def b_cartons(b):
    m = b.mettre
    m("Balisette_J11", 0.15, av=0.04)
    m("Balisette_J11", 1.80, av=0.10)
    m("Carton_Long", 0.92, av=0.03, rz=-3)
    m("Carton_Long", 1.03, y=0.42, rz=2, contre=(0, -1))
    m("Vauban_Courte", 0.98, y=1.2, contre=(0, -1))
    m("Carton_Petit", 0.66, y=0.24, rz=14, pose=True)
    m("Sac_Sable", 1.28, y=0.25, rz=6, pose=True, enfonce=0.012)


def c_sacs(b):
    m = b.mettre
    m("Chaise_Pliante", 0.50, av=0.16, rz=4)
    m("Sac_Noir_Gros", 0.48, av=0.0, z=0.435)                 # mou : il s'enfonce un peu dans le dossier
    m("Carton_Ferme", 1.13, av=0.10, rz=-3)
    m("Carton_Ferme", 1.16, y=0.33, rz=9, pose=True)
    m("Carton_Petit", 0.50, y=0.42, rz=8)
    m("Sac_Noir_Affaisse", 1.72, av=0.02, rz=140)
    m("Limite_30", 0.42, av=0.0, rx=-12, seul=".Plaque", contre=(0, 1))
    m("Sens_Interdit", 0.93, av=0.0, rx=-14, seul=".Plaque", contre=(0, 1))


def d_palette_bleue(b):
    m = b.mettre
    m("Vauban", 1.20, av=0.0)
    m("Palette_Bleue", 1.20, y=1.1, rx=97, contre=(0, -1))
    m("Tabouret_Metal", 0.33, y=0.58)
    m("Tabouret_Metal", 2.07, y=0.58)
    m("Pot_Agave", 0.33, y=0.58, pose=True)
    m("Pot_Agave", 2.07, y=0.58, rz=70, pose=True)


def e_conteneur(b):
    m = b.mettre
    m("Conteneur_660L", 0.80, av=0.0, angles={"Couvercle": -236, "Couvercle.001": -228})
    m("Separateur_Plastique_Blanc", 0.78, y=0.40, ry=172, pose=True)
    m("Tele_Cathodique", 0.50, y=0.40, ry=-8, rz=-8, pose=True)
    m("Sac_Bleu", 1.12, y=0.40, pose=True, enfonce=0.02)
    m("Sac_Noir_Affaisse", 1.86, av=0.03, rz=200)


def f_porte(b):
    m = b.mettre
    m("Porte_Vieille", 1.10, av=0.0, ry=-90, wx=-7)
    m("Table_Basse", 1.05, y=0.75, rx=90, contre=(0, -1))
    m("Jardiniere", 1.05, y=0.40, pose=True)
    m("Potelet_Chaine", 0.22, y=0.40, sans=(".Chaine",))
    m("Potelet_Chaine", 1.98, y=0.40, sans=(".Chaine",))
    chaine(b, (0.27, 0.40, 0.87), (1.93, 0.40, 0.87), 0.05)


# ------------------------------------------------------------------ Bas (50 cm) : mur côté caméra
def g_jardinieres(b):
    m = b.mettre
    m("Palette_Europe", 0.62, av=0.0, rz=1)
    m("Palette_Cassee", 1.86, av=0.02, rz=-1.5)
    m("Jardiniere", 0.55, y=0.22, pose=True)
    m("Cone_Ecrase", 0.62, y=0.60, rz=200, pose=True)
    m("Valise", 1.29, y=0.38, rx=90, rz=93, pose=True)
    m("Jardiniere", 2.03, y=0.22, rz=-2, pose=True)


def h_pneus(b):
    m = b.mettre
    m("Pneu", 0.33, av=0.0)
    m("Pneu", 0.35, av=0.02, z=0.0, rz=11, pose=True)
    m("Pneu", 1.00, av=0.01, rz=5)
    m("Pneu", 1.67, av=0.0, rz=8)
    m("Pneu", 1.65, av=0.03, rz=3, pose=True)
    m("Cone_30", 0.34, y=0.35)
    m("Baignoire_Bebe", 1.00, y=0.38, rx=180, rz=90, pose=True)
    m("Cone_30", 1.66, y=0.35)


def i_sable(b):
    m = b.mettre
    for x, r in ((0.33, 2), (0.96, -3), (1.60, 1)):
        m("Sac_Sable", x, av=0.0, rz=r)
        m("Sac_Sable", x + 0.12, y=0.50, rz=-r)
    for x, r in ((0.62, -2), (1.27, 3)):
        m("Sac_Sable", x, y=0.24, rz=r, pose=True, enfonce=0.018)
    m("Sac_Sable", 0.92, y=0.25, rz=5, pose=True, enfonce=0.018)
    m("Caisse_Biere", 2.16, av=0.02, rz=-4)
    m("Cone_30", 1.70, y=0.50, rz=20, pose=True, enfonce=0.012)


def j_vide_grenier(b):
    m = b.mettre
    m("Cagette", 0.30, av=0.0)
    m("Cagette", 0.32, y=0.21, rz=5, pose=True)
    m("Valise", 0.93, av=0.0, rx=90, rz=-2)
    m("Valise", 0.95, y=0.31, rx=90, rz=9, pose=True)
    m("Caisse_Biere", 1.48, av=0.02, rz=3)
    m("Sac_Noir_Affaisse", 2.03, av=0.0, rz=60)
    m("Carton_Ecrase", 1.52, y=0.86, rz=15)


# ------------------------------------------------------------------ Hauts : mur du haut
def k_salon(b):
    m = b.mettre
    m("Canape", 0.90, av=0.0)
    m("Sac_Bleu", 0.53, y=0.36, rz=40, pose=True, enfonce=0.04)
    m("Frigo_Top", 2.06, av=0.0, rz=-3, angles={"Porte": (0, 0, 14)})
    m("Tele_Cathodique", 2.04, y=0.36, rz=-9, pose=True)
    m("Matelas", 0.94, y=1.6, rx=97, rz=1, contre=(0, -1))


def l_cuisine(b):
    m = b.mettre
    m("Table_Cuisine", 0.54, av=0.0, rx=90)
    m("Machine_A_Laver", 1.42, av=0.04, rz=2, angles={"Hublot": (0, 0, 10)})
    m("Chaise_Bistrot", 1.42, y=0.40, rx=180, rz=25, pose=True)
    m("Bouteille_Gaz", 1.92, av=0.03)
    m("Poubelle_Pedale", 2.26, av=0.02, rz=-20)
    m("Fauteuil_Bureau", 0.54, y=0.50, rz=190)
    m("Cagette", 2.12, y=0.70, rz=4)


def m_chantier(b):
    m = b.mettre
    for i, (r, n) in enumerate(((0, "Palette_Europe"), (3, "Palette_Europe"), (-2, "Palette_Bleue"), (5, "Palette_Cassee"))):
        m(n, 0.63 + 0.01 * i, y=0.45, rz=r, pose=i > 0)
    m("Cone_Lampe", 0.42, y=0.42, rz=10, pose=True)
    m("Sac_Sable", 0.90, y=0.45, rz=25, pose=True, enfonce=0.012)
    m("Fut_Metal", 1.60, y=0.62)
    m("Fut_Metal", 2.22, y=0.60, rz=80)
    m("Palette_Perdue", 1.90, av=0.0, rx=78, contre=(0, 1))
    m("Cone_50", 2.24, y=0.60, pose=True)
    rubalise(b, (0.43, 0.42, 1.12), (2.24, 0.60, 1.26), 0.16, 1.0)


def n_eboueurs(b):
    m = b.mettre
    m("Bac_240L_Ouvert", 0.33, av=0.0, rz=3, angles={"Couvercle": 0})
    m("Bac_120L", 0.93, av=0.03, rz=-5)
    m("Bac_240L_Ouvert", 1.76, av=0.02, ry=90, angles={"Couvercle": -120})
    m("Sac_Noir_Gros", 2.85, av=0.0, rz=30, contre=(-1, 0))
    m("Sac_Bleu", 1.55, y=0.42, rz=80, pose=True, enfonce=0.03)
    m("Stop", 1.18, y=0.98, rx=0, ry=5)


# ------------------------------------------------------------------ Côtés (1.7 m : deux par pan de mur)
def o_touret(b):
    m = b.mettre
    m("Touret", 0.44, av=0.0, rx=90)
    m("Radiateur_Fonte", 1.28, av=0.03, rz=-2)
    m("Bidon_Plastique", 1.30, y=0.60)
    m("Pot_Geranium", 1.30, y=0.60, pose=True)


def p_palissade(b):
    m = b.mettre
    m("Palissade_Planches", 0.80, av=0.05)
    m("Deviation", 0.80, av=0.0, rx=-3, z=0.36, ry=7, seul=".Plaque", contre=(0, 1))
    m("Chaise_Monobloc_Cassee", 0.76, y=0.62, rx=-80, rz=4)
    m("Cone_75", 1.47, y=0.78, rz=8)


BLOCS = {
    "Corriges": [("A_Matelas", 2.35, a_matelas), ("B_Cartons", 1.95, b_cartons), ("C_Sacs", 2.1, c_sacs), ("D_Palette_Bleue", 2.4, d_palette_bleue),
                 ("E_Conteneur", 2.25, e_conteneur), ("F_Porte", 2.2, f_porte)],
    "Bas (mur cote camera)": [("G_Jardinieres", 2.5, g_jardinieres), ("H_Pneus", 2.0, h_pneus), ("I_Sable", 2.4, i_sable), ("J_Vide_Grenier", 2.45, j_vide_grenier)],
    "Hauts (mur du haut)": [("K_Salon", 2.4, k_salon), ("L_Cuisine", 2.45, l_cuisine), ("M_Chantier", 2.55, m_chantier), ("N_Eboueurs", 2.65, n_eboueurs)],
    "Cotes (murs lateraux)": [("O_Touret", 1.7, o_touret), ("P_Palissade", 1.72, p_palissade)],
}


# ------------------------------------------------------------------ Blocs_Bas.blend : barricades en plus pour finir les murs,
# petits bouts pour les pans de côté, et blocs bas en stock dans la rue. Le mur du bas se voit de dos et de dessus
def q_separateurs(b):
    m = b.mettre
    m("Separateur_Plastique_Rouge", 0.52, av=0.0)
    m("Separateur_Plastique_Blanc", 1.46, av=0.02, rz=-3)
    m("Sac_Sable", 0.55, y=0.24, rz=8, pose=True, enfonce=0.012)
    m("Planches_Vrac", 0.95, y=0.95, rz=3)
    m("Fut_Metal", 0.36, y=0.80, rz=20, pose=True)
    m("Travaux_AK5", 1.35, y=0.85, rz=172, pose=True)


def r_terrasse(b):
    m = b.mettre
    m("Table_Plastique", 0.45, av=0.0, rx=90)
    m("Table_Plastique", 1.42, av=0.02, rx=90, ry=4)
    m("Sac_Noir_Gros", 0.45, y=0.45, rz=30)
    m("Sac_Bleu", 1.40, y=0.42, rz=50)
    m("Chaise_Monobloc", 0.52, y=0.42, rx=180, rz=170, pose=True)
    m("Chaise_Monobloc", 1.34, y=0.46, rx=-80, rz=15, pose=True)
    rubalise(b, (0.10, 0.06, 0.80), (1.80, 0.08, 0.82), 0.06, 1.0)


def u_etabli(b):
    m = b.mettre
    m("Table_Treteaux", 0.78, av=0.12)
    m("Palette_Cassee", 0.70, av=0.0, rx=84, contre=(0, 1))
    m("Carton_Ouvert", 0.45, y=0.45, rz=12, pose=True)
    m("Chaise_Ecole", 1.12, y=0.45, rx=180, rz=20, pose=True)
    m("Separateur_Plastique_Rouge", 2.05, av=0.02, rz=4)
    m("Cone_75", 2.05, y=0.24, rz=10, pose=True)
    m("Brouette", 0.85, y=1.6, rz=82, contre=(0, -1))


def v_ganivelle(b):
    m = b.mettre
    m("Ganivelle", 0.84, av=0.0, rz=0)
    m("Carton_Bazar", 0.62, y=0.52, rz=6)
    m("Carton_Ferme", 1.38, y=0.36, rz=-8)
    m("Carton_Petit", 1.36, y=0.36, rz=15, pose=True)
    m("Poubelle_Metal", 2.03, av=0.0, rz=15)


def w_matelas(b):
    m = b.mettre
    m("Palette_Europe", 0.62, av=0.0, rz=-1)
    m("Palette_Bleue", 1.85, av=0.01, rz=1.5)
    m("Matelas", 0.98, y=0.42, rz=-2, pose=True)
    m("Sac_Sable", 0.45, y=0.38, rz=65, pose=True, enfonce=0.012)
    m("Cagette", 2.20, y=0.40, rz=84, pose=True)


def x_cones(b):
    m = b.mettre
    m("Cone_75", 0.26, av=0.02, rz=6)
    m("Cone_50", 0.70, av=0.0, rz=-8)
    m("Sac_Sable", 0.52, y=0.68, rz=5)


def y_fut(b):
    m = b.mettre
    m("Fut_Metal", 0.31, av=0.0)
    m("Pneu_Plante", 0.98, av=0.0, rz=30)
    m("Cone_30", 0.31, y=0.28, rz=15, pose=True)


def z_bac(b):
    m = b.mettre
    m("Bac_120L", 0.27, av=0.0, rz=4)
    m("Sac_Noir_Gros", 0.95, av=0.0, rz=20, contre=(-1, 0))


BLOCS_BAS = {
    "Barricades en plus": [("Q_Separateurs", 2.0, q_separateurs), ("R_Terrasse", 1.9, r_terrasse), ("U_Etabli", 2.6, u_etabli), ("V_Ganivelle", 2.4, v_ganivelle)],
    "Bas (stock dans la rue)": [("S_Sable_Bas", 2.4, i_sable), ("T_Vide_Grenier_Bas", 2.45, j_vide_grenier), ("W_Matelas_Bas", 2.5, w_matelas)],
    "Petits bouts (cotes)": [("X_Cones", 0.9, x_cones), ("Y_Fut", 1.35, y_fut), ("Z_Bac", 1.15, z_bac)],
}

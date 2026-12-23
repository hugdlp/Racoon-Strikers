"""
Habille une map : pose les textures peintes (peindre_textures.py) sur ses matériaux, délave les couleurs, déplie les UV.

  blender -b Blender/Maps/Impasse/Impasse.blend --python Blender/Tools/habiller.py -- --collection Impasse

Lancé aussi à la fin de build_impasse.py. À relancer seul après avoir ajouté ou modifié des objets à la main.
- Couleurs : le décor est passé, vidé de sa vie ; seuls les ratons sont vifs. La couleur d'origine d'un matériau est gardée dans sa
  propriété « couleur » ; changer sa couleur dans Blender = nouvelle couleur d'origine, délavée au passage suivant.
  Propriété « vif » sur un matériau : il garde sa couleur.
- UV : dépliage en mètres, dans le repère de l'objet (un objet déplacé garde sa texture). Un objet qui a ses propres UV (toute couche qui ne
  s'appelle pas « UV_Auto ») n'est jamais redéplié.
"""
import json
import os
import re
import sys

import bpy
import numpy as np

# Choix de l'utilisateur (lisibilité) : couleurs unies partout, seules les salissures sont des textures (décalques D_, sol peint).
# Pour rendre sa texture à une matière, l'ajouter ici (ex. {"bois", "tuile"}) et lancer peindre_textures.py --matieres.
TEXTUREES = set()

# Matière -> (texture, taille d'une répétition en mètres, suit le fil de l'objet)
MATIERES = {
    "crepi": ("T_Crepi", 4.0, False), "beton": ("T_Beton", 3.0, False), "pierre": ("T_Pierre", 1.5, False),
    "tuile": ("T_Tuile", 1.0, True), "bois": ("T_Bois", 1.6, True), "bois_peint": ("T_Bois_Peint", 1.6, True),
    "metal": ("T_Metal_Peint", 1.6, False), "zinc": ("T_Zinc", 1.0, True), "rouille": ("T_Rouille", 0.8, False),
    "plastique": ("T_Plastique", 1.0, False), "carton": ("T_Carton", 1.0, True), "tissu": ("T_Tissu", 1.0, False),
    "film": ("T_Film", 0.8, False), "vitre": ("T_Vitre", 2.0, False), "goudron": ("T_Goudron", 5.0, False),
    "dalle": ("T_Dalle", 2.0, False), "terre": ("T_Terre", 2.0, False),
}
REGLES = (   # le premier motif qui correspond gagne
    ("rien", r"^Bombe_|Feuil|Lierre|Olivier|Herbe|Plante|Geranium|Sodium|Halogene|Trou|Ampoule|Fil$|Fil_|Gaine|Tag_|Gravi|Fond_Bac|Ecorce_Creux|Verre_|Ecran|Flaque|Papier|Autocollant|Agave|Fleur"),
    ("vitre", r"^Vitre"),
    ("film", r"Sac_Poubelle|Sac_Bleu|Bache|Caoutchouc"),
    ("tuile", r"^Tuile|Genoise"),
    ("carton", r"^Carton|Scotch_Carton"),
    ("bois_peint", r"^Volet_(?!Roulant)|Menuiserie|Porte_Bois"),
    ("bois", r"^Bois|Planche|Palette|Contreplaque|Ecorce|Lierre_Tige|Cannage"),
    ("rouille", r"Rouille|^Fer$"),
    ("zinc", r"Zinc|Metal|Echafaudage|Antenne|Collier|Fonte|Cuivre"),
    ("plastique", r"^Bac_|Couvercle|Barriere"),
    ("metal", r"Rideau|Porte_Metal|Volet_Roulant|Conteneur|Fut|Panneau|Coffret|Clim|Gaz|Butane|Email|Parabole|Caisson|Peinture|Plaque_Egout|Velux|Fer_Forge"),
    ("tissu", r"Tissu|Toile|Cuir|Matelas|Mousse|Sac_Gravats|Sac_Bande|Basket"),
    ("goudron", r"^Goudron"),
    ("dalle", r"Trottoir|Bordure|Calcaire"),
    ("terre", r"^Terre|Joint"),
    ("pierre", r"^Pierre|Moellon|Brique|Encadrement|Pave"),
    ("beton", r"Beton|Mortier|Ciment|Toit_Plat|Soubassement|Enduit_Rapiece|Enduit_Casse"),
    ("crepi", r"^Enduit|^Crepi"),
    ("plastique", r"."),
)
VEGETAL = r"Feuil|Lierre|Olivier|Herbe|Plante|Agave|Tige"
ACCENT = r"Barriere|Cone|Panneau|Bleu|Couvercle|Jaune|Geranium|Fleur|Tag_|Bande|Rallonge|Neuve|Basket|Poubelle_|Bac_Vert|Gaz|Butane|Enseigne|Tuile_Neuve"
MINERAL = ("crepi", "beton", "dalle", "zinc", "pierre", "goudron", "terre", "rien")
VOILE = np.array((0.735, 0.71, 0.655))        # poussière : tout tire un peu vers ce beige gris


def matiere(nom):
    return next(m for m, motif in REGLES if re.search(motif, nom))


def srgb(c):
    c = np.clip(np.asarray(c, float), 0, 1)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - 0.055)


def lineaire(c):
    c = np.clip(np.asarray(c, float), 0, 1)
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def delaver(c, nom):
    """Couleur (linéaire) -> la même, passée au soleil"""
    if nom == "Trou":
        return np.asarray(c, float)      # un trou reste noir
    garde, voile = (0.70, 0.08) if re.search(VEGETAL, nom) else (0.70, 0.08) if re.search(ACCENT, nom) else (0.62, 0.10)
    s = srgb(c)
    gris = s @ np.array((0.30, 0.59, 0.11))
    # Rien n'est blanc : les murs et les dalles restent dans les gris moyens et les ocres passés des photos
    fonce = 0.84 if matiere(nom) in MINERAL else 0.90
    if matiere(nom) == "dalle":
        fonce = 0.76
    if matiere(nom) == "crepi":
        garde = 0.95
    return lineaire(((gris + (s - gris) * garde) * (1 - voile) + VOILE * voile) * fonce)


def objets(coll):
    return set(coll.objects).union(*[objets(k) for k in coll.children])


def habiller_materiau(mat, dossier, moyennes):
    nom = re.sub(r"\.\d{3}$", "", mat.name)
    decal, sol = nom.startswith("D_"), nom.startswith("Sol_")
    m = "" if decal or sol else matiere(nom)
    if not (decal or sol) and m not in TEXTUREES:
        fichier = None
    else:
        fichier = nom.split("__")[0] if decal else nom if sol else MATIERES[m][0]
    nt = mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF") if nt else None
    if bsdf is None:
        return
    actuelle = [round(v, 4) for v in bsdf.inputs["Base Color"].default_value[:3]]
    if list(mat.get("delavee", ())) != actuelle:      # couleur posée par le script de la map ou changée à la main
        mat["couleur"] = actuelle
    c = np.array(mat["couleur"])
    if not (decal or sol or mat.get("vif") or nom.startswith("Bombe_")):
        c = delaver(c, nom)
    if fichier and not (decal or sol):                # la texture assombrit un peu : on compense
        c = np.minimum(c / moyennes.get(fichier, 1.0), 1.0)
    c = [round(float(v), 4) for v in c]
    mat["delavee"] = c
    bsdf.inputs["Base Color"].default_value = (*c, 1)
    vue = np.array(c) * (moyennes.get(fichier, 1.0) if fichier else 1.0)
    mat.diffuse_color = (*[float(v) for v in vue], 1)
    if "Emission Color" in bsdf.inputs and bsdf.inputs["Emission Strength"].default_value > 0 and not decal:
        bsdf.inputs["Emission Color"].default_value = (*c, 1)
    for n in ("Texture", "Teinte"):
        if n in nt.nodes:
            nt.nodes.remove(nt.nodes[n])
    if not fichier:
        return
    chemin = os.path.join(dossier, fichier + ".png")
    if not os.path.exists(chemin):
        print("[habiller] texture absente :", fichier)
        return
    img = bpy.data.images.get(fichier + ".png") or bpy.data.images.load(chemin)
    try:
        img.filepath = bpy.path.relpath(chemin)
    except ValueError:                                # .blend d'essai sur un autre disque
        img.filepath = chemin
    tex, mix = nt.nodes.new("ShaderNodeTexImage"), nt.nodes.new("ShaderNodeMix")
    tex.name, mix.name = "Texture", "Teinte"
    tex.image = img
    tex.location, mix.location = (-620, 300), (-280, 300)
    mix.data_type, mix.blend_type = "RGBA", "MULTIPLY"
    mix.inputs["Factor"].default_value = 1
    a, b = [s for s in mix.inputs if s.type == "RGBA"][:2]
    b.default_value = (*c, 1)
    nt.links.new(tex.outputs["Color"], a)
    nt.links.new([s for s in mix.outputs if s.type == "RGBA"][0], bsdf.inputs["Base Color"])
    if decal:
        nt.links.new(tex.outputs["Alpha"], bsdf.inputs["Alpha"])
        mat.surface_render_method = "BLENDED"


def ilots(nv, ar):
    """Numéro de morceau de chaque sommet (morceaux reliés par des arêtes)"""
    lab = np.arange(nv)
    while len(ar):
        m = np.minimum(lab[ar[:, 0]], lab[ar[:, 1]])
        avant = lab.copy()
        np.minimum.at(lab, ar[:, 0], m)
        np.minimum.at(lab, ar[:, 1], m)
        lab = lab[lab]
        if np.array_equal(lab, avant):
            break
    return lab


def deplier(ob, zones):
    me = ob.data
    if not me.polygons or any(c.name != "UV_Auto" for c in me.uv_layers):
        return False
    noms = [re.sub(r"\.\d{3}$", "", m.name) if m else "" for m in me.materials] or [""]
    nv, ne, nl, nf = len(me.vertices), len(me.edges), len(me.loops), len(me.polygons)

    def lire(coll, attr, n, dim, t=np.float32):
        a = np.empty(n * dim, t)
        coll.foreach_get(attr, a)
        return a.reshape(n, dim) if dim > 1 else a
    P, A = lire(me.vertices, "co", nv, 3).astype(float), lire(me.edges, "vertices", ne, 2, np.int32)
    lv = lire(me.loops, "vertex_index", nl, 1, np.int32)
    nrm, mi = lire(me.polygons, "normal", nf, 3).astype(float), np.minimum(lire(me.polygons, "material_index", nf, 1, np.int32), len(noms) - 1)
    debut, total = lire(me.polygons, "loop_start", nf, 1, np.int32), lire(me.polygons, "loop_total", nf, 1, np.int32)
    lf = np.empty(nl, np.int32)
    ordre = np.argsort(debut)
    lf[:] = np.repeat(ordre, total[ordre])
    lab = ilots(nv, A)
    # Fil de chaque morceau : sa plus longue arête
    vec = P[A[:, 1]] - P[A[:, 0]]
    lon = np.linalg.norm(vec, axis=1)
    tri = np.argsort(lon)
    fil = np.zeros((nv, 3))
    fil[lab[A[tri, 0]]] = vec[tri] / np.maximum(lon[tri], 1e-9)[:, None]
    fam = [None if n.startswith("Sol_") or matiere(n) == "rien" else MATIERES[matiere(n)] for n in noms]
    taille = np.array([f[1] if f else 1.0 for f in fam])[mi]
    oriente = np.array([bool(f and f[2]) for f in fam])[mi]
    # Repère de chaque face : projection sur l'axe dominant, ou le long du fil
    dom = np.argmax(np.abs(nrm), axis=1)
    U = np.array(((0, 1, 0), (1, 0, 0), (1, 0, 0)), float)[dom]
    V = np.array(((0, 0, 1), (0, 0, 1), (0, 1, 0)), float)[dom]
    fi = lab[lv[debut]]
    d = fil[fi]
    u = d - nrm * (d * nrm).sum(1, keepdims=True)
    lu = np.linalg.norm(u, axis=1)
    ok = oriente & (lu > 0.3)
    u = u / np.maximum(lu, 1e-9)[:, None]
    U[ok], V[ok] = u[ok], np.cross(nrm, u)[ok]
    q = P[lv]
    uv = np.stack([(q * U[lf]).sum(1), (q * V[lf]).sum(1)], 1) / taille[lf][:, None]
    # Décalage au hasard mais stable : deux planches, deux tuiles, deux cartons ne se ressemblent pas
    seme = sum(ob.name.encode()) if any(abs(v) > 1e-6 for v in ob.location) else 0
    k = np.where(oriente, fi * 0.7548776 + seme * 0.37, seme * 0.37)
    dec = np.stack([k % 1, (k * 1.3247179 + seme * 0.11) % 1], 1)
    uv += dec[lf]
    for i, n in enumerate(noms):                      # sol peint d'un seul tenant : vu de dessus
        if n in zones:
            x0, x1, y0, y1 = zones[n]
            s = mi[lf] == i
            w = q[s]
            uv[s] = np.stack([(w[:, 0] - x0) / (x1 - x0), (w[:, 1] - y0) / (y1 - y0)], 1)
    couche = me.uv_layers.get("UV_Auto") or me.uv_layers.new(name="UV_Auto")
    couche.uv.foreach_set("vector", uv.astype(np.float32).ravel())
    return True


def habiller(coll, dossier, zones=None):
    infos = os.path.join(dossier, "textures.json")
    moyennes = json.load(open(infos, encoding="utf-8")) if os.path.exists(infos) else {}
    obs = [o for o in objets(coll) if o.type == "MESH" and o.get("repere") is None]
    mats = {s.material for o in obs for s in o.material_slots if s.material}
    for m in mats:
        habiller_materiau(m, dossier, moyennes)
    faits, vus = 0, set()
    for o in obs:
        if o.data not in vus:
            vus.add(o.data)
            faits += deplier(o, zones or {})
    print(f"[habiller] {len(mats)} matériaux, {faits} maillages dépliés sur {len(vus)}")


if __name__ == "__main__":
    a = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    nom = a[a.index("--collection") + 1] if "--collection" in a else "Impasse"
    ici = os.path.dirname(os.path.abspath(__file__))
    d = os.path.normpath(os.path.join(ici, "..", "..", "Assets", "3D", "fbx", "Maps", nom, "Textures"))
    j = os.path.join(ici, "..", "Maps", nom, "sol.json")
    z = json.load(open(j, encoding="utf-8"))["fichiers"] if os.path.exists(j) else {}
    habiller(bpy.data.collections[nom], d, z)
    bpy.ops.wm.save_mainfile()

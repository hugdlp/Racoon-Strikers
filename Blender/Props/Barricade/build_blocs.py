"""
Ajoute les blocs de blocs.py à une COPIE du kit : le fichier d'origine n'est jamais modifié.

    blender -b Blender/Props/Barricade/Kit_Barricade.blend --python Blender/Props/Barricade/build_blocs.py -- --sortie <fichier.blend> [--bas]

--bas : les blocs bas du mur côté caméra et les petits bouts (Blocs_Bas.blend) au lieu des blocs A à P.

Au passage, dans la copie, chaque objet du catalogue devient un seul maillage (rabats, plantes, plaques, pieds soudés à
l'objet) sauf les pièces qu'on ouvre : couvercles, porte de frigo, hublot. « Mes barricades » n'est pas touchée.
"""
import os
import sys

import bpy

ICI = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, ICI)
sys.dont_write_bytecode = True
import kit_outils as K                              # noqa: E402
from blocs_outils import Bloc, fusionner            # noqa: E402
import blocs                                        # noqa: E402

args = sys.argv[sys.argv.index("--") + 1:]
sortie = os.path.abspath(args[args.index("--sortie") + 1])
if os.path.exists(sortie) and "--ecraser" not in args:
    sys.exit(f"[blocs] {sortie} existe déjà : rien fait")
scene = bpy.context.scene
for c in list(bpy.context.view_layer.layer_collection.children):
    c.exclude = False
bpy.context.view_layer.update()

parent = bpy.data.collections.new("Blocs de Claude")
parent.color_tag = "COLOR_06"
scene.collection.children.link(parent)
rep = bpy.data.collections["Reperes (ne pas exporter)"]
K.PALETTE.update(Papier=(0.88, 0.87, 0.82), Repere=(0.95, 0.75, 0.10), Sol_Kit=(0.42, 0.42, 0.41))
pb, faits = [], []
y0 = -5.0
for rang, liste in (blocs.BLOCS_BAS if "--bas" in args else blocs.BLOCS).items():
    cr = bpy.data.collections.new(rang)
    parent.children.link(cr)
    if rang.startswith("Cotes"):
        y0 += 4.0                                   # à la suite des blocs hauts
        x = xfin + 0.5
    else:
        x = 0.0
    for nom, L, fn in liste:
        b = Bloc(nom, cr, x, y0, L)
        fn(b)
        mn, mx = b.mesures()
        print(f"[blocs] {nom:16s} longueur {mn.x:5.2f} -> {mx.x:4.2f} / {L}  avant {mn.y:5.2f}  arriere {mx.y:4.2f}  bas {mn.z:5.2f}  haut {mx.z:4.2f}")
        for q in b.croisements():
            if q[2] >= 1.0:
                print(f"[blocs]      se traversent : {q[0]} / {q[1]} sur {q[2]} cm")
        faits.append((b, mn, mx))
        cu = bpy.data.curves.new("Etiquette", "FONT")
        cu.body, cu.size, cu.extrude = f"{nom.replace('_', ' ')}\n{L:.2f} m, haut {mx.z:.2f}", 0.13, 0.003
        cu.materials.append(K.materiau("Papier"))
        e = bpy.data.objects.new("Etiquette", cu)
        e.location, e.hide_select = (x, y0 - 0.30, 0.004), True
        rep.objects.link(e)
        g = K.Geo()                                 # trait jaune = face des colliders, côté terrain
        g.box(L / 2, -0.02, 0, L, 0.02, 0.004, "Repere")
        t = K.Prop("Face_Terrain", "").piece(g)
        t.location, t.hide_select = (x, y0, 0), True
        rep.objects.link(t)
        x += L + 0.9
    xfin = x
    y0 -= 4.0
g = K.Geo()
g.box(12.0, -9.0, -0.02, 31.0, 15.0, 0.02, "Sol_Kit")
s = K.Prop("Sol_Blocs", "").piece(g)
s.hide_select = True
rep.objects.link(s)

# --- Catalogue : un clic = un objet -------------------------------------------------------------------------------
MOBILES = ("Couvercle", "Couvercle.001", "Porte", "Hublot")
n = 0
for f in bpy.data.collections["Kit"].children:
    for c in f.children:
        obs = list(c.objects)
        if len(obs) < 2:
            continue
        racine = next(o for o in obs if o.parent not in obs)
        fixes = [racine] + [o for o in obs if o is not racine and not o.name.endswith(MOBILES)]
        if len(fixes) < 2:
            continue
        me = fusionner(fixes, racine.matrix_world, c.name)
        racine.modifiers.clear()
        racine.data = me
        for o in fixes[1:]:
            bpy.data.objects.remove(o)
        racine.name = c.name
        n += 1
print(f"[blocs] {n} objets du catalogue soudés en un seul maillage")
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=sortie, compress=True)
print("[blocs] enregistré :", sortie)

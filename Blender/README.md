# Blender — fichiers de travail des maps

Les `.blend` sont ici, **hors de `Assets/`**, pour que Unity ne les importe pas et que la référence ne parte pas dans le jeu. Le jeu ne reçoit que des FBX, exportés dans `Assets/3D/fbx/Maps/<Map>/`.

```
Blender/
  Maps/
    _Ref/Arene_1v1.json   arène générique 1v1 exportée depuis Unity
    Impasse/Impasse.blend map 1 : l'Impasse (DA : page Notion « DA Map 1 : l'Impasse »)
    Impasse/build_impasse.py  construit la rue ; à relancer après chaque retouche des repères (voir plus bas)
  Tools/
    arena_reference.py    construit / met à jour la référence dans un .blend
    export_map_fbx.py     exporte la map en FBX vers Unity
```

## Dans le .blend

- **`REF Arene_1v1 (ne pas exporter)`** (rouge) : sol, murs, buts (zones de but en fil de fer, couleur de l'équipe), délimiteurs des joueurs (jaune ; fil de fer = collider invisible en jeu), palet au centre, repères (engagement, buts, flèches d'apparition) et un joueur à chaque apparition pour l'échelle. Ces objets ne sont pas sélectionnables et ne sortent pas au rendu : on construit par-dessus.
- **`Impasse`** (verte) : la collection de travail, active à l'ouverture. Tout ce qui doit aller dans le jeu va dedans.
- **`Brouillon (ancien)`** (Impasse) : le premier jet en blocs (cages et boules de végétation comprises), exclu de la vue, gardé pour comparer. Les cages sont des échafaudages de chantier ouverts (`Impasse/Cages`, contreplaqué seulement sur les flancs côté terrain), calés sur les buts de la référence ; la cage droite se prolonge le long de sa façade (`G_EXT` dans le script). Les murs du terrain sont des barricades de chantier (`Impasse/Chantier/Barricades` : séparateurs, palettes, plots, barrières Vauban, fûts, rubalise) tirées au hasard mais toujours pareil (graines fixes), face côté terrain sur celle des colliders.
- **`Camera jeu (zoom max)` / `(zoom min)`** : la vue du jeu (orthographique, plongée 67.1°, 16:9), aux deux limites du zoom de la caméra du match. Pavé numérique 0 pour composer comme en jeu.

## Repères à respecter

- 1 unité = 1 mètre = 1 unité Unity. L'origine est le point d'engagement (centre du terrain), le sol est à z = 0.
- Le haut de l'écran en jeu est vers **-Y** dans Blender (c'est ce qui fait tomber l'export pile au bon endroit). Le but de l'équipe 1 est à gauche dans la vue « Camera jeu ».
- Terrain jouable de l'arène générique : 15.3 × 10.1 m, buts larges de 3.3 m, joueur d'environ 0.35 m, palet de 0.36 m de diamètre.
- Ce qui est haut côté bas de l'écran cache les joueurs (règles de lisibilité dans la page Notion).

## Modifier les maisons et les fenêtres (repères)

On ne retouche pas la géométrie générée : on bouge des **repères**, puis on relance `build_impasse.py` (onglet *Scripting*, *Run Script*). Il reconstruit murs, trous, détails, câbles et toits autour (quelques secondes). Le reste est verrouillé à la sélection : un clic dans la vue n'attrape que les repères.

- **Bâtiment** = boîte orange en fil de fer, au nom du bâtiment (`Impasse/Batiments/<Nom>`). Déplacer (G) = déplacer la maison avec ses fenêtres. Agrandir / reculer un mur : mode Édition, déplacer les sommets d'une face. Le haut de la boîte = hauteur sous le toit.
- Réglages du bâtiment : propriétés personnalisées de la boîte (panneau *Object > Custom Properties*) : `style` (vieux / 1900 / 1950), `facade` (nom de couleur de la palette), `roof`, `main` (côtés rue), `hors_champ` (vrai = pas exporté), etc. Les listes sont en JSON (`json:[...]`).
- **Ouverture** = boîte bleue collée au mur, enfant du bâtiment (`<Bâtiment>.Fenetre.03`…). Propriété `type` : `Fenetre`, `Porte`, `Vitrine`, `Garage`, `Muree`, `Verriere` ; autres propriétés : `grille`, `etat`, `arch`, `depth`, `shutter`… Maj+D pour en ajouter, X pour en retirer, S pour la taille. Pas besoin d'être pile sur le mur : le script la recolle au mur le plus proche (à moins de 60 cm).
- **Cheminée** = petite boîte rouge.
- Supprimer une boîte de bâtiment = supprimer la maison.
- Après chaque lancement, le texte **`Impasse_rapport`** (éditeur de texte) liste les problèmes : maisons qui se rentrent dedans, ouverture loin de tout mur, câble qui ne s'accroche à rien.
- Pour repartir des définitions du script : supprimer toutes les boîtes, relancer.

Ce que le script fait seul : une gouttière sur chaque égout et une descente d'eau à chaque bout (décalée si une ouverture est dessous) ; murs mitoyens (pas de débord de toit contre un voisin), relief des façades vues par la caméra (enduit tombé avec pierres ou briques, trous, angles écornés, rafistolages au ciment, bas repeint, fissures, salpêtre, frottements) jusqu'à 6.5 m, câbles sur équerres posés d'après la nouvelle façade. Les décors placés pour la caméra (enseigne BAR, projecteur bricolé, fil aux baskets) sont réglés en tête de leurs sections dans le script (`ENSEIGNE`, `LAMPE_CHAMP`, barres du fil) et suivent les bâtiments. Quand une nouvelle version du script doit changer des repères existants (ex. : bâche et cheminée de la boutique), elle le fait une fois (`migrate_markers`, version notée dans la scène) sans toucher au reste.

Les bâtiments marqués `hors_champ` (rangée du fond, jamais vue par aucun profil de caméra) vont dans la collection `Hors champ (pas exporté)`, à côté de `Impasse` : ils restent dans le .blend mais ne partent pas dans le jeu.

## Exporter vers Unity

Dans Blender : sélectionner la collection `Impasse` dans l'Outliner, onglet *Scripting*, ouvrir `Blender/Tools/export_map_fbx.py`, *Run Script*. Ou en ligne de commande depuis la racine du projet :

```
blender -b Blender/Maps/Impasse/Impasse.blend --python Blender/Tools/export_map_fbx.py -- --collection Impasse
```

Les repères ne sont jamais exportés. Sortie : `Assets/3D/fbx/Maps/Impasse/Impasse.fbx` et `Impasse_materiaux.json` (couleurs des matériaux, que le FBX ne transmet pas à Unity). Réglages d'axes vérifiés par import dans Unity : la map arrive à l'échelle 1, sans rotation, alignée sur l'arène.

Puis dans Unity, menu *Raccoon Strikers > Maps > Construire l'arène Impasse* (ou en batch, éditeur fermé : `-executeMethod Assets.Scripts.EditorTools.MapArenaBuilder.BuildImpasseBatch`) : met à jour l'arène jouable `Assets/Data/Arenas/Map_Impasse.prefab` (colliders de l'arène générique, décor = le FBX) et les matériaux URP de `Assets/3D/fbx/Maps/Impasse/Materiaux/`. Le décor n'a aucun collider : ce qui touche le jeu (murs, buts, sol) doit rester **exactement** sur la référence.

## Mettre à jour la référence

1. Dans Unity, sélectionner le prefab d'arène (`Assets/Data/Arenas`), menu *Raccoon Strikers > Maps > Exporter l'arène pour Blender (JSON)*, enregistrer dans `Blender/Maps/_Ref/`.
2. Relancer le script sur le `.blend` (il ne remplace que la collection REF et les caméras, jamais la collection de travail) :

```
blender -b --python Blender/Tools/arena_reference.py -- --json Blender/Maps/_Ref/Arene_1v1.json --blend Blender/Maps/Impasse/Impasse.blend --name Impasse
```

Pour une nouvelle map, même commande avec un autre `--blend` et un autre `--name`.

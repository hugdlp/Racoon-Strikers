# Kit de barricade

`Kit_Barricade.blend` : catalogue d'objets pour monter les barricades de l'Impasse à la main. Fichier séparé de la map.

- **Une collection par objet** (`Kit/<Famille>/<Objet>`), rangée au sol, étiquetée avec ses dimensions. 1 unité = 1 m, objet posé sur z = 0, face avant vers -Y.
- **Pièces mobiles séparées** (couvercles, rabats de carton, portes, coussins, plaques de panneau) : enfants de la pièce principale, pivot sur la charnière. `R` puis `X X` pour ouvrir ou fermer.
- **Dupliquer** : sélectionner toutes les pièces de l'objet (rectangle de sélection) puis `Maj+D` ; la copie se modifie sans toucher à l'original. Ranger les montages dans la collection `Mes barricades`.
- Chaque objet est aussi un **asset** (éditeur *Asset Browser*, bibliothèque *Current File*), avec vignette et familles.
- Arrondis : modificateur `Biseau`, à appliquer ou retirer.
- Collection `Reperes (ne pas exporter)` : sol, étiquettes, gabarit du raton et cadres à 0.50 m (hauteur max côté caméra) et 0.80 m (mur du haut).
- Couleurs unies, mêmes noms de matériaux que la map ; pas de textures ni d'UV pour l'instant.

## Blocs (`Kit_Barricade_v2.blend`)

Copie du kit avec, en plus, la collection `Blocs de Claude` : les 6 blocs de Hugo corrigés (A à F), des blocs bas de 50 cm max pour le mur côté caméra (G à J), des hauts pour le mur du haut (K à N) et deux de 1.7 m pour les murs de côté (O, P). `Mes barricades` y est inchangée. Le trait jaune au sol = la face des colliders : rien ne doit le dépasser. Dans cette version un clic prend l'objet entier (seuls couvercles, porte de frigo et hublot restent séparés dans le catalogue).

Blocs décrits dans `blocs.py` (outils : `blocs_outils.py`, pose jusqu'au contact et contrôle des objets qui se traversent), ajoutés à une copie par `build_blocs.py`, qui refuse d'écraser un fichier existant.

`Blocs_Bas.blend` (même catalogue, `build_blocs.py --bas`) : barricades en plus (Q, R, U, V), petits bouts pour finir les pans de côté (X à Z) et blocs bas en stock dans la rue (S, T, W).

Ces deux fichiers sont lus par `Maps/Impasse/build_impasse.py`, qui pose les blocs sur la map une première fois ; ensuite les barricades se retouchent dans `Impasse.blend` (voir `Blender/README.md`). Garder chaque bloc derrière son trait jaune, et les étiquettes avec leur lettre.

`build_kit_barricade.py` a créé le fichier (objets décrits dans `kit_*.py`, outils dans `kit_outils.py`). **Il n'écrase jamais `Kit_Barricade.blend`** : relancé, il écrit `Kit_Barricade_nouveau.blend` à côté.

```
blender -b --factory-startup --python Blender/Props/Barricade/build_kit_barricade.py
```

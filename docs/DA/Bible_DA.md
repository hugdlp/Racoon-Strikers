# Bible DA — Racoon Strikers (début)

Règles tirées des remarques de Hugo et de ses photos de repérage (`ref/`). Une règle = quelque chose qu'on peut vérifier sur un rendu.

## Intention
- Ruelle du vieux Montpellier (Figuerolles, Gambetta), **pas une rue américaine**.
- « Trash » = une rue en travaux, usée jusqu'à la corde, rafistolée de partout. Sale mais crédible, jamais gore ni post-apo.

- **L'histoire** : le quartier s'est vidé. Des ratons pleins de vie s'approprient l'endroit : ils bloquent la rue avec ce qui traîne, tracent leur terrain à la bombe et jouent avec la plaque d'égout qu'ils ont volée (le trou est resté ouvert à côté du terrain).

## Rendu
- Façon Borderlands : éclairage réaliste (URP Lit) + **encrage** autour des volumes. Pas de cel-shading à paliers.
- Tout relief devient un trait, donc **relief gros, pas de micro-détail** (une rigole en petits pavés devient une échelle noire).
- Saleté, coulures, tags = **couleur peinte** (textures / décalques), pas de la géométrie.
- **Couleurs unies, seules les salissures sont des textures** (décidé après essai : tout texturé brouille la lecture). Taches en aplats aux bords nets, ni photo ni dégradé réaliste.

## Lecture de jeu
- Caméra plongeante : **les toits et le haut des murs sont très visibles**, le soin va d'abord là.
- Le terrain reste plus clair et plus calme que le décor. Rien ne dépasse dans l'aire de jeu.
- **Marquage à la bombe**, à main levée : tour du terrain et bande interdite du milieu en rose, buts encadrés en bleu et en rouge. Pas de dessin sur le terrain (il fausse la délimitation).

## Bâti
- Mélange d'époques : Moyen Âge (pierre de taille aux rez-de-chaussée, ouvertures rares et irrégulières) + grosses constructions 1900-1950.
- Rue étroite, murs hauts, ouvertures **enfoncées dans des murs épais**, souvent sans encadrement.
- Portes et fenêtres basses avec **grilles en fer** (barreaux droits ou fer forgé torsadé).
- Enduit à **faux joints de pierre** (refends) sur certains rez-de-chaussée (`mur_faux_appareil_cables`).
- **Soubassement** (le mètre du bas) d'une autre couleur, plus foncé, écaillé sur son bord haut.
- Plaque de numéro bleue émaillée, descentes d'eau grises qui finissent en coude au ras du sol.

## Murs : jamais unis
- Plusieurs couches de **crépi** qui ne se raccordent pas : changement de teinte en bande horizontale là où on a repeint à moitié (`mur_enduit_trous`).
- Enduit **décrépi** par plaques (la pierre ou la brique apparaît), **trous**, éclats aux angles et aux arêtes du soubassement.
- **Rafistolages** au ciment d'une autre teinte, rebouchages qui se voient.
- Fissures longues en diagonale qui partent d'un angle ou d'une ouverture (`mur_coulures`).
- **Rangée de petits trous** à hauteur régulière : anciennes fixations retirées.
- Le bas du mur est rayé et frotté (vélos, poubelles, passages).

## Saleté : la pluie et la pollution dessinent
- **Les coulures partent de tout ce qui dépasse** (couronnement, appui de fenêtre, barre, boîtier, corniche), verticales, et s'éclaircissent en descendant.
- **Deux salissures** : sombre (pollution, mousse) et **blanche** (calcaire, salpêtre : traînées fines et sinueuses).
- **Humidité qui remonte** au pied des murs : auréoles sur le soubassement.
- Rouille qui coule sous chaque pièce métallique.

## Câbles et réseaux
- **Barres et équerres en fer** scellées dans le mur, qui portent des câbles.
- Câbles **jamais tendus** : ils pendent en arc, en paquets serrés par des colliers le long des bandeaux.
- Mélange **noir et blanc**, gaines noires annelées qui plongent dans des **boîtiers gris** raccordés salement, bouts de câble coupés qui pendouillent.
- Câbles qui **traversent la rue** d'une façade à l'autre, en arc.
- Détail signature : **baskets pendues** aux câbles qui traversent (`ruelle_baskets`).
- Antennes râteau sur les toits ; paraboles et clims rares.

## Toits : tuile canal provençale
- **Tuiles canal** en relief, rangs alternés creux / bombés, pente faible.
- **Génoise** (2 ou 3 rangs de tuiles) sous le bord du toit.
- Couleurs mélangées : vieilles tuiles brun-gris, **lichen** gris-vert par plaques, tuiles neuves **rouge-orange vif** qui remplacent les cassées.
- Faîtage scellé au mortier, rives irrégulières, tuiles décalées ou manquantes.
- Conduits de cheminée enduits et chapeautés, châssis de toit (Velux) en intrus moderne.
- **Rafistolage de toit** : **bâche noire tenue par des sacs de gravats** blancs à bande jaune (`toits_bache`).
- Interdit : **planches** posées sur le toit (mauvais goût).

## Sol
- **Goudron sur toute la largeur**, usé et rafistolé (`ruelle_ocre_cables`, `ruelle_baskets`). **Pas de rigole pavée** au milieu.
- **Rapiéçages rectangulaires** qui se chevauchent, aux bords droits et nets : les plus récents noirs, les anciens gris délavés.
- **Fissures** le long des bords des rapiéçages, goudron usé jusqu'au gris clair là où on passe.
- **Plaques d'égout et regards** (fonte ronde et carrée) posés dans les rapiéçages.
- Petits points clairs incrustés (gravillons, chewing-gums).
- **Bordures en pierre calcaire** usées le long des murs, un peu plus basses que la chaussée, en caniveau.
- Flaques, taches, mégots plutôt que débris partout.

## Chantier
- Les cages sont des **conteneurs de chantier**, et il n'y a pas de porte sur les façades derrière elles.
- Matériel crédible : barrières de chantier, tôles sur les tranchées, sacs de gravats, tuyaux orange.

## Végétation
- Peu, mais vivante : **vieil olivier** dans la cour, **lierre** et plantes qui débordent du haut des murs, herbes folles au pied des murs et dans les fissures.
- **La cour du papé** : quartier pauvre, pas une résidence. Un chemin en terre, du gravier pelé, des herbes, l'olivier et une chaise en plastique laissée là. Pas de potager, de pots ni de mobilier : c'est le vide qui raconte.

## Éclairage
- Sobre et rare : **pas de lanternes**, des lampadaires « bien pourris » (rouillés, penchés, vasque cassée).
- Lumière du sud : ciel bleu, soleil chaud et rasant sur les façades.

## Couleurs
- **Décor délavé, ratons ultra colorés** : la vie vient d'eux. Seules leur peinture et leurs affaires ont le droit d'être vives.
- Murs : crème, beige, ocre jaune, gris béton. Soubassements plus foncés.
- Toits : rouge-orange à brun-gris. Portes et volets : gris, gris-vert. Fer : gris-noir rouillé.
- Accents : bâche noire, sacs blancs à bande jaune, plaque bleue, bandes jaunes et noires du chantier.

## À éviter
- Rue américaine (escaliers de secours, briques rouges, bouches à incendie, signalétique US).
- Affiches sur les murs, croix ou numéros à la bombe sur les cages.
- Décor trop riche ou trop neuf, éclairage décoratif, lanternes.
- Rafistolages qui ne viennent pas de la vraie rue (planches sur les toits).
- Micro-détail en relief qui encrasse l'encrage.

## Qui fait quoi
- **Claude** : le relief (bâtiments, toits, murs abîmés, câbles et fixations, chantier), généré par script dans Blender.
- **Hugo** : les photos, les règles de cette bible, les couleurs, et la saleté peinte (décalques et textures), là où la DA devient unique.

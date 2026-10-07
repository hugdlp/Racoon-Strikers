# Raccoon Strikers — GDD

> Copie du GDD Notion (Projets > Raccoon Strikers > GDD), importée le 2026-09-29. La source de vérité reste Notion.

## DA globale

Urbain - Trash - Déjanté

- Moodboard : [Moodboard Raccon Strikers](https://app.milanote.com/1WxDVl1gSkyzc0?p=ZdicPOW0NHi)

## Concept

> 🦝 Des ratons laveurs qui font du hockey au fond d'une rue avec une plaque d'égout.

## Gameplay

Chaque équipe s'oppose. On marque un point lorsqu'un but est mis. La première équipe à X points remporte la partie, ou nombre de points sur X minutes.

### Actions

- Joystick gauche : Se déplacer
- Bouton A : Charger/Tirer
- Bouton B : Dash/Glissade/Feinte
- Bouton X : Objet

### Palet

- **Défaut** : se déplace de façon linéaire
- **Tir en courbe** : vient d'être tiré par un joueur, peut mettre KO
- **A pleine vitesse** : lorsqu'une certaine vitesse est atteinte par le palet, le joueur peut être mis KO
- **Stoppé** : le palet est stoppé par le joueur lorsqu'il charge

**Courbure du palet** : le palet prend une courbe différente en fonction de la visée du joueur et de sa position par rapport au joueur.

### Modes

- De 2 à 6 joueurs
- Les maps auront sûrement 3 versions : 1v1, 2v2, 1v1v1v1
- ou alors FFA/en équipe jusqu'à 6 joueurs ⇒ donc 8 versions

## Contenu du jeu

### Maps

Il faudrait 5 maps qui comportent chaque mode de jeu.

- **Le square** : clairement un terrain fait à l'arrache avec ce qu'il y avait à proximité des poubelles dans une impasse de rue assez miteuse. Le palet est une plaque d'égout.
- **Boîte de nuit** : session de hockey improvisée en plein club. Le palet est un vinyle ?
- **La plage** : le palet est une bouée.
- **Station de métro** : ???

Je suis preneur d'idées, il faut que le palet change à chaque fois de forme. Par contre **éviter des changements de comportement du palet en fonction des maps et pas d'évènements liés à la map** non plus.

### Objets

Il faudrait 5 objets pour le lancement.

- **Apparition** : plus le palet reste dans le camp ennemi, plus des objets apparaissent sur votre parcelle.
- **Consommation** : le joueur gagne un effet temporaire ou peut utiliser un objet.

1. **Lance conserve** : envoie une boîte de conserve très forte de façon linéaire sur le joueur. KO ou éjecté.
2. **Boisson énergisante** : le joueur va plus vite (aucune inspi à Boomerang Fu). Ça serait drôle qu'il s'asperge de boisson plutôt que la boire.
3. **Piège à lancer** : fait exploser ou éjecte le joueur. À réfléchir.
4. **Objet défensif** : permet de mettre un mur ou un truc qui pare le palet ou le ralentit.
5. **Objet chaos** : clairement un objet qui vient renforcer la DA du jeu, doit être fun à regarder. Genre un camion qui traverse la map.

Faudra pas qu'on hésite à faire une session réflexion sur les objets.

### Écrans principaux

- Figma : https://www.figma.com/design/Ra2Yoy4XKbtAs3h1837WNW/Raccon-Strickers?node-id=5-5&t=prS7Oz96HvoNg8FH-1

### Musiques / Sons

- Écran titre : gros son house avec inspi break et club
- En jeu : house légère, assez lounge

## Personnage

### DA du perso

- Raton laveur, bipède, ça se voit qu'il traîne dans des endroits pas recommandés
- Look streetwear / vêtements bien larges / recousus
- Peut avoir un casque de musique, un casque de football américain, des chaînes
- Big chaussures, big gants
- Énorme queue ⇒ pour tirer dans le palet ; grosses oreilles aussi, pourquoi pas avec un piercing

Autres personnages possibles : Castor, Écureuil, Lémurien (à débloquer). Faire d'autres persos c'est beaucoup de boulot : des skins en premier lieu.

### Déplacements / états

- **Idle** : position par défaut, statique
- **Moving** : se déplace sur le terrain
- **Knock out** : s'est pris le palet à pleine vitesse
- **Dash** : charge le palet
- **Glissade** : après le dash, glisse sur le terrain
- **Shoot** : fait un tour sur lui-même pour tirer avec sa queue
- **Charge** : se prépare à envoyer une patate de l'espace
- **Pinch** : lorsque le joueur arrive sur le palet sans tirer, il le tire avec son pied vers l'avant ou l'arrière
- **Feinte/passe** : le joueur appuie sur dash lorsqu'il charge le palet stoppé. Il tire doucement le palet où il regarde
- **Strafe** : si le palet est trop loin mais reste assez proche, le joueur se déplace très vite pour shooter le palet
- **Objet** : le joueur peut consommer l'objet, tirer avec ou le lancer

## Distribution

- Communication : build in public, viser les wishlists sur Steam
- Steam : ~9.99 €
- Plus tard peut-être : Xbox, PS, Switch

# Racoon Strikers — CLAUDE.md

Prototype de jeu d'arène type "hockey / air-hockey" en vue du dessus : des joueurs (multijoueur **local**, jusqu'à 4) frappent un palet pour marquer dans le but adverse. Le palet ne s'arrête jamais (vitesse minimale constante) et, à haute vitesse, il met KO les joueurs qu'il touche.

Langue du projet : **français** (commentaires, `<summary>`, messages de commit). Garder cette convention.

## Stack

- **Unity 6000.3.6f1** (Unity 6), **URP 17.3** (assets PC et Mobile dans `Assets/Settings/`).
- **Input System 1.18** — `Assets/InputSystem_Actions.inputactions` (maps `Player` / `UI`).
- Pas de package réseau : le "multijoueur" = `PlayerInputManager` (join local, max 4) dans la scène.
- Assets tiers (ne pas modifier, ignorer lors des recherches) :
  - `Assets/Epic Toon FX/` — prefabs VFX.
  - `Assets/Feel/` — Feel de More Mountains (MMFeedbacks, MMTools, NiceVibrations). Importé mais pas encore utilisé par le code du jeu.

## Où est le code du jeu

Tout le code maison est dans `Assets/Scripts/` (~15 fichiers). Le reste de `Assets/` est de l'asset tiers ou du contenu.

```
Assets/Scripts/
  Player/        PlayerController (state machine + inputs), PlayerVisuals (couleurs, spin, KO), DecalController (cercles au sol URP)
  Puck/          PuckController (physique du palet, tir courbé "swerve", rebonds murs)
  PlayerZones/   Triggers sphériques enfants du joueur qui détectent le palet
  Match/         MatchController (score, reset palet), GoalTriggerNotifier, Types/MatchConfig + Team
Assets/3D/prefab/  Player.prefab, Puck.prefab, Goal.prefab
Assets/3D/Mat/     Matériaux, textures de décals (circle-*.png), physic materials joueur/palet
Assets/Scenes/SampleScene.unity   Unique scène (dans les Build Settings)
Assets/_Recovery/  Scènes de récupération auto d'Unity (commitées par erreur, pas utilisées)
```

Namespaces : `Assets.Scripts.Player`, `Assets.Scripts.Puck`, `Assets.Scripts.PlayerZones`. Les scripts de `Match/` sont dans le namespace global.

## Architecture gameplay

### Joueur — `PlayerController`
State machine `PlayerState { Default, Dashing, Charging, Shooting, Gliding, Straff, KO }`, logique d'état dans `Update`, mouvement dans `FixedUpdate`. Le mouvement se fait en écrivant directement `Rigidbody.linearVelocity` (pas de forces). L'orientation "avant" du joueur est `transform.right`.

Inputs (PlayerInput en mode *Invoke Unity Events*, câblés dans `Player.prefab`) :
- `Move` → `OnMove`
- `Attack` → `OnShoot` : maintenir = charge (`Charging`, joueur ralenti, arrête le palet via le StopTrigger, affiche la trajectoire prévue via `LineRenderer`), relâcher = tir. Relâché sous `tapThreshold` = tir faible.
- `Dash` → `OnDash` (manette : bouton Est, souris : clic droit) : dash vers le palet s'il est dans la zone de dash, sinon tout droit ; maintenir prolonge en `Gliding` (glissade courbable au stick).
- `Straff` : si le palet est dans la zone de straff au moment du tir, le joueur fait un petit dash latéral.

Plusieurs réglages sont exposés en `[SerializeField]` : les **valeurs réelles sont dans `Player.prefab`**, pas celles par défaut du code.

### Zones de détection — `PlayerZones/`
`BaseTriggerController` : `SphereCollider` trigger qui garde une référence au palet (tag `"Puck"`) tant qu'il est dedans (`HasPuck`, `Puck`, `PuckExitedFlag`). Sous-classes, une par mécanique : `ShootTrigger` (rayon élargi 0.3 s après un tir), `DashTrigger`, `DashShootTrigger`, `StraffTrigger`, `StopTrigger` (réception / KO si le palet arrive trop vite). Les références sont assignées dans le prefab du joueur.

### Palet — `PuckController`
`PuckState { Free, Stopped, Swerving }`.
- `Free` : maintient toujours au moins `minSpeed` ; au-dessus, friction multiplicative.
- Couleur selon la vitesse (noir / rouge / orange / jaune = vitesse d'éjection). `CanEject` = vitesse > `ejectionSpeed` → KO du joueur touché (sauf le dernier frappeur).
- Tir : `ComputeShootDirections` choisit une direction tangente au joueur puis une direction finale réfléchie ; en `Swerving`, la vélocité s'interpole vers la cible → tir courbé. `SimulateSwerve` rejoue la même formule pour l'aperçu de trajectoire : **garder les deux en phase** si on modifie l'une.
- Rebonds murs gérés à la main dans `OnCollisionEnter` (`HandleWallReflection`), avec correction anti-rebond rasant.
- Anti double-hit : `CanBeHitBy` / `CanBeStopBy` (fenêtres de 0.1 s / 0.2 s par collider).

### Match
- `GoalTriggerNotifier` (sur le but) → `MatchController.ManagePoint` via `FindAnyObjectByType`.
- `MatchConfig` (sérialisé dans le `matchManager` de la scène) contient les `Team` (colliders joueurs, collider du but, score, `Text` UI legacy). `FindOtherTeamByGoalCollider` suppose **exactement 2 équipes**.
- Après un but : palet recentré + kinematic, affichage du score 3 s, relance aléatoire.
- Spawn : `PlayerController.OnPlayerJoined` place les joueurs pairs à x=-5 et impairs à x=+5.

### Tags / layers
Tags utilisés par le code : `Puck`. Layers custom : `Ignore Puck`, `Puck`, `Player`, `PlayerDelimiter`.

## Travailler sur ce projet

- **Scènes et prefabs (`.unity`, `.prefab`, `.asset`) sont du YAML Unity** : les éditer à la main est risqué (fileID/GUID). Préférer modifier le C# et indiquer précisément à l'utilisateur quoi régler dans l'éditeur. Lecture/grep OK pour comprendre le câblage.
- Tout nouveau fichier dans `Assets/` a besoin d'un `.meta` ; laisser Unity le générer (ne pas en inventer) et penser à le committer.
- Pas de tests, pas d'asmdef : tout compile dans `Assembly-CSharp`. Tester = lancer `SampleScene` dans l'éditeur et brancher des manettes / clavier.
- Vérif de compilation hors éditeur : `dotnet build Assembly-CSharp.csproj` est possible mais les `.csproj` sont générés par Unity (gitignorés) et peuvent référencer des analyzers VS Code absents → échec qui n'a rien à voir avec le code. Dans ce cas, s'appuyer sur la console Unity (`Editor.log` : `%LOCALAPPDATA%\Unity\Editor\Editor.log`).
- API Unity 6 : `linearVelocity` / `angularDamping` (pas `velocity` / `angularDrag`).
- Commits : messages courts, en français/anglais informel comme l'historique existant.

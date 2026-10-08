# Racoon Strikers — CLAUDE.md

Prototype de jeu d'arène type "hockey / air-hockey" en vue du dessus : des ratons laveurs (multijoueur **local**, jusqu'à 4, + bots) frappent un palet pour marquer dans le but adverse. Le palet ne s'arrête jamais (vitesse minimale constante) et, à haute vitesse, il met KO les joueurs qu'il touche.

**Game design : [docs/GDD.md](docs/GDD.md)** (copie du GDD Notion : modes, maps, objets, états du personnage). À lire avant toute feature gameplay.

Langue du projet : **français** (commentaires, `<summary>`, tooltips, messages UI). Garder cette convention.

## Stack

- **Unity 6000.3.6f1** (Unity 6), **URP 17.3** (assets PC et Mobile dans `Assets/Settings/`).
- **Input System 1.18** — `Assets/InputSystem_Actions.inputactions` (maps `Player` / `UI`).
- Pas de package réseau : le "multijoueur" = `PlayerInputManager` (join local, max 4) dans la scène.
- Assets tiers (ne pas modifier, ignorer lors des recherches) :
  - `Assets/Epic Toon FX/` — prefabs VFX (utilisés par la FxLibrary par défaut).
  - `Assets/Feel/` — Feel de More Mountains. Le code ne dépend pas de Feel : les `MMF_Player` se branchent dans les `UnityEvent` du `GameFeelController`.

## Où est le code du jeu

Tout le code maison est dans `Assets/Scripts/`. Le reste de `Assets/` est de l'asset tiers ou du contenu.

```
Assets/Scripts/
  Core/          GameEvents (événements de gameplay), TextureTint (recolore une texture par équipe), DisplayBootstrap (fenêtre de build calée sur l'écran)
  Player/        PlayerController (state machine + commandes), PlayerVisuals (couleurs, spin, KO), DecalController, AimLineView (ligne de visée)
  Puck/          PuckController (physique du palet, tir courbé "swerve", rebonds, lève les GameEvents)
  PlayerZones/   Triggers sphériques enfants du joueur qui détectent le palet
  Match/         ArenaDefinition + MatchController (sur la racine d'un prefab d'arène ; API du match : Instance, Arena, Mode, Teams, Phase, TimeLeft, IsSuddenDeath, KickoffPosition, HumanCount, HumansExpected, Difficulty, GetTeam, GetOpponents, OnGoal), ArenaLoader + MatchMenu + MatchHud (dans la scène de jeu), MatchSettings (choix du menu), GameModeConfig, GoalTriggerNotifier, Types/TeamState
  Bot/           BotController (IA), BotDifficulty (presets Facile/Normal/Difficile)
  Camera/        MatchCamera (namespace CameraRig pour ne pas masquer UnityEngine.Camera), CameraProfile (+ CameraProfileData : réglages mélangeables), CameraTuningController + Panel (profils, mélange, F3/F4)
  Juice/         GameFeelController (hitstop, ralenti, shake, focus, FX), FxLibrary (emplacements FX), FxAnchor, FxFollow
  Tuning/        PhysicsTuning (config de réglages physiques), TunableFloat, TuningBinding, PhysicsTuningController + Panel (en jeu)
  Editor/        RaccoonStrikersSetup (menu "Raccoon Strikers"), PhysicsTuningEditor + TunableFloatDrawer (inspecteur des réglages), CameraProfileEditor (reprise / aperçu / import d'un profil de caméra)
  Editor/Maps/   ArenaGeometry + ArenaGenerator(+Window) (générateur d'arène), MapValidator (vérification), FairnessSimulation (+FairnessWindow) (équité), ArenaTools, ArenaLoaderEditor, ArenaMigration (ancien câblage → arènes)
Assets/Data/       Modes/ (1v1, 2v2, 1v1v1, 1v1 chrono, 1v1v1v1), Bots/, FX/FxLibrary_Default, Physics/ (7 configs), Camera/ (profils Strikers, BoomerangFu, BrawlStars, Melange), Arenas/ (prefabs d'arène complets : Terrain_Example 1v1 = map de l'utilisateur, Arene_* = générées puis retouchées à la main, Meshes/)
Assets/Scenes/Arenes/  Test_Arene_* : anciennes scènes de test (copies de SampleScene), remplacées par la liste de l'ArenaLoader
Rapports/          Rapports Markdown de la simulation d'équité (hors Assets)
Assets/3D/prefab/  Player.prefab, Puck.prefab, Goal.prefab (avec enfants FX_* = ancres FX)
Assets/Scenes/SampleScene.unity   Scène de jeu (dans les Build Settings) : caméra, UI, joueurs, systèmes ; l'arène est instanciée par l'ArenaLoader
Assets/_Recovery/  Scènes de récupération auto d'Unity (commitées par erreur, pas utilisées)
```

Namespaces : `Assets.Scripts.<Dossier>` (Core, Player, Puck, PlayerZones, Match, Bot, CameraRig, Juice, Tuning, EditorTools). Exception : `DecalController` est dans le namespace global.

## Architecture gameplay

### Joueur — `PlayerController`
State machine `PlayerState { Default, Dashing, Charging, Shooting, Gliding, Straff, KO }`, logique d'état dans `Update`, mouvement dans `FixedUpdate`. Le mouvement se fait en écrivant directement `Rigidbody.linearVelocity` (pas de forces). L'orientation "avant" du joueur est `transform.right` (`Forward`).

Commandes : `SetMoveInput` / `PressShoot` / `ReleaseShoot` / `PressDash` / `ReleaseDash` (+ `ClearInputs`). Les humains y passent via les callbacks du PlayerInput (*Invoke Unity Events*, câblés dans `Player.prefab`) : `OnMove`, `OnShoot` (action `Attack`), `OnDash`. Les bots appellent directement les commandes.
- Charger (maintenir tir) : joueur ralenti (immobile si le palet est dans la StopZone), stoppe le palet, affiche la trajectoire prévue. Relâcher = tir (tap sous `tapThreshold` = puissance min).
- Dash : vers le palet s'il est dans la zone de dash, sinon tout droit ; maintenir prolonge en `Gliding`.
- Straff : palet dans la zone de straff au moment du tir → petit dash latéral.

`PlaceForKickoff` replace le joueur et annule tout (utilisé par le match). Registre statique `PlayerController.All`.

Ligne de visée : `AimLineView` (ajouté par le PlayerController sur l'objet du LineRenderer) dessine la trajectoire lissée, aux couleurs de l'équipe, estompée vers le bout, pointillés défilants (matériau `Sprites/Default` créé au lancement, texture `dash-line` recolorée). Les cercles au sol (`DecalController.SetTint`) prennent la couleur d'équipe via `TextureTint` (les textures d'origine sont vert anis).

Les **valeurs réelles des réglages sont dans `Player.prefab`** (ex. `speed` 5.8, `shootMinPower` 3.8, `maxChargeTime` 0.7), pas celles par défaut du code. Pour le palet, l'instance de `SampleScene` **surcharge son prefab** : en jeu `friction` 0.98, `ejectionSpeed` 18, `puckSpeedInfluence` 6 (prefab : 0.996 / 15 / 5), `minSpeed` 7, `swerveStrength` 1. Pour tweaker, passer par les réglages physiques (ci-dessous) plutôt que par les prefabs.

### Zones de détection — `PlayerZones/`
`BaseTriggerController` : `SphereCollider` trigger qui garde une référence au palet (tag `"Puck"`). Sous-classes : `ShootTrigger` (rayon élargi 0.3 s après un tir), `DashTrigger`, `DashShootTrigger`, `StraffTrigger`, `StopTrigger` (réception / KO si le palet arrive trop vite). Le joueur a une échelle ~0.3 : en monde, la StopZone fait ~0.3 de rayon, la ShootZone ~0.8.

### Palet — `PuckController`
`PuckState { Free, Stopped, Swerving }`. Physique à **120 Hz** (fixedDeltaTime 0.0083).
- `Free` : maintient toujours au moins `minSpeed` ; au-dessus, friction multiplicative **par pas physique**.
- `CanEject` = vitesse > `ejectionSpeed` → KO du joueur touché (sauf le dernier frappeur).
- Tir : le palet part **perpendiculairement à l'axe joueur→palet** (coup de queue en tournant), puis `Swerving` l'incurve vers une direction réfléchie selon l'orientation du joueur. C'est la position autour du palet qui fixe la direction de départ, l'orientation fixe la courbe.
- `SimulateSwerve(..., includeFriction)` rejoue la formule. Avec `includeFriction: true` elle colle à la physique réelle (utilisé par le bot). L'aperçu des joueurs l'appelle **sans** friction (trajectoire affichée plus longue que la réalité). Garder simulation et `FixedUpdate` en phase.
- Rebonds murs gérés à la main (`HandleWallReflection`). Anti double-hit : `CanBeHitBy` / `CanBeStopBy`.
- `LaunchOnStart` est coupé par le MatchController, qui gère les engagements (`ResetPos(position)` + `LaunchRandomly`).

### Match — une arène = un prefab complet, choisie dans la liste de l'`ArenaLoader`
- **Arène** (`Assets/Data/Arenas/*.prefab`) : sur la racine, `ArenaDefinition` (buts + points d'apparition par équipe dans l'ordre des équipes du mode, `puckSpawn`, placement auto, limites caméra) et `MatchController` (son mode, son palet, prefab de bot optionnel). Le prefab contient aussi palet, buts, murs et délimiteurs : il se suffit à lui-même.
- **Scène de jeu** : `ArenaLoader` (liste de prefabs d'arène + arène jouée) instancie l'arène (`Load` / `Unload`, événements statiques `ArenaLoaded` / `ArenaUnloaded`) ; sans `MatchMenu` dans la scène il la charge dès le lancement (`DefaultExecutionOrder(-1000)`), avec, c'est le menu qui la charge ; une arène posée dans la scène est jouée telle quelle (le menu s'ouvre alors avec Échap). `MatchHud` : textes de score (ordre des équipes ; le premier est dupliqué s'il en manque), temps, messages, `pointsCanvas` ; il lit l'état de `MatchController.Instance` et les `GameEvents` (le match ne connaît pas l'UI) et s'efface / défait ses clones quand il n'y a plus de match. Caméra, GameFeel, PlayerInputManager et PhysicsTuning restent dans la scène.
- **Menu d'avant-match** (`MatchMenu`, IMGUI, objet `Menu`) : arène (liste de l'ArenaLoader), joueurs humains (1..capacité du mode, max 4), bots (0..capacité − joueurs), niveau des bots, physique (configs du PhysicsTuningController), caméra (entrées du CameraTuningController). Clavier (flèches / ZQSD, Entrée, Échap), manette (croix / stick, A, B, Start = jouer) et souris. Les choix sont mémorisés (PlayerPrefs `RS.Menu.*`). Pendant le menu : jonction désactivée, humains « garés » (`PlayerController.enabled = false`, `PlayerInput.DeactivateInput()`, jamais désactiver l'objet : `PlayerInput.OnDisable` désappaire les manettes). « Jouer » = `MatchSettings.Current` (humains attendus, bots, niveau) + physique + caméra, puis `ArenaLoader.Load`. En jeu : **Échap ou Start = pause** (`Time.timeScale = 0`, `GameFeelController.Paused` pour que les effets ne rendent pas le temps) : reprendre, retour au menu (`ArenaLoader.Unload` : l'arène et ses bots disparaissent, les humains restent), quitter. API : `State`, `ArenaIndex`, `Humans`, `Bots`, `BotLevel`, `PhysicsIndex`, `CameraIndex`, `StartMatch`, `Pause`, `Resume`, `ReturnToMenu`.
- **Mode de jeu** (`GameModeConfig`, ScriptableObject) = les règles : équipes (nom, couleur, nb de joueurs ; FFA = N équipes de 1), victoire `ScoreLimit` (premier à X) ou `TimeLimit` (X secondes, mort subite si égalité), délais, remplissage par bots + niveau. Champ `mode` du MatchController de l'arène (vide = 1v1). Sans menu (`MatchSettings.Current` null) : les places libres sont prises par des bots. Avec : exactement `BotCount` bots, les places des `HumanCount` humains attendus restent libres (la jonction n'est activée que tant qu'il manque des humains, qui rejoignent en appuyant sur un bouton ; un indice s'affiche), niveau = `BotDifficulty.CreatePreset(BotLevel)`. Autre mode sur la même arène (ex. 1v1 chrono) = variante du prefab ajoutée à la liste.
- Joueurs : le MatchController s'abonne à `PlayerInputManager.onPlayerJoined` (et reprend les `PlayerInput` déjà présents). Un humain qui rejoint prend une place libre, sinon **remplace un bot**. Les bots sont instanciés depuis le `playerPrefab` du PlayerInputManager, dont on retire le `PlayerInput`.
- But : le point va à l'équipe du dernier frappeur ; contre son camp → à l'adversaire en 2 équipes, à personne au-delà. Le palet est figé dans le but (`PuckController.Freeze`, kinematic) jusqu'à l'engagement ; un palet kinematic ignore contacts, tirs et changements d'état.
- `ArenaDefinition.puckSpawn` est lu **une fois** au début du match (`CachePuckSpawn`) : doit être un objet vide au centre (vide = position de l'arène). Y mettre le palet lui-même cassait engagement et points d'apparition (avertissement dans la console).
- Ancien câblage (MatchController et `ArenaLayout` dans la scène) : converti par `ArenaMigration`, automatiquement quand l'éditeur ouvre une scène concernée (ou menu "Migrer vers les arènes") ; les champs disparus sont relus dans le YAML de la scène. Pas de `RequireComponent` entre MatchController et ArenaDefinition : Unity ajoutait une ArenaDefinition vide aux anciens MatchController à l'ouverture des scènes (une ArenaDefinition vide, `IsEmpty`, n'est jamais traitée comme une arène). Outils : `ArenaLoader.EditorOverrideKey` (SessionState) fait jouer un autre prefab que celui choisi (simulation d'équité).
- Déroulé : `Kickoff` → `Playing` → `GoalPause` → ... → `Finished` → nouveau match après `restartDelay`.
- Physique : le calque `PlayerDelimiter` (ligne médiane + zones devant les buts) bloque les joueurs mais pas le palet ; chacun reste dans sa moitié.

### Bot — `BotController` + `BotDifficulty`
Pilote le PlayerController avec les mêmes commandes qu'une manette : aucun avantage physique, la difficulté ne joue que sur la perception et les choix (temps de réaction, horizon d'anticipation, erreur de visée, charge, esquive, dash, défense, hésitation).
- Décision toutes les `reactionTime` s : esquive d'un palet qui met KO → dash si le palet est aligné avec le but → garde de son camp si le palet est derrière une barrière → défense (joueur le plus proche de son but) → attaque (interception sur la trajectoire du palet, ou approche par le côté si le palet est lent).
- Visée : pendant la charge, recherche de l'orientation dont la trajectoire simulée (avec friction, arrêtée au premier obstacle) passe le plus près du but adverse, puis relâche dès que le tir réel prévu est bon. Gizmo magenta = trajectoire visée (bot sélectionné).
- Validé en simulation bot contre bot (1v1 Difficile contre Facile : 4-1). La trajectoire simulée colle à la physique au centimètre ; les tirs bien visés sont souvent arrêtés par le bot adverse qui défend.

### Caméra — `MatchCamera` + profils (`CameraProfile`, `CameraTuningController`)
- `MatchCamera` part de l'angle réglé dans la scène (ortho ou perspective). Cadre joueurs + palet (`puckWeight`), zoome entre `minSize` et `maxSize`, palet prioritaire si tout ne rentre pas, bords de l'image gardés dans les limites (celles de l'arène si `useArenaBounds`, lues à `ArenaLoader.ArenaLoaded`). Lissage en temps réel (insensible aux ralentis). Réglages ajoutés pour les styles de caméra : `lookAhead` (vise en avant du palet), `arenaAnchor` (0 suit l'action, 1 reste centrée sur l'arène), `arenaZoom` (0 zoome sur l'action, 1 montre toute l'arène), `zoomOutToArena` (peut dézoomer au-delà de `maxSize` pour voir l'arène entière, comportement d'origine). API juiciness : `AddTrauma`, `Focus` (but). `Capture()` / `Apply(CameraProfileData)` : tous les réglages + point de vue (`pitch`, `yaw`, `orthographic`, `fieldOfView`) ; en perspective la distance se déduit de la taille (`size / tan(fov/2)`). Réglages de la scène actuels : ortho, pitch 67.1, `minSize` 5, `maxSize` 7, `puckWeight` 0.3.
- **Profils** (`CameraProfile`, asset, `Assets/Data/Camera`) : `CameraProfileData` = tous les réglages (floats avec `[Tuning]`, bools), mélangeables (`Blend` : moyenne pondérée, vote pour les bools). Presets fournis par `RaccoonStrikersSetup.CreateCameraProfiles` : **Strikers** (perspective, pitch 42, suit le palet avec avance, zoome), **Boomerang Fu** (fixe, toute l'arène, pitch 62), **Brawl Stars** (zoom fixe, pitch 57, suit de près) et **Mélange** (reçoit les mélanges, `mixWeights` par preset). Valeurs de départ à affiner en jeu.
- `CameraTuningController` (sur la caméra) : entrées = caméra de la scène (capturée au `Start`, après l'Awake de MatchCamera) + presets + mélange. **F4** profil suivant, **F3** panneau IMGUI (à droite, le panneau physique est à gauche) : boutons de profil, sliders de mélange (bouger un poids recalcule le profil Mélange et l'active ; « Partir de ce profil » copie le profil actif dedans), puis tous les réglages. Sauvegarde JSON dans `persistentDataPath/Reglages camera/<profil>.json`, rechargée dans un build (même logique que la physique ; dans l'éditeur les modifs restent dans l'asset). Inspecteur d'un profil : « Reprendre la caméra de la scène », « Voir dans la scène » (hors jeu), « Importer un JSON ».

### Juiciness — `GameEvents` → `GameFeelController`
Le gameplay lève des `GameEvents` et ne connaît pas les effets. Le `GameFeelController` (objet `GameFeel` de la scène) réagit par impact (`ImpactFeel` : hitstop, shake, `UnityEvent` pour brancher Feel/sons) :
- frappe (faible → forte selon la charge), dash-shoot, pinch, arrêt ; rebond (selon la vitesse d'impact) ; dash ; KO ; but (hitstop + ralenti + focus caméra + punch du score) ; fin de match.
- Effets : hauteur minimale `minFxHeight` (le sol et le centre du palet sont à y = 0). Dash et KO suivent le joueur **en position seulement** (`FxFollow`, pas de rotation : le KO fait tourner le joueur), durée bornée (`followFxMaxLifetime`). Les effets continus suivent leur ancre et s'effacent en `loopFadeOut` quand ils s'arrêtent.
- Particules : `FxLibrary` = un emplacement par `FxEvent` (ponctuels) et par `FxLoop` (continus : palet rapide, charge, glissade). Position via les `FxAnchor` des prefabs (`FX_Feet`, `FX_Head`, `FX_Tail`, `FX_Center`, `FX_GoalMouth`), repli sur la position de l'objet.
- Garde-fous : un seul événement « stop » par 0.3 s (plusieurs joueurs qui chargent font alterner l'état du palet), pas de hitstop en rafale (`minTimeBetweenHitstops`).

### Réglages physiques — `PhysicsTuning` (config) + `PhysicsTuningController` (scène)
But : tweaker la physique **sans modifier le code de la physique ni les prefabs**.
- `PhysicsTuning` (ScriptableObject, Create > Raccoon Strikers > Réglages physiques) : 31 réglages (`TunableFloat` = case `enabled` + `value`, libellé et bornes via `[Tuning]`) : joueur (déplacement, tir, dash, glissade, straff), zones de détection, palet, fréquence physique. **Cochée** = la valeur de la config remplace celle d'origine ; **décochée** = valeur d'origine. Tout décoché = jeu strictement inchangé.
- Application : chaque objet crée ses `TuningBinding` dans `Awake` (nom du réglage, getter, setter) qui mémorisent la valeur d'origine de **cette instance** (prefab + surcharges de scène), puis réapplique à chaque `PhysicsTuning.Changed` (config changée, valeur modifiée dans l'inspecteur ou le panneau). Un binding n'écrit rien si la valeur ne change pas. Les objets créés en cours de partie (bots, joueurs qui rejoignent) reçoivent les réglages dans `OnEnable`.
- Ajouter un réglage : un champ `TunableFloat` + `[Tuning]` dans `PhysicsTuning`, un `TuningBinding` dans le `CreateTuningBindings()` du composant concerné (`nameof(PhysicsTuning.x)`). Une constante en dur devient un `[SerializeField]` avec **la même valeur** (ex. `chargingMoveFactor` 0.2, `turnSpeed` 20, `stopBrake` 30).
- Configs fournies (`Assets/Data/Physics`, champ `description` = ce qu'on teste) : Defaut (rien de coché), Exemple_Nerveux, et 5 à tester : Glace (bandes), Lourde (charge), Reception (zones +40 %), Banane (courbe tardive), Flipper (KO fréquents). Définies dans `RaccoonStrikersSetup.PhysicsPresets()`.
- `PhysicsTuningController` (objet `PhysicsTuning` de la scène) : `activeConfig` (changeable en jeu, `SetConfig`), `presets` (liste pour basculer, c'est elle qu'un build embarque et que le menu d'avant-match propose ; avec `includeAllProjectConfigs` elle suit toutes les configs du projet, sauvegarder la scène), fréquence physique (`Time.fixedDeltaTime` restauré à la sortie). En jeu : **F1 ou ²** panneau IMGUI (sur portable F1 demande souvent Fn), **F2** config suivante.
- Sauvegarde en jeu : bouton du panneau → JSON dans `Application.persistentDataPath/Reglages physiques/<config>.json` (`%USERPROFILE%\AppData\LocalLow\Blace Games\Racoon Strikers\`). Un **build** recharge ces JSON au lancement (dans l'éditeur, l'asset fait foi). « Annuler les modifs » revient aux valeurs du lancement. Inspecteur d'une config : « Importer un JSON » pour rapatrier des réglages trouvés en jouant.
- Inspecteur d'une config : boutons Tout cocher / Tout décocher / Lire les valeurs d'origine (jeu en cours, sinon scène ouverte, sinon prefabs) / Activer. Les modifs faites en Play mode **restent dans l'asset**.
- Validé en Play mode (batch) : config tout décochée = 31 valeurs identiques au bit près ; cocher applique en direct à tous les joueurs (y compris arrivés ensuite) ; tout décocher restaure tout, pas physique compris ; F2 enchaîne les presets.

### Maps — générateur, vérification, équité (menu "Raccoon Strikers")
- **Générateur d'arène** (`ArenaGeneratorWindow`) : formats 1v1 / 2v2 / 1v1v1 / 1v1v1v1, polygone à 2N côtés alternant côtés de but et coins (angles égaux : rectangle, hexagone, octogone → symétrie par construction, pas de coin aigu), murs, buts avec fond, zones interdites devant les buts (barre de la largeur du but, à cheval sur la ligne de but) et séparations des zones (collider invisible + ligne peinte au sol), points d'apparition, palet (reprend les réglages du palet de l'arène jouée), `ArenaDefinition`, `MatchController` (mode via `RaccoonStrikersSetup.EnsureMode`). Sortie : `Assets/Data/Arenas/<nom>.prefab` (+ `Meshes/`), ajouté à la liste de l'ArenaLoader de la scène ouverte. Régénérer reconstruit dans la racine du prefab existant (les références vers lui tiennent) mais **écrase les retouches** : les Arene_* ont des délimiteurs retouchés à la main.
- **Vérifier les arènes** (`MapValidator`) : prefabs sélectionnés dans le Project, sinon arène posée + liste de l'ArenaLoader ; un prefab est instancié dans une scène de prévisualisation (requêtes via son `PhysicsScene`). Contrôles : MatchController et palet, un but trigger par équipe, points d'apparition, Puck Spawn, symétrie (distances, largeurs, angles), confinement (une équipe ne peut pas aller devant un autre but), murs étanches (72 rayons avec les collisions du palet), coins aigus, cadrage caméra ; plus la scène de jeu (liste, HUD, objets d'arène hors arène, ancien câblage).
- **Simulation d'équité** (`FairnessSimulation`) : joue une arène (choisie dans la fenêtre, par défaut celle de l'ArenaLoader) en bots identiques, accéléré, sans GameFeel ; compare buts encaissés (test binomial), temps du palet par zone, KO, palet coincé/sorti ; rapport dans `Rapports/`. Batch : `-executeMethod Assets.Scripts.EditorTools.FairnessSimulation.RunBatch` avec `RS_FAIRNESS_SCENE`, `RS_FAIRNESS_ARENA` (nom du prefab), `RS_FAIRNESS_MINUTES`, `RS_FAIRNESS_SPEED`. Les 4 arènes générées sortent équilibrées sur 8 min.

### Build
- Société « Blace Games » : log du build dans `%USERPROFILE%\AppData\LocalLow\Blace Games\Racoon Strikers\Player.log`, build dans `build/`.
- `DisplayBootstrap` cale la fenêtre plein écran sur l'écran où elle s'ouvre (3 écrans de tailles / mises à l'échelle différentes chez l'utilisateur ; Unity réapplique sinon la résolution mémorisée).

### Tags / layers
Tags utilisés par le code : `Puck`. Layers custom : `Ignore Puck` (6), `Puck` (7), `Player` (8), `PlayerDelimiter` (9, ne collisionne qu'avec les joueurs).

## Travailler sur ce projet

- **Scènes et prefabs (`.unity`, `.prefab`, `.asset`) sont du YAML Unity** : ne pas les éditer à la main. Modifier le C#, et pour le câblage passer par l'éditeur ou par un script d'éditeur (cf. `RaccoonStrikersSetup`, idempotent, lançable en batch). Utiliser `[FormerlySerializedAs]` quand on renomme un champ sérialisé.
- Tout nouveau fichier dans `Assets/` a besoin d'un `.meta` : laisser Unity le générer (ouvrir le projet ou lancer un batch) et le committer.
- Pas de tests, pas d'asmdef : tout compile dans `Assembly-CSharp` (`Assembly-CSharp-Editor` pour `Editor/`).
- **Vérifier la compilation sans l'éditeur** : les `.csproj` générés par Unity sont périmés (analyzer VS Code absent, fichiers manquants, nouveaux scripts non listés). Utiliser un fichier `.targets` qui retire les `Analyzer` / `Compile` inexistants et ajoute `Assets\Scripts\**\*.cs` (Editor dans le projet Editor), passé via `dotnet build Assembly-CSharp-Editor.csproj -p:CustomAfterMicrosoftCommonTargets=<fichier>`. Sortie dans `Temp/` (gitignoré).
- **Vérifier le code d'un build** : même principe avec un `.targets` qui retire `UNITY_EDITOR` des `DefineConstants` et ajoute `UNITY_STANDALONE;UNITY_STANDALONE_WIN` (compile les `#if !UNITY_EDITOR`).
- **Lancer Unity en batch** (éditeur fermé sinon le projet est verrouillé) : `"C:\Program Files\Unity\Hub\Editor\6000.3.6f1\Editor\Unity.exe" -batchmode -quit -projectPath . -executeMethod <Classe.Méthode> -logFile <log>`. Ex. `Assets.Scripts.EditorTools.RaccoonStrikersSetup.SetupSampleSceneBatch`. Pour tester en jeu sans humain : un script d'éditeur `[InitializeOnLoad]` qui fait `EditorApplication.EnterPlaymode()`, ajoute un `BotController` aux joueurs humains, écoute les `GameEvents` puis `EditorApplication.Exit(code)` (sans `-quit`).
- **Éditeur Unity ouvert** (l'utilisateur travaille souvent avec) : le projet est verrouillé pour le batch et la scène peut avoir des modifs non sauvegardées → ne pas toucher aux `.unity`/`.prefab` sur disque. Pour tester quand même : copier le projet (`robocopy ... /E /MT:16 /XD Temp Logs obj UserSettings .git`, Library incluse pour éviter le réimport) dans le scratchpad, l'ouvrir via une **jonction à chemin court** (`mklink /J %LOCALAPPDATA%\Temp\rsc <copie>`, sinon les chemins de `Library/PackageCache` dépassent 260 caractères), lancer le batch dessus, puis supprimer jonction (`rmdir`) et copie. Le log de l'éditeur de l'utilisateur (`%LOCALAPPDATA%\Unity\Editor\Editor.log`) montre ses compilations et erreurs en jeu.
- Unity régénère `Racoon Strikers.slnx` (versionné) : annuler ce changement s'il apparaît (pas pendant que l'éditeur est ouvert, il le réécrit).
- API Unity 6 : `linearVelocity` / `angularDamping` (pas `velocity` / `angularDrag`).
- Commits : messages courts, en français/anglais informel comme l'historique existant.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using Assets.Scripts.Bot;
using Assets.Scripts.CameraRig;
using Assets.Scripts.Juice;
using Assets.Scripts.Match;
using Assets.Scripts.Tuning;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Assets.Scripts.EditorTools
{
    /// <summary>
    /// Menu "Raccoon Strikers" : crée les assets par défaut et branche les nouveaux systèmes
    /// (caméra, juiciness, ancres FX) sans modifier les fichiers de scène/prefab à la main.
    /// Chaque commande est idempotente : elle ne remplace pas ce qui existe déjà.
    /// </summary>
    public static class RaccoonStrikersSetup
    {
        private const string DataRoot = "Assets/Data";
        private const string ModesFolder = DataRoot + "/Modes";
        private const string BotsFolder = DataRoot + "/Bots";
        private const string FxFolder = DataRoot + "/FX";
        private const string FxLibraryPath = FxFolder + "/FxLibrary_Default.asset";
        private const string PhysicsFolder = DataRoot + "/Physics";
        private const string DefaultPhysicsPath = PhysicsFolder + "/Physique_Defaut.asset";
        private const string CameraFolder = DataRoot + "/Camera";
        private static readonly string[] CameraPresetPaths =
        {
            CameraFolder + "/Camera_Strikers.asset", CameraFolder + "/Camera_BoomerangFu.asset", CameraFolder + "/Camera_BrawlStars.asset",
            CameraFolder + "/Camera_Impasse.asset",
        };
        private const string CameraMixPath = CameraFolder + "/Camera_Melange.asset";
        private const string EtfxRoot = "Assets/Epic Toon FX/Prefabs/";

        private const string PlayerPrefabPath = "Assets/3D/prefab/Player.prefab";
        private const string PuckPrefabPath = "Assets/3D/prefab/Puck.prefab";
        private const string GoalPrefabPath = "Assets/3D/prefab/Goal.prefab";

        [MenuItem("Raccoon Strikers/Tout configurer (assets + scène + ancres FX)", priority = 0)]
        public static void SetupAll()
        {
            CreateDefaultAssets();
            CreatePhysicsTunings();
            CreateCameraProfiles();
            AddFxAnchorsToPrefabs();
            SetupOpenScene();
        }

        /// <summary>
        /// Ligne de commande : Unity.exe -batchmode -quit -projectPath . -executeMethod Assets.Scripts.EditorTools.RaccoonStrikersSetup.SetupSampleSceneBatch
        /// </summary>
        public static void SetupSampleSceneBatch()
        {
            // Scène ouverte d'abord : les valeurs d'origine des réglages physiques sont lues sur ses objets
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
            CreateDefaultAssets();
            CreatePhysicsTunings();
            CreateCameraProfiles();
            AddFxAnchorsToPrefabs();
            SetupOpenScene();
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Raccoon Strikers/1. Créer les assets par défaut", priority = 20)]
        public static void CreateDefaultAssets()
        {
            EnsureFolder(ModesFolder);
            EnsureFolder(BotsFolder);
            EnsureFolder(FxFolder);

            var blue = new TeamDefinition("Bleus", new Color(0.25f, 0.55f, 1f), 1);
            var red = new TeamDefinition("Rouges", new Color(1f, 0.35f, 0.3f), 1);
            var green = new TeamDefinition("Verts", new Color(0.35f, 0.85f, 0.35f), 1);
            var yellow = new TeamDefinition("Jaunes", new Color(1f, 0.85f, 0.2f), 1);

            CreateMode("Mode_1v1", "1v1", WinCondition.ScoreLimit, Teams(blue, red, 1));
            CreateMode("Mode_2v2", "2v2", WinCondition.ScoreLimit, Teams(blue, red, 2));
            CreateMode("Mode_1v1_Chrono", "1v1 chrono (3 min)", WinCondition.TimeLimit, Teams(blue, red, 1));
            CreateMode("Mode_1v1v1v1", "1v1v1v1 (map 4 buts)", WinCondition.ScoreLimit,
                new List<TeamDefinition> { Copy(blue, 1), Copy(red, 1), Copy(green, 1), Copy(yellow, 1) });

            foreach (BotLevel level in System.Enum.GetValues(typeof(BotLevel)))
            {
                string path = $"{BotsFolder}/Bot_{level}.asset";
                if (AssetDatabase.LoadAssetAtPath<BotDifficulty>(path) != null) continue;
                AssetDatabase.CreateAsset(BotDifficulty.CreatePreset(level), path);
            }

            CreateDefaultFxLibrary();
            EnsureItemFx();

            AssetDatabase.SaveAssets();
            Debug.Log($"[Raccoon Strikers] Assets par défaut prêts dans {DataRoot}");
        }

        [MenuItem("Raccoon Strikers/2. Ajouter les ancres FX aux prefabs", priority = 21)]
        public static void AddFxAnchorsToPrefabs()
        {
            // Positions en espace local de la racine (le joueur regarde selon +X, la queue est derrière)
            AddAnchors(PlayerPrefabPath, new (string, FxAnchorPoint, Vector3)[]
            {
                ("FX_Feet", FxAnchorPoint.Feet, new Vector3(0f, -0.5f, 0f)),
                ("FX_Head", FxAnchorPoint.Head, new Vector3(0f, 0.5f, 0f)),
                ("FX_Tail", FxAnchorPoint.Tail, new Vector3(-1.9f, -0.14f, 0f)),
            });
            AddAnchors(PuckPrefabPath, new[] { ("FX_Center", FxAnchorPoint.Center, Vector3.zero) });
            AddAnchors(GoalPrefabPath, new[] { ("FX_GoalMouth", FxAnchorPoint.GoalMouth, Vector3.zero) });
            Debug.Log("[Raccoon Strikers] Ancres FX ajoutées (enfants FX_* des prefabs Player, Puck, Goal). Ajustez leur position dans les prefabs.");
        }

        [MenuItem("Raccoon Strikers/4. Créer les réglages physiques", priority = 23)]
        public static void CreatePhysicsTunings()
        {
            EnsureFolder(PhysicsFolder);
            var origins = PhysicsTuningOrigins.Collect();
            foreach (var preset in PhysicsPresets()) CreatePhysicsTuning(preset, origins);

            AssetDatabase.SaveAssets();
            Debug.Log($"[Raccoon Strikers] Réglages physiques prêts dans {PhysicsFolder}");
        }

        /// <summary>
        /// Config à créer : lignes non citées = valeurs d'origine du jeu, décochées.
        /// Lignes citées = cochées, avec une valeur absolue ou un multiplicateur de la valeur d'origine.
        /// </summary>
        private sealed class PhysicsPreset
        {
            public string FileName;
            public string Description;
            public Dictionary<string, float> Values = new();
            public Dictionary<string, float> Multipliers = new();
            public string Path => $"{PhysicsFolder}/{FileName}.asset";
        }

        /// <summary>Configs fournies, dans l'ordre de la liste du PhysicsTuningController (F2)</summary>
        private static List<PhysicsPreset> PhysicsPresets() => new()
        {
            new PhysicsPreset
            {
                FileName = "Physique_Defaut",
                Description = "Référence : la physique actuelle du jeu, rien n'est modifié. Revenir ici pour comparer.",
            },
            new PhysicsPreset
            {
                FileName = "Physique_Exemple_Nerveux",
                Description = "Exemple : joueurs plus rapides et plus vifs, dash plus fréquent, palet un peu plus rapide.",
                Multipliers =
                {
                    [nameof(PhysicsTuning.moveSpeed)] = 1.2f,
                    [nameof(PhysicsTuning.turnSpeed)] = 1.5f,
                    [nameof(PhysicsTuning.dashCooldown)] = 0.66f,
                    [nameof(PhysicsTuning.puckMinSpeed)] = 1.25f,
                },
            },
            new PhysicsPreset
            {
                FileName = "Physique_Glace",
                Description = "Patinoire : le palet perd 4× moins de vitesse et traverse le terrain en rebondissant (KO seulement au-dessus de 24 pour compenser). Glissades plus longues.\n" +
                              "À observer : tirs par la bande, lisibilité des trajectoires, la défense tient-elle ?",
                Values =
                {
                    [nameof(PhysicsTuning.puckFriction)] = 0.995f,
                    [nameof(PhysicsTuning.puckEjectionSpeed)] = 24f,
                    [nameof(PhysicsTuning.glideFriction)] = 0.25f,
                    [nameof(PhysicsTuning.glideTime)] = 1.4f,
                },
            },
            new PhysicsPreset
            {
                FileName = "Physique_Lourde",
                Description = "Palet lourd : lent (5), freine vite. Un tap ne fait presque rien, une charge complète (1 s) part fort mais s'essouffle avant l'autre bout du terrain.\n" +
                              "À observer : jeu plus posé, importance du placement et de la charge, les buts de loin sont-ils encore possibles ?",
                Values =
                {
                    [nameof(PhysicsTuning.puckMinSpeed)] = 5f,
                    [nameof(PhysicsTuning.puckFriction)] = 0.97f,
                    [nameof(PhysicsTuning.puckEjectionSpeed)] = 15f,
                    [nameof(PhysicsTuning.shootMinPower)] = 3f,
                    [nameof(PhysicsTuning.shootMaxPower)] = 7.5f,
                    [nameof(PhysicsTuning.maxChargeTime)] = 1f,
                },
            },
            new PhysicsPreset
            {
                FileName = "Physique_Reception",
                Description = "Grande portée : zones d'arrêt et de frappe ~40 % plus grandes, palet stoppé plus net. Le palet se contrôle beaucoup plus facilement.\n" +
                              "À observer : plus de possession et de tirs visés ? Plus accessible aux débutants, mais reste-t-il du skill ? (les cercles au sol ne suivent pas)",
                Values =
                {
                    [nameof(PhysicsTuning.stopZoneRadius)] = 1.2f,
                    [nameof(PhysicsTuning.shootZoneRadius)] = 3.2f,
                    [nameof(PhysicsTuning.shootZoneExpandedRadius)] = 4.2f,
                    [nameof(PhysicsTuning.dashShootZoneRadius)] = 2f,
                    [nameof(PhysicsTuning.puckStopBrake)] = 45f,
                },
            },
            new PhysicsPreset
            {
                FileName = "Physique_Banane",
                Description = "Effet banane : la courbe se fait 2× plus lentement et le palet garde sa vitesse. Il part droit puis tourne tard, sur toute la longueur du terrain.\n" +
                              "À observer : tirs enroulés qui trompent le défenseur ? La courbe reste-t-elle lisible ? (l'aperçu de trajectoire ignore la friction)",
                Values =
                {
                    [nameof(PhysicsTuning.puckSwerveStrength)] = 0.5f,
                    [nameof(PhysicsTuning.puckFriction)] = 0.99f,
                },
            },
            new PhysicsPreset
            {
                FileName = "Physique_Flipper",
                Description = "Chaos : palet plus rapide (9), KO dès 13 au lieu de 18, tirs et dashs qui s'enchaînent.\n" +
                              "À observer : fun en 2v2 / à 4 ou juste frustrant ? Temps passé KO ? À comparer avec Physique_Defaut.",
                Values =
                {
                    [nameof(PhysicsTuning.puckMinSpeed)] = 9f,
                    [nameof(PhysicsTuning.puckEjectionSpeed)] = 13f,
                    [nameof(PhysicsTuning.shootCooldown)] = 0.3f,
                    [nameof(PhysicsTuning.dashCooldown)] = 0.2f,
                },
            },
        };

        private static void CreatePhysicsTuning(PhysicsPreset preset, Dictionary<string, float> origins)
        {
            if (AssetDatabase.LoadAssetAtPath<PhysicsTuning>(preset.Path) != null) return;

            var tuning = ScriptableObject.CreateInstance<PhysicsTuning>();
            tuning.description = preset.Description;
            foreach (var field in PhysicsTuning.Fields)
            {
                var value = field.Get(tuning);
                if (origins.TryGetValue(field.Name, out float origin)) value.value = origin;
                if (preset.Multipliers.TryGetValue(field.Name, out float multiplier))
                {
                    value.value = Mathf.Round(value.value * multiplier * 100f) / 100f;
                    value.enabled = true;
                }
                if (preset.Values.TryGetValue(field.Name, out float absolute))
                {
                    value.value = absolute;
                    value.enabled = true;
                }
                field.Set(tuning, value);
            }
            AssetDatabase.CreateAsset(tuning, preset.Path);
        }
        #region Profils de caméra
        [MenuItem("Raccoon Strikers/5. Créer les profils de caméra", priority = 24)]
        public static void CreateCameraProfiles()
        {
            EnsureFolder(CameraFolder);
            CreateCameraProfile(CameraPresetPaths[0], "Strikers",
                "Caméra de télé façon Mario Strikers : perspective marquée, vue de côté assez basse, suit le palet avec un peu d'avance et zoome sur l'action.",
                new CameraProfileData
                {
                    pitch = 42f, yaw = 0f, orthographic = false, fieldOfView = 42f, puckWeight = 0.6f, padding = 2.5f, minSize = 4.5f, maxSize = 8f,
                    lookAhead = 0.3f, arenaAnchor = 0f, arenaZoom = 0f, zoomOutToArena = true, followSmoothTime = 0.2f, zoomSmoothTime = 0.5f,
                });
            CreateCameraProfile(CameraPresetPaths[1], "Boomerang Fu",
                "Caméra fixe façon Boomerang Fu : toute l'arène à l'écran, légère perspective, elle ne bouge pas.",
                new CameraProfileData
                {
                    pitch = 62f, yaw = 0f, orthographic = false, fieldOfView = 50f, puckWeight = 0.5f, padding = 2f, minSize = 5f, maxSize = 9f,
                    lookAhead = 0f, arenaAnchor = 1f, arenaZoom = 1f, zoomOutToArena = true, followSmoothTime = 0.3f, zoomSmoothTime = 0.5f,
                });
            CreateCameraProfile(CameraPresetPaths[2], "Brawl Stars",
                "Caméra façon Brawl Stars : zoom fixe, vue plongeante en perspective, suit l'action de près, l'arène dépasse de l'écran.",
                new CameraProfileData
                {
                    pitch = 57f, yaw = 0f, orthographic = false, fieldOfView = 38f, puckWeight = 0.45f, padding = 2f, minSize = 5.5f, maxSize = 5.5f,
                    lookAhead = 0.15f, arenaAnchor = 0f, arenaZoom = 0f, zoomOutToArena = false, followSmoothTime = 0.15f, zoomSmoothTime = 0.3f,
                });
            CreateCameraProfile(CameraPresetPaths[3], "Impasse",
                "Vue de la map Impasse : plongée en perspective, presque centrée sur le terrain, zoom proche du max ; on voit la rue autour des blocs.",
                new CameraProfileData
                {
                    pitch = 58f, yaw = 0f, orthographic = false, fieldOfView = 55f, puckWeight = 0.4f, padding = 2.5f, minSize = 7.4f, maxSize = 8.0f,
                    lookAhead = 0.1f, arenaAnchor = 0.85f, arenaZoom = 0.6f, zoomOutToArena = false, followSmoothTime = 0.3f, zoomSmoothTime = 0.5f,
                    clampToBounds = false,
                });

            if (AssetDatabase.LoadAssetAtPath<CameraProfile>(CameraMixPath) == null)
            {
                var presets = CameraPresetPaths.Select(AssetDatabase.LoadAssetAtPath<CameraProfile>).Where(p => p != null).ToList();
                var weights = presets.Select(_ => 1f / presets.Count).ToList();
                var mix = CreateCameraProfile(CameraMixPath, "Mélange",
                    "Mélange des caméras de référence : les sliders du panneau (F3) dosent chaque preset, les autres réglages affinent le résultat.",
                    CameraProfileData.Blend(presets.Select(p => p.data).ToList(), weights));
                mix.mixWeights = weights;
                EditorUtility.SetDirty(mix);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[Raccoon Strikers] Profils de caméra prêts dans {CameraFolder}");
        }

        private static CameraProfile CreateCameraProfile(string path, string displayName, string description, CameraProfileData data)
        {
            var existing = AssetDatabase.LoadAssetAtPath<CameraProfile>(path);
            if (existing != null) return existing;

            var profile = ScriptableObject.CreateInstance<CameraProfile>();
            profile.displayName = displayName;
            profile.description = description;
            profile.data = data;
            AssetDatabase.CreateAsset(profile, path);
            return profile;
        }
        #endregion

        [MenuItem("Raccoon Strikers/3. Configurer la scène ouverte", priority = 22)]
        public static void SetupOpenScene()
        {
            var camera = Camera.main;
            if (camera == null) Debug.LogWarning("[Raccoon Strikers] Pas de caméra taguée MainCamera dans la scène.");
            else
            {
                if (camera.GetComponent<MatchCamera>() == null) Undo.AddComponent<MatchCamera>(camera.gameObject);
                var cameraTuning = camera.GetComponent<CameraTuningController>();
                if (cameraTuning == null) cameraTuning = Undo.AddComponent<CameraTuningController>(camera.gameObject);
                AddMissingToList(cameraTuning, "presets", CameraPresetPaths.Select(p => (Object)AssetDatabase.LoadAssetAtPath<CameraProfile>(p)));
                AssignIfEmpty(cameraTuning, "mixProfile", AssetDatabase.LoadAssetAtPath<CameraProfile>(CameraMixPath));
            }

            var feel = Object.FindAnyObjectByType<GameFeelController>();
            if (feel == null)
            {
                var go = new GameObject("GameFeel");
                Undo.RegisterCreatedObjectUndo(go, "Create GameFeel");
                feel = Undo.AddComponent<GameFeelController>(go);
            }
            AssignIfEmpty(feel, "fxLibrary", AssetDatabase.LoadAssetAtPath<FxLibrary>(FxLibraryPath));

            // Arènes : ancien MatchController de scène converti, puis liste complétée avec les arènes du projet
            var scene = EditorSceneManager.GetActiveScene();
            foreach (var line in ArenaMigration.Migrate(scene, out _)) Debug.Log($"[Raccoon Strikers] {line}");
            var loader = Object.FindAnyObjectByType<ArenaLoader>();
            if (loader == null && Object.FindAnyObjectByType<ArenaDefinition>() == null)
            {
                var go = new GameObject("Arenes");
                Undo.RegisterCreatedObjectUndo(go, "Create ArenaLoader");
                loader = Undo.AddComponent<ArenaLoader>(go);
            }
            if (loader != null) AddMissingToList(loader, "arenas", ArenaTools.ProjectArenas().Where(a => a.GetComponent<MatchController>() != null));
            if (Object.FindAnyObjectByType<MatchHud>() == null)
                Debug.LogWarning("[Raccoon Strikers] Pas de MatchHud dans la scène : ajoutez-le (sur le Canvas par exemple) pour afficher les scores et les messages.");
            if (Object.FindAnyObjectByType<MatchMenu>() == null)
            {
                var go = new GameObject("Menu");
                Undo.RegisterCreatedObjectUndo(go, "Create MatchMenu");
                Undo.AddComponent<MatchMenu>(go);
            }

            var tuningController = Object.FindAnyObjectByType<PhysicsTuningController>();
            if (tuningController == null)
            {
                var go = new GameObject("PhysicsTuning");
                Undo.RegisterCreatedObjectUndo(go, "Create PhysicsTuning");
                tuningController = Undo.AddComponent<PhysicsTuningController>(go);
            }
            var defaultPhysics = AssetDatabase.LoadAssetAtPath<PhysicsTuning>(DefaultPhysicsPath);
            AssignIfEmpty(tuningController, "activeConfig", defaultPhysics);
            AddMissingToList(tuningController, "presets", PhysicsPresets().Select(p => (Object)AssetDatabase.LoadAssetAtPath<PhysicsTuning>(p.Path)));

            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("[Raccoon Strikers] Scène configurée (MatchCamera + profils de caméra, GameFeel, PhysicsTuning, liste des arènes, menu d'avant-match). Pensez à sauvegarder la scène.");
        }

        #region Modes
        private static readonly (string name, Color color)[] TeamPalette =
        {
            ("Bleus", new Color(0.25f, 0.55f, 1f)),
            ("Rouges", new Color(1f, 0.35f, 0.3f)),
            ("Verts", new Color(0.35f, 0.85f, 0.35f)),
            ("Jaunes", new Color(1f, 0.85f, 0.2f)),
            ("Violets", new Color(0.7f, 0.4f, 1f)),
            ("Oranges", new Color(1f, 0.6f, 0.2f)),
        };

        /// <summary>Mode "premier à X" pour N équipes de P joueurs : réutilise un mode identique de Assets/Data/Modes, sinon le crée</summary>
        public static GameModeConfig EnsureMode(int teamCount, int playersPerTeam)
        {
            EnsureFolder(ModesFolder);
            foreach (var guid in AssetDatabase.FindAssets("t:" + nameof(GameModeConfig), new[] { ModesFolder }))
            {
                var mode = AssetDatabase.LoadAssetAtPath<GameModeConfig>(AssetDatabase.GUIDToAssetPath(guid));
                if (mode != null && mode.winCondition == WinCondition.ScoreLimit && mode.teams.Count == teamCount && mode.teams.All(team => team.playerCount == playersPerTeam))
                    return mode;
            }

            string label = string.Join("v", Enumerable.Repeat(playersPerTeam, teamCount));
            var created = ScriptableObject.CreateInstance<GameModeConfig>();
            created.displayName = label;
            created.winCondition = WinCondition.ScoreLimit;
            created.teams = Enumerable.Range(0, teamCount)
                .Select(i => new TeamDefinition(TeamPalette[i % TeamPalette.Length].name, TeamPalette[i % TeamPalette.Length].color, playersPerTeam))
                .ToList();
            AssetDatabase.CreateAsset(created, $"{ModesFolder}/Mode_{label}.asset");
            AssetDatabase.SaveAssets();
            Debug.Log($"[Raccoon Strikers] Mode créé : {ModesFolder}/Mode_{label}.asset");
            return created;
        }

        private static List<TeamDefinition> Teams(TeamDefinition a, TeamDefinition b, int playersPerTeam) =>
            new() { Copy(a, playersPerTeam), Copy(b, playersPerTeam) };

        private static TeamDefinition Copy(TeamDefinition team, int players) => new(team.name, team.color, players);

        private static void CreateMode(string fileName, string displayName, WinCondition winCondition, List<TeamDefinition> teams)
        {
            string path = $"{ModesFolder}/{fileName}.asset";
            if (AssetDatabase.LoadAssetAtPath<GameModeConfig>(path) != null) return;

            var mode = ScriptableObject.CreateInstance<GameModeConfig>();
            mode.displayName = displayName;
            mode.teams = teams;
            mode.winCondition = winCondition;
            AssetDatabase.CreateAsset(mode, path);
        }
        #endregion

        #region FX
        private static void CreateDefaultFxLibrary()
        {
            var existing = AssetDatabase.LoadAssetAtPath<FxLibrary>(FxLibraryPath);
            if (existing != null)
            {
                // Bibliothèque déjà là (retouchée à la main) : seuls les emplacements ajoutés depuis reçoivent leur effet, s'ils sont vides
                existing.EnsureAllSlots();
                if (existing.Get(FxEvent.PlayerHit).prefabs.Count == 0)
                {
                    SetEvent(existing, FxEvent.PlayerHit, "Combat/Brawling/Soft/Radial/SoftRadialPunchLight");
                    EditorUtility.SetDirty(existing);
                }
                return;
            }

            var library = ScriptableObject.CreateInstance<FxLibrary>();
            library.EnsureAllSlots();

            SetEvent(library, FxEvent.PuckShoot, "Combat/Brawling/Toon/Directional/ToonPunchMedium");
            SetEvent(library, FxEvent.PuckShootCharged, "Combat/Brawling/Toon/Directional/ToonPunchExtreme", "Combat/Explosions (Text)/Pow");
            SetEvent(library, FxEvent.PuckDashShoot, "Combat/Brawling/Toon/Directional/ToonPunchHeavy");
            SetEvent(library, FxEvent.PuckPinch, "Interactive/Sparkle/TinySparkle");
            SetEvent(library, FxEvent.PuckStop, "Combat/Brawling/Toon/Radial/ToonRadialPunchLight");
            SetEvent(library, FxEvent.PuckBounce, "Combat/Explosions (Misc)/HitDustExplosion");
            SetEvent(library, FxEvent.PlayerDash, "Environment/Smoke/White/SmokeBurstWhiteSoft");
            SetEvent(library, FxEvent.PlayerKnockOut, "Combat/Explosions (Misc)/StunStarExplosion", "Combat/Explosions (Text)/Bang");
            SetEvent(library, FxEvent.PlayerHit, "Combat/Brawling/Soft/Radial/SoftRadialPunchLight");
            SetEvent(library, FxEvent.Goal, "Environment/Confetti/Blast/ConfettiBlastRainbow", "Combat/Explosions (Text)/Boom");
            SetEvent(library, FxEvent.MatchWin, "Environment/Confetti/Shower/ConfettiShowerRainbow");

            SetLoop(library, FxLoop.PuckFast, "Environment/Smoke/White/SmokeWhiteSoftTrail");
            SetLoop(library, FxLoop.PlayerCharging, "Interactive/Sparkle/SparkleArea/SparkleAreaYellow");
            SetLoop(library, FxLoop.PlayerGliding, "Environment/Smoke/White/SmokeWhiteTrail");

            AssetDatabase.CreateAsset(library, FxLibraryPath);
        }

        /// <summary>Remplit les emplacements FX des objets s'ils sont vides (bibliothèque déjà créée : ne touche pas aux autres)</summary>
        public static void EnsureItemFx()
        {
            var library = AssetDatabase.LoadAssetAtPath<FxLibrary>(FxLibraryPath);
            if (library == null) return;
            library.EnsureAllSlots();
            void Fill(FxEvent fxEvent, bool align, params string[] paths)
            {
                var slot = library.Get(fxEvent);
                if (slot.prefabs.Count > 0) return;
                slot.alignToDirection = align;
                SetEvent(library, fxEvent, paths);
            }
            Fill(FxEvent.ItemExplosion, false, "Combat/Explosions/GrenadeExplosion/GrenadeExplosionFire", "Combat/Explosions (Misc)/FlashExplosionRadial", "Combat/Explosions (Text)/KaPow");
            Fill(FxEvent.PlayerEjected, false, "Combat/Brawling/Toon/Radial/ToonRadialPunchHeavy", "Combat/Explosions (Text)/Smack");
            Fill(FxEvent.PlayerVanish, false, "Environment/Smoke/White/SmokeBurstWhiteSoft", "Combat/Explosions (Text)/Poof");
            Fill(FxEvent.PlayerRespawn, false, "Combat/Explosions (Misc)/RespawnExplosion");
            Fill(FxEvent.CanWallHit, false, "Combat/Explosions (Misc)/HitDustExplosion");
            Fill(FxEvent.DecoyPoof, false, "Environment/Smoke/White/SmokeBurstWhiteSoft", "Combat/Explosions (Text)/Poof");
            Fill(FxEvent.ItemBounce, false, "Combat/Explosions (Misc)/HitDustExplosion");
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
        }

        private static void SetEvent(FxLibrary library, FxEvent fxEvent, params string[] prefabPaths)
        {
            var slot = library.Get(fxEvent);
            slot.prefabs.Clear();
            foreach (var path in prefabPaths)
            {
                var prefab = LoadEtfx(path);
                if (prefab != null) slot.prefabs.Add(prefab);
            }
        }

        private static void SetLoop(FxLibrary library, FxLoop loop, string prefabPath) => library.Get(loop).prefab = LoadEtfx(prefabPath);

        private static GameObject LoadEtfx(string relativePath)
        {
            string path = EtfxRoot + relativePath + ".prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) Debug.LogWarning($"[Raccoon Strikers] Prefab FX introuvable : {path}");
            return prefab;
        }
        #endregion

        #region Ancres
        private static void AddAnchors(string prefabPath, (string name, FxAnchorPoint point, Vector3 localPosition)[] anchors)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null)
            {
                Debug.LogWarning($"[Raccoon Strikers] Prefab introuvable : {prefabPath}");
                return;
            }

            using var scope = new PrefabUtility.EditPrefabContentsScope(prefabPath);
            var root = scope.prefabContentsRoot;
            foreach (var (name, point, localPosition) in anchors)
            {
                if (FxAnchor.Find(root.transform, point) != null) continue;

                var anchor = new GameObject(name);
                anchor.transform.SetParent(root.transform, false);
                anchor.transform.localPosition = localPosition;
                anchor.AddComponent<FxAnchor>().point = point;
            }
        }
        #endregion

        private static void AssignIfEmpty(Object target, string propertyName, Object value)
        {
            if (value == null) return;
            var serialized = new SerializedObject(target);
            var property = serialized.FindProperty(propertyName);
            if (property == null || property.objectReferenceValue != null) return;
            property.objectReferenceValue = value;
            serialized.ApplyModifiedProperties();
        }

        /// <summary>Ajoute à une liste sérialisée les éléments qui n'y sont pas encore (ordre conservé)</summary>
        internal static void AddMissingToList(Object target, string propertyName, IEnumerable<Object> values)
        {
            var serialized = new SerializedObject(target);
            var property = serialized.FindProperty(propertyName);
            if (property == null || !property.isArray) return;

            var existing = new HashSet<Object>();
            for (int i = 0; i < property.arraySize; i++) existing.Add(property.GetArrayElementAtIndex(i).objectReferenceValue);

            foreach (var value in values)
            {
                if (value == null || !existing.Add(value)) continue;
                property.InsertArrayElementAtIndex(property.arraySize);
                property.GetArrayElementAtIndex(property.arraySize - 1).objectReferenceValue = value;
            }
            serialized.ApplyModifiedProperties();
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}

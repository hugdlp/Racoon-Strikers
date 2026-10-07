using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Assets.Scripts.Bot;
using Assets.Scripts.Core;
using Assets.Scripts.Juice;
using Assets.Scripts.Match;
using Assets.Scripts.Player;
using Assets.Scripts.Puck;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Assets.Scripts.EditorTools
{
    /// <summary>
    /// Simulation d'équité : joue une arène (dans la scène ouverte) en bots contre bots (même niveau pour tous), en accéléré et sans effets,
    /// puis compare les équipes : buts encaissés, temps du palet dans chaque zone, KO, palet coincé ou sorti.
    /// Les bots étant identiques, un écart net entre équipes vient de la map.
    /// </summary>
    [InitializeOnLoad]
    public static class FairnessSimulation
    {
        [Serializable]
        public class Settings
        {
            public float minutes = 8f;
            public float speed = 4f;
            public BotLevel level = BotLevel.Normal;
            public bool exitEditorWhenDone;
        }

        [Serializable]
        public class TeamResult
        {
            public string name;
            public int scored;
            public int conceded;
            public int ownGoals;
            public int knockOuts;
            public float zoneSeconds;
        }

        [Serializable]
        public class Result
        {
            public string arena;
            public string mode;
            public string date;
            public string level;
            public float simulatedMinutes;
            public float realSeconds;
            public int goals;
            public int matchesFinished;
            public int stuckEvents;
            public int outOfBounds;
            public int errors;
            public bool stoppedEarly;
            public List<TeamResult> teams = new();
            public List<string> stuckPositions = new();
            public List<string> verdict = new();
            public string reportPath;
        }

        private const string RunningKey = "RS_FAIRNESS_RUNNING";
        private const string SettingsKey = "RS_FAIRNESS_SETTINGS";
        private const string ResultKey = "RS_FAIRNESS_RESULT";

        public static bool IsRunning => SessionState.GetBool(RunningKey, false);
        public static event Action Finished;

        public static Result LastResult
        {
            get
            {
                string json = SessionState.GetString(ResultKey, "");
                return string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<Result>(json);
            }
        }

        /// <summary>Avancement 0..1 pendant la simulation</summary>
        public static float Progress => _started && _settings != null ? Mathf.Clamp01((Time.time - _gameStart) / (_settings.minutes * 60f)) : 0f;

        private static bool _hooked;
        private static bool _started;
        private static bool _stopRequested;
        private static Settings _settings;
        private static Result _result;
        private static MatchController _match;
        private static float _gameStart;
        private static double _realStart;
        private static Vector3 _center;
        private static float _arenaRadius;
        private static Vector3 _stuckAnchor;
        private static float _stuckSince = -1f;
        private static bool _wasOutside;
        private static readonly HashSet<PlayerController> Configured = new();

        static FairnessSimulation()
        {
            if (IsRunning) Hook();
        }

        /// <param name="arena">Prefab d'arène à jouer à la place de celle choisie dans l'ArenaLoader (null = celle de la scène)</param>
        public static void Start(Settings settings, ArenaDefinition arena = null)
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogWarning("[Équité] Quitte le mode Play avant de lancer la simulation.");
                return;
            }
            if (arena != null && EditorUtility.IsPersistent(arena)) SessionState.SetString(ArenaLoader.EditorOverrideKey, AssetDatabase.GetAssetPath(arena));
            else SessionState.EraseString(ArenaLoader.EditorOverrideKey);
            SessionState.SetString(SettingsKey, JsonUtility.ToJson(settings));
            SessionState.EraseString(ResultKey);
            SessionState.SetBool(RunningKey, true);
            Hook();
            EditorApplication.EnterPlaymode();
        }

        /// <summary>Arrête la simulation en cours (résultat partiel)</summary>
        public static void Stop() => _stopRequested = true;

        /// <summary>
        /// Ligne de commande : -executeMethod Assets.Scripts.EditorTools.FairnessSimulation.RunBatch
        /// (variables d'environnement : RS_FAIRNESS_SCENE, RS_FAIRNESS_ARENA = nom ou chemin du prefab, RS_FAIRNESS_MINUTES, RS_FAIRNESS_SPEED)
        /// </summary>
        public static void RunBatch()
        {
            string scene = Environment.GetEnvironmentVariable("RS_FAIRNESS_SCENE");
            if (!string.IsNullOrEmpty(scene)) UnityEditor.SceneManagement.EditorSceneManager.OpenScene(scene);
            string arenaName = Environment.GetEnvironmentVariable("RS_FAIRNESS_ARENA");
            var arena = string.IsNullOrEmpty(arenaName) ? null
                : ArenaTools.ProjectArenas().FirstOrDefault(a => a.name == arenaName || AssetDatabase.GetAssetPath(a) == arenaName);
            if (!string.IsNullOrEmpty(arenaName) && arena == null) Debug.LogError($"[Équité] Arène introuvable : {arenaName}");
            var settings = new Settings { exitEditorWhenDone = true };
            if (float.TryParse(Environment.GetEnvironmentVariable("RS_FAIRNESS_MINUTES"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float minutes)) settings.minutes = minutes;
            if (float.TryParse(Environment.GetEnvironmentVariable("RS_FAIRNESS_SPEED"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float speed)) settings.speed = speed;
            Start(settings, arena);
        }

        private static void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        private static void Tick()
        {
            if (!IsRunning || !EditorApplication.isPlaying) return;
            if (!_started && !Begin()) return;

            Time.timeScale = _settings.speed;
            ConfigurePlayers();
            Sample();

            if (_stopRequested || Time.time - _gameStart >= _settings.minutes * 60f) Finish();
        }

        private static bool Begin()
        {
            _match = MatchController.Instance;
            if (_match == null) return false;

            _settings = JsonUtility.FromJson<Settings>(SessionState.GetString(SettingsKey, "{}")) ?? new Settings();
            _stopRequested = false;
            Configured.Clear();

            // Pas de hitstop ni de ralenti : ils se battraient avec l'accélération
            foreach (var feel in Object.FindObjectsByType<GameFeelController>(FindObjectsSortMode.None)) feel.enabled = false;

            _result = new Result
            {
                arena = _match.Arena.name,
                mode = _match.Mode.displayName,
                date = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                level = _settings.level.ToString(),
            };
            foreach (var team in _match.Teams) _result.teams.Add(new TeamResult { name = team.Name });

            _center = _match.KickoffPosition;
            _arenaRadius = _match.Teams.Where(t => t.Goal != null).Select(t => Flat(t.GoalPosition - _center).magnitude).DefaultIfEmpty(10f).Max() * 1.3f + 1f;

            GameEvents.GoalScored += OnGoal;
            GameEvents.PlayerKnockedOut += OnKnockOut;
            GameEvents.MatchEnded += OnMatchEnded;
            Application.logMessageReceived += OnLog;

            _gameStart = Time.time;
            _realStart = EditorApplication.timeSinceStartup;
            _stuckSince = -1f;
            _started = true;
            Debug.Log($"[Équité] {_result.arena} : {_settings.minutes:0.#} min de jeu à x{_settings.speed:0.#}, bots {_settings.level}...");
            return true;
        }

        /// <summary>Tous les joueurs deviennent des bots du même niveau (humains compris)</summary>
        private static void ConfigurePlayers()
        {
            foreach (var player in PlayerController.All)
            {
                if (!Configured.Add(player)) continue;
                var bot = player.GetComponent<BotController>();
                if (bot == null) bot = player.gameObject.AddComponent<BotController>();
                bot.Initialize(_match, BotDifficulty.CreatePreset(_settings.level));
            }
            Configured.RemoveWhere(p => p == null);
        }

        private static void Sample()
        {
            var puck = PuckController.All.FirstOrDefault();
            if (puck == null || _match.Phase != MatchPhase.Playing || puck.Rb.isKinematic)
            {
                _stuckSince = -1f;
                return;
            }

            Vector3 position = puck.transform.position;
            var nearest = _match.Teams.Where(t => t.Goal != null).OrderBy(t => Flat(t.GoalPosition - position).sqrMagnitude).FirstOrDefault();
            if (nearest != null) _result.teams[nearest.Index].zoneSeconds += Time.deltaTime;

            // Palet qui tourne en rond au même endroit plus de 5 s de jeu
            if (_stuckSince < 0f || (position - _stuckAnchor).sqrMagnitude > 1f)
            {
                _stuckAnchor = position;
                _stuckSince = Time.time;
            }
            else if (Time.time - _stuckSince > 5f)
            {
                _result.stuckEvents++;
                if (_result.stuckPositions.Count < 10) _result.stuckPositions.Add($"({position.x:0.0}, {position.z:0.0})");
                _stuckSince = Time.time;
            }

            bool outside = Flat(position - _center).magnitude > _arenaRadius;
            if (outside && !_wasOutside) _result.outOfBounds++;
            _wasOutside = outside;
        }

        private static void OnGoal(GoalInfo info)
        {
            if (_result == null || info.ConcedingTeam == null) return;
            _result.goals++;
            _result.teams[info.ConcedingTeam.Index].conceded++;
            if (info.ScoringTeam != null) _result.teams[info.ScoringTeam.Index].scored++;
            if (info.Scorer != null && _match.GetTeam(info.Scorer) == info.ConcedingTeam) _result.teams[info.ConcedingTeam.Index].ownGoals++;
        }

        private static void OnKnockOut(PlayerController player)
        {
            var team = _match != null ? _match.GetTeam(player) : null;
            if (_result != null && team != null) _result.teams[team.Index].knockOuts++;
        }

        private static void OnMatchEnded(TeamState winner)
        {
            if (_result != null) _result.matchesFinished++;
        }

        private static void OnLog(string message, string stack, LogType type)
        {
            if (_result == null || (type != LogType.Error && type != LogType.Exception && type != LogType.Assert)) return;
            if (stack != null && stack.Contains("UnityEditor.Search")) return;
            _result.errors++;
        }

        private static void Finish()
        {
            GameEvents.GoalScored -= OnGoal;
            GameEvents.PlayerKnockedOut -= OnKnockOut;
            GameEvents.MatchEnded -= OnMatchEnded;
            Application.logMessageReceived -= OnLog;

            _result.simulatedMinutes = (Time.time - _gameStart) / 60f;
            _result.realSeconds = (float)(EditorApplication.timeSinceStartup - _realStart);
            _result.stoppedEarly = _stopRequested;
            BuildVerdict(_result);

            SessionState.SetString(ResultKey, JsonUtility.ToJson(_result));
            _started = false;
            Time.timeScale = 1f;
            EditorApplication.ExitPlaymode();
        }

        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.EnteredEditMode || !IsRunning) return;
            SessionState.SetBool(RunningKey, false);
            SessionState.EraseString(ArenaLoader.EditorOverrideKey);

            var result = LastResult;
            if (result != null)
            {
                result.reportPath = WriteReport(result);
                SessionState.SetString(ResultKey, JsonUtility.ToJson(result));
                Debug.Log($"[Équité] {result.arena} : {string.Join(" | ", result.verdict)}\nRapport : {result.reportPath}");
            }
            else Debug.LogWarning("[Équité] Simulation interrompue avant la fin (pas de résultat).");

            Finished?.Invoke();
            var settings = JsonUtility.FromJson<Settings>(SessionState.GetString(SettingsKey, "{}"));
            if (settings != null && settings.exitEditorWhenDone) EditorApplication.Exit(result != null && result.errors == 0 ? 0 : 1);
        }

        #region Verdict et rapport
        private static void BuildVerdict(Result result)
        {
            int n = result.teams.Count;
            if (n < 2) return;

            // Buts encaissés : avec des bots identiques, chaque équipe devrait en prendre ~1/n (marge du hasard ~ loi binomiale)
            if (result.goals < 2 * n + 4)
            {
                result.verdict.Add($"Seulement {result.goals} buts : trop peu pour conclure, allonge la durée.");
            }
            else
            {
                double expected = result.goals / (double)n;
                double sd = Math.Sqrt(result.goals * (1.0 / n) * (1 - 1.0 / n));
                var worst = result.teams.OrderByDescending(t => Math.Abs(t.conceded - expected)).First();
                double z = (worst.conceded - expected) / sd;
                string detail = $"{worst.name} encaisse {worst.conceded} buts pour {expected:0.#} attendus";
                if (Math.Abs(z) > 2.5) result.verdict.Add($"DÉSÉQUILIBRÉ : {detail}.");
                else if (Math.Abs(z) > 1.8) result.verdict.Add($"À SURVEILLER : {detail} (peut être le hasard, relance plus longtemps).");
                else result.verdict.Add($"ÉQUILIBRÉ : buts encaissés dans la marge du hasard ({string.Join(" / ", result.teams.Select(t => t.conceded))}).");
            }

            float totalZone = result.teams.Sum(t => t.zoneSeconds);
            if (totalZone > 0)
                foreach (var team in result.teams)
                {
                    float share = team.zoneSeconds / totalZone;
                    if (share > 1.5f / n || share < 0.5f / n)
                        result.verdict.Add($"Le palet passe {Percent(share)} du temps dans la zone de {team.name} (attendu ~{Percent(1f / n)}).");
                }

            if (result.stuckEvents > 0) result.verdict.Add($"Palet coincé {result.stuckEvents} fois (>5 s au même endroit) : {string.Join(", ", result.stuckPositions)}.");
            if (result.outOfBounds > 0) result.verdict.Add($"Palet sorti du terrain {result.outOfBounds} fois.");
            if (result.errors > 0) result.verdict.Add($"{result.errors} erreur(s) pendant la simulation (voir la Console).");
        }

        private static string WriteReport(Result result)
        {
            string folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Rapports");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, $"Equite_{result.arena}_{DateTime.Now:yyyyMMdd_HHmmss}.md");

            float totalZone = Mathf.Max(0.001f, result.teams.Sum(t => t.zoneSeconds));
            var sb = new StringBuilder();
            sb.AppendLine($"# Équité : {result.arena}");
            sb.AppendLine();
            sb.AppendLine($"{result.date} · mode {result.mode} · bots {result.level} · {result.simulatedMinutes:0.#} min de jeu en {result.realSeconds:0} s" + (result.stoppedEarly ? " (arrêtée avant la fin)" : ""));
            sb.AppendLine();
            sb.AppendLine("| Équipe | Buts marqués | Buts encaissés | Contre son camp | KO subis | Palet dans sa zone |");
            sb.AppendLine("|---|---|---|---|---|---|");
            foreach (var team in result.teams)
                sb.AppendLine($"| {team.name} | {team.scored} | {team.conceded} | {team.ownGoals} | {team.knockOuts} | {Percent(team.zoneSeconds / totalZone)} |");
            sb.AppendLine();
            sb.AppendLine($"{result.goals} buts, {result.matchesFinished} match(s) terminé(s), palet coincé {result.stuckEvents} fois, sorti {result.outOfBounds} fois, {result.errors} erreur(s).");
            sb.AppendLine();
            sb.AppendLine("## Verdict");
            foreach (var line in result.verdict) sb.AppendLine($"- {line}");
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            return path;
        }
        #endregion

        /// <summary>Pourcentage indépendant de la langue du système</summary>
        public static string Percent(float ratio) => $"{Mathf.RoundToInt(ratio * 100f)} %";

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v;
        }
    }
}

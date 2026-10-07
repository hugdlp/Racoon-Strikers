using Assets.Scripts.Match;
using Assets.Scripts.Player;
using Assets.Scripts.Puck;
using UnityEngine;

namespace Assets.Scripts.Bot
{
    /// <summary>
    /// IA d'un joueur. Pilote le PlayerController avec les mêmes commandes qu'une manette
    /// (SetMoveInput / PressShoot / ReleaseShoot / PressDash / ReleaseDash) : le bot n'a aucun avantage physique,
    /// la difficulté ne joue que sur la perception, la visée et les choix.
    /// </summary>
    [RequireComponent(typeof(PlayerController))]
    public class BotController : MonoBehaviour
    {
        private enum Intent { Idle, Attack, Defend, Dodge, Aim }

        /// <summary>Pas de simulation de la trajectoire (à 120 Hz, 150 pas = 1,25 s)</summary>
        private const int AimSimulationSteps = 150;
        private const float DashHoldTime = 0.12f;
        private const float AimRefreshInterval = 0.1f;
        private const float InterceptStep = 0.05f;
        /// <summary>Distance latérale d'approche d'un palet lent (dans la zone de tir du joueur)</summary>
        private const float SideApproachDistance = 0.6f;
        /// <summary>Un tir est "bon" si sa trajectoire passe à moins de cette distance du centre du but visé</summary>
        private const float GoodShotDistance = 1.2f;
        private const float OwnGoalPenalty = 50f;

        [Tooltip("Réglages du bot. Vide = preset Normal (le MatchController l'assigne d'après le mode de jeu)")]
        [SerializeField] private BotDifficulty difficulty;
        [Tooltip("Barrières infranchissables pour les joueurs (ligne médiane, zone devant les buts). Vide = calque PlayerDelimiter")]
        [SerializeField] private LayerMask delimiterLayers;

        private PlayerController _player;
        private MatchController _match;
        private int _puckCollisionMask = Physics.DefaultRaycastLayers;

        private Intent _intent = Intent.Idle;
        private Vector3 _moveTarget;
        private bool _hasMoveTarget;
        private Vector3 _dodgeDirection;
        private bool _allowShoot = true;
        private float _nextDecisionTime;
        private float _releaseDashTime = -1f;

        private float _aimStartTime;
        private Vector3 _aimDirection;
        private bool _aimChosen;
        private float _nextAimUpdateTime;
        private float _aimSampleOffset;
        private float _aimErrorAngle;

        public BotDifficulty Difficulty => difficulty;
        /// <summary>Dernière trajectoire de tir retenue (debug / gizmos)</summary>
        public Vector3[] LastAimPath { get; private set; }
        /// <summary>Distance minimale prévue entre cette trajectoire et le but visé</summary>
        public float LastAimScore { get; private set; }

        public void Initialize(MatchController match, BotDifficulty botDifficulty)
        {
            _match = match;
            difficulty = botDifficulty;
        }

        void Awake()
        {
            _player = GetComponent<PlayerController>();
            if (delimiterLayers == 0) delimiterLayers = LayerMask.GetMask("PlayerDelimiter");
        }

        void Start()
        {
            if (difficulty == null) difficulty = BotDifficulty.CreatePreset(BotLevel.Normal);
            if (_match == null) _match = MatchController.Instance;
            _player.IsBot = true;
            _player.ShowAimPreview = false;

            // La trajectoire simulée ne doit s'arrêter que sur ce que le palet percute réellement
            // (il traverse les barrières réservées aux joueurs)
            if (PuckController.All.Count > 0)
            {
                int puckLayer = PuckController.All[0].gameObject.layer;
                _puckCollisionMask = 0;
                for (int layer = 0; layer < 32; layer++)
                    if (!Physics.GetIgnoreLayerCollision(puckLayer, layer)) _puckCollisionMask |= 1 << layer;
            }
        }

        void OnDisable()
        {
            // Pas de ReleaseShoot ici : il déclencherait un tir sur un objet en cours de désactivation
            _intent = Intent.Idle;
            _releaseDashTime = -1f;
            _player.ClearInputs();
        }

        void Update()
        {
            if (_releaseDashTime >= 0 && Time.time >= _releaseDashTime)
            {
                _player.ReleaseDash();
                _releaseDashTime = -1f;
            }

            var puck = PuckController.All.Count > 0 ? PuckController.All[0] : null;
            bool playing = _match == null || _match.Phase == MatchPhase.Playing;

            if (_player.State == PlayerState.KO || puck == null || !playing)
            {
                CancelAim();
                _intent = Intent.Idle;
                _player.SetMoveInput(Vector2.zero);
                return;
            }

            if (_intent == Intent.Aim)
            {
                UpdateAim(puck);
                return;
            }

            if (Time.time >= _nextDecisionTime)
            {
                Decide(puck);
                _nextDecisionTime = Time.time + difficulty.reactionTime * Random.Range(0.8f, 1.2f);
            }

            // Réflexe : le palet est à portée de tir
            if (_allowShoot
                && (_intent == Intent.Attack || _intent == Intent.Defend)
                && _player.State == PlayerState.Default
                && _player.ShootZoneHasPuck
                && puck.Speed <= puck.EjectionSpeed)
            {
                StartAim();
                return;
            }

            if (_intent == Intent.Dodge) _player.SetMoveInput(new Vector2(_dodgeDirection.x, _dodgeDirection.z) * difficulty.moveSpeed);
            else if (_hasMoveTarget) MoveTowards(_moveTarget);
            else _player.SetMoveInput(Vector2.zero);
        }

        #region Décision
        private void Decide(PuckController puck)
        {
            // Hésitation : on garde l'intention précédente et on ne tire pas pendant cette fenêtre
            if (Random.value < difficulty.mistakeChance)
            {
                _allowShoot = false;
                return;
            }
            _allowShoot = true;

            Vector3 me = transform.position;
            Vector3 puckPos = puck.transform.position;
            Vector3 puckVel = Flat(puck.Rb.linearVelocity);
            Vector3 predicted = puckPos + puckVel * Mathf.Min(difficulty.anticipation, 0.3f);

            var team = _match != null ? _match.GetTeam(_player) : null;
            Vector3 targetGoal = ChooseTargetGoal(team, puckPos);

            if (ShouldDodge(puck, me, puckPos, puckVel, out _dodgeDirection))
            {
                _intent = Intent.Dodge;
                _hasMoveTarget = false;
                return;
            }

            if (TryDash(me, puckPos, targetGoal))
            {
                _intent = Intent.Attack;
                _hasMoveTarget = false;
                return;
            }

            bool puckReachable = !IsBlocked(me, puckPos, out _);

            if (!puckReachable && team != null && team.Goal != null)
            {
                // Palet de l'autre côté d'une barrière : on garde son camp, aligné entre le palet et son but
                _intent = Intent.Defend;
                _moveTarget = GuardPosition(team.GoalPosition, predicted);
            }
            else if (team != null && team.Goal != null && ShouldDefend(team, me, puckPos, puckVel, targetGoal))
            {
                _intent = Intent.Defend;
                // Se placer entre le palet et son but, plutôt côté but
                _moveTarget = Vector3.Lerp(team.GoalPosition, predicted, 0.35f);
            }
            else
            {
                _intent = Intent.Attack;
                _moveTarget = ComputeAttackPoint(me, puckPos, puckVel, targetGoal, puck.Speed > puck.EjectionSpeed);
            }
            _moveTarget = ClampReachable(me, _moveTarget);
            _hasMoveTarget = true;
        }

        private bool IsBlocked(Vector3 from, Vector3 to, out RaycastHit hit)
        {
            hit = default;
            return delimiterLayers != 0 && Physics.Linecast(from, to, out hit, delimiterLayers, QueryTriggerInteraction.Ignore);
        }

        /// <summary>S'arrête devant une barrière plutôt que de pousser contre</summary>
        private Vector3 ClampReachable(Vector3 me, Vector3 target)
        {
            if (!IsBlocked(me, target, out var hit)) return target;
            return hit.point + Flat(hit.normal, false).normalized * 0.4f;
        }

        private Vector3 GuardPosition(Vector3 ownGoal, Vector3 puckPos)
        {
            // Le but est dans sa zone protégée : la première barrière rencontrée vers le palet est la ligne de séparation
            if (IsBlocked(ownGoal, puckPos, out var hit)) return Vector3.Lerp(ownGoal, hit.point, 0.6f);
            return Vector3.Lerp(ownGoal, puckPos, 0.5f);
        }

        private bool ShouldDodge(PuckController puck, Vector3 me, Vector3 puckPos, Vector3 puckVel, out Vector3 dodgeDirection)
        {
            dodgeDirection = Vector3.zero;
            if (puck.Speed <= puck.EjectionSpeed * 0.9f || puck.LastStriker == _player.BodyCollider) return false;

            float speedSqr = puckVel.sqrMagnitude;
            if (speedSqr < 0.01f) return false;

            // Instant et distance du passage le plus proche du palet
            float t = Vector3.Dot(Flat(me - puckPos, false), puckVel) / speedSqr;
            if (t < 0 || t > 0.6f) return false;

            Vector3 closest = puckPos + puckVel * t;
            Vector3 away = Flat(me - closest, false);
            if (away.magnitude > 1.6f || Random.value > difficulty.dodgeChance) return false;

            dodgeDirection = away.sqrMagnitude > 0.01f ? away.normalized : Vector3.Cross(Vector3.up, puckVel).normalized;
            return true;
        }

        private bool TryDash(Vector3 me, Vector3 puckPos, Vector3 targetGoal)
        {
            if (_player.State != PlayerState.Default || !_player.DashZoneHasPuck || _player.ShootZoneHasPuck) return false;

            // Le dash envoie le palet dans la direction bot -> palet : utile seulement si le but est dans l'axe
            float alignment = Vector3.Dot(Flat(puckPos - me), Flat(targetGoal - puckPos));
            if (alignment < 0.75f || Random.value > difficulty.dashChance) return false;

            _player.PressDash();
            _releaseDashTime = Time.time + DashHoldTime;
            return true;
        }

        private bool ShouldDefend(TeamState team, Vector3 me, Vector3 puckPos, Vector3 puckVel, Vector3 targetGoal)
        {
            // Palet tout proche : on va le chercher
            if (Vector3.Distance(me, puckPos) < 2.5f) return false;

            Vector3 ownGoal = team.GoalPosition;
            bool inOwnHalf = Vector3.Distance(puckPos, ownGoal) < Vector3.Distance(puckPos, targetGoal);
            bool towardOwnGoal = Vector3.Dot(puckVel, ownGoal - puckPos) > 0;
            if (!inOwnHalf || !towardOwnGoal) return false;

            // En équipe, seul le joueur le plus proche de son but défend
            PlayerController defender = null;
            float bestDist = float.MaxValue;
            foreach (var mate in team.Players)
            {
                if (mate == null || mate.State == PlayerState.KO) continue;
                float d = Vector3.Distance(mate.transform.position, ownGoal);
                if (d < bestDist)
                {
                    bestDist = d;
                    defender = mate;
                }
            }
            if (defender != _player) return false;

            return Random.value < 0.3f + 0.7f * difficulty.defenseBias;
        }

        private Vector3 ComputeAttackPoint(Vector3 me, Vector3 puckPos, Vector3 puckVel, Vector3 targetGoal, bool puckDangerous)
        {
            // Palet en mouvement : se placer sur sa trajectoire, là où on arrive avant lui
            // (la charge le stoppera quand il touchera le joueur). Pas devant un palet qui met KO.
            if (!puckDangerous && puckVel.sqrMagnitude > 4f && TryFindIntercept(me, puckPos, puckVel, out var intercept)) return intercept;

            // Palet lent ou arrêté : le tir part perpendiculairement à l'axe joueur -> palet,
            // on se place donc à côté du palet par rapport au but, puis on va au contact
            Vector3 goalDir = Flat(targetGoal - puckPos);
            if (goalDir == Vector3.zero) return puckPos;

            Vector3 side = Vector3.Cross(Vector3.up, goalDir);
            float sideSign = Vector3.Dot(me - puckPos, side) >= 0 ? 1f : -1f;
            Vector3 beside = puckPos + side * (sideSign * SideApproachDistance) - goalDir * 0.1f;
            return Vector3.Distance(Flat(me, false), Flat(beside, false)) < 0.3f ? puckPos : beside;
        }

        /// <summary>
        /// Premier point de la trajectoire (en ligne droite, jusqu'au premier mur) que le bot peut atteindre avant le palet.
        /// L'horizon dépend de la difficulté (anticipation).
        /// </summary>
        private bool TryFindIntercept(Vector3 me, Vector3 puckPos, Vector3 puckVel, out Vector3 intercept)
        {
            intercept = puckPos;
            float botSpeed = Mathf.Max(0.1f, _player.MoveSpeed * difficulty.moveSpeed);
            float horizon = difficulty.anticipation;
            Vector3 previous = puckPos;

            for (float t = InterceptStep; t <= horizon; t += InterceptStep)
            {
                Vector3 point = puckPos + puckVel * t;
                if (Physics.Linecast(previous, point, _puckCollisionMask, QueryTriggerInteraction.Ignore)) return false;
                if (IsBlocked(me, point, out _)) { previous = point; continue; }

                if (Vector3.Distance(Flat(me, false), Flat(point, false)) <= botSpeed * t + 0.3f)
                {
                    intercept = point;
                    return true;
                }
                previous = point;
            }
            return false;
        }

        private Vector3 ChooseTargetGoal(TeamState team, Vector3 from)
        {
            if (team != null)
            {
                TeamState best = null;
                float bestDist = float.MaxValue;
                foreach (var opponent in _match.GetOpponents(team))
                {
                    if (opponent.Goal == null) continue;
                    float d = Vector3.Distance(from, opponent.GoalPosition);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        best = opponent;
                    }
                }
                if (best != null) return best.GoalPosition;
                if (team.Goal != null) return 2f * _match.KickoffPosition - team.GoalPosition;
            }
            return transform.position + _player.Forward * 10f;
        }
        #endregion

        #region Visée et tir
        private void StartAim()
        {
            _intent = Intent.Aim;
            _hasMoveTarget = false;
            _aimChosen = false;
            _aimStartTime = Time.time;
            _nextAimUpdateTime = 0f;
            // Tirés une fois par visée pour que la direction ne tremble pas entre deux réévaluations
            _aimSampleOffset = Random.value;
            _aimErrorAngle = Random.Range(-difficulty.aimError, difficulty.aimError);
            _player.SetMoveInput(Vector2.zero);
            _player.PressShoot();
        }

        private void UpdateAim(PuckController puck)
        {
            float elapsed = Time.time - _aimStartTime;

            if (_player.State != PlayerState.Charging)
            {
                // La charge n'a pas démarré (cooldown de tir) ou a été interrompue
                if (elapsed > 0.4f) CancelAim();
                return;
            }

            if (!_player.ShootZoneHasPuck)
            {
                // Palet sorti de la zone de tir : on relâche
                CancelAim();
                return;
            }

            var shot = BuildShotContext(puck);

            // Meilleure orientation, réévaluée régulièrement car le palet peut encore bouger
            if (!_aimChosen || Time.time >= _nextAimUpdateTime)
            {
                _aimDirection = SearchBestAim(puck, shot);
                _aimChosen = true;
                _nextAimUpdateTime = Time.time + AimRefreshInterval;
            }

            // Pendant la charge le joueur est ralenti (immobile si le palet est stoppé) et s'oriente selon le stick
            _player.SetMoveInput(new Vector2(_aimDirection.x, _aimDirection.z));

            // Tir qui partirait maintenant, vu par le bot (son erreur de visée fausse sa perception de l'angle)
            Vector3 perceivedLook = Quaternion.Euler(0, -_aimErrorAngle, 0) * _player.Forward;
            float currentScore = EvaluateShot(puck, shot, perceivedLook, out var currentPath);
            LastAimPath = currentPath;
            LastAimScore = currentScore;

            bool charged = _player.ChargeRatio >= difficulty.chargeAmount;
            bool goodShot = currentScore < GoodShotDistance;
            bool safeShot = currentScore < OwnGoalPenalty;
            Vector3 puckVel = Flat(puck.Rb.linearVelocity, false);
            bool puckEscaping = puck.State != PuckState.Stopped
                && Vector3.Dot(puckVel, puck.transform.position - transform.position) > 0f;

            if ((goodShot && (charged || puckEscaping))            // bon tir : on part (tout de suite si le palet s'échappe)
                || (safeShot && puckEscaping && elapsed > 0.1f)    // palet qui s'échappe : on tente s'il ne va pas dans son camp
                || (safeShot && elapsed > difficulty.maxAimTime)   // assez visé
                || elapsed > difficulty.maxAimTime + 0.7f)         // abandon
                ReleaseAim();
        }

        private void ReleaseAim()
        {
            _player.ReleaseShoot();
            _player.SetMoveInput(Vector2.zero);
            _intent = Intent.Idle;
            _nextDecisionTime = Time.time + difficulty.reactionTime;
        }

        private void CancelAim()
        {
            if (_intent != Intent.Aim) return;
            _player.ReleaseShoot();
            _intent = Intent.Idle;
        }

        private struct ShotContext
        {
            public Vector3 PlayerPosition;
            public Vector3 PuckPosition;
            public Vector3 Target;
            public Vector3? OwnGoal;
            public float Speed;
        }

        private ShotContext BuildShotContext(PuckController puck)
        {
            var team = _match != null ? _match.GetTeam(_player) : null;
            Vector3 puckPos = puck.transform.position;
            return new ShotContext
            {
                PlayerPosition = transform.position,
                PuckPosition = puckPos,
                Target = ChooseTargetGoal(team, puckPos),
                OwnGoal = team != null && team.Goal != null ? team.GoalPosition : null,
                Speed = puck.ComputeShootSpeed(_player.CurrentShootPower),
            };
        }

        /// <summary>Distance minimale au but visé de la trajectoire obtenue avec cette orientation (+ pénalité si elle passe devant son propre but)</summary>
        private float EvaluateShot(PuckController puck, ShotContext shot, Vector3 look, out Vector3[] path)
        {
            Vector3 side = Vector3.Cross(look, Vector3.up);
            var (baseDir, targetDir, _) = puck.ComputeShootDirections(shot.PlayerPosition, look, side);
            path = puck.SimulateSwerve(baseDir, targetDir, shot.Speed, AimSimulationSteps, includeFriction: true);
            return ScoreTrajectory(shot.PuckPosition, path, shot.Target, shot.OwnGoal, _puckCollisionMask);
        }

        /// <summary>
        /// Teste plusieurs orientations en simulant la trajectoire courbée du palet
        /// et renvoie celle qui passe le plus près du but visé.
        /// </summary>
        private Vector3 SearchBestAim(PuckController puck, ShotContext shot)
        {
            int samples = Mathf.Max(1, difficulty.aimSamples);
            float step = 360f / samples;

            // Recherche grossière sur tout le cercle...
            float bestAngle = 0f;
            float bestScore = float.MaxValue;
            for (int i = 0; i < samples; i++)
                TryAngle(_aimSampleOffset * step + i * step);

            // ... puis affinage autour du meilleur angle, inutile en dessous de l'erreur de visée du bot
            float minRefine = Mathf.Max(2f, difficulty.aimError * 0.5f);
            for (float refine = step * 0.5f; refine > minRefine; refine *= 0.5f)
            {
                float center = bestAngle;
                TryAngle(center - refine);
                TryAngle(center + refine);
            }

            // Le bot croit viser juste : son erreur décale l'orientation réelle
            return Quaternion.Euler(0, bestAngle + _aimErrorAngle, 0) * Vector3.right;

            void TryAngle(float angle)
            {
                float score = EvaluateShot(puck, shot, Quaternion.Euler(0, angle, 0) * Vector3.right, out _);
                if (score < bestScore)
                {
                    bestScore = score;
                    bestAngle = angle;
                }
            }
        }
        private static float ScoreTrajectory(Vector3 start, Vector3[] points, Vector3 target, Vector3? ownGoal, int collisionMask)
        {
            float bestDistance = float.MaxValue;
            bool passesOwnGoal = false;
            Vector3 previous = start;

            foreach (var point in points)
            {
                // La trajectoire simulée ignore les murs : on l'arrête au premier obstacle
                if (Physics.Linecast(previous, point, out _, collisionMask, QueryTriggerInteraction.Ignore)) break;

                bestDistance = Mathf.Min(bestDistance, Vector3.Distance(Flat(point, false), Flat(target, false)));
                if (ownGoal.HasValue && Vector3.Distance(Flat(point, false), Flat(ownGoal.Value, false)) < 1.5f) passesOwnGoal = true;
                previous = point;
            }

            return passesOwnGoal ? bestDistance + OwnGoalPenalty : bestDistance;
        }
        #endregion

        private void OnDrawGizmosSelected()
        {
            if (LastAimPath == null) return;
            Gizmos.color = Color.magenta;
            for (int i = 1; i < LastAimPath.Length; i++) Gizmos.DrawLine(LastAimPath[i - 1], LastAimPath[i]);
        }

        private void MoveTowards(Vector3 target)
        {
            Vector3 delta = Flat(target - transform.position, false);
            float distance = delta.magnitude;
            if (distance < 0.15f)
            {
                _player.SetMoveInput(Vector2.zero);
                return;
            }

            // Ralentit à l'approche de la cible
            float magnitude = difficulty.moveSpeed * Mathf.Clamp01(distance);
            Vector3 dir = delta / distance;
            _player.SetMoveInput(new Vector2(dir.x, dir.z) * magnitude);
        }

        private static Vector3 Flat(Vector3 v, bool normalize = true)
        {
            v.y = 0;
            if (!normalize) return v;
            return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.zero;
        }
    }
}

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
        private enum Intent { Idle, Attack, Defend, Dodge, Aim, Fetch }

        /// <summary>Un objet n'est ramassé que s'il est à moins de cette distance</summary>
        private const float FetchMaxDistance = 6f;
        /// <summary>La boisson est bue si la cible est au moins à cette distance</summary>
        private const float DrinkMinTravel = 2.5f;
        /// <summary>Le chocolat est mangé si le palet est à moins de cette distance (tir imminent)</summary>
        private const float ChocolateMaxDistance = 2.5f;
        /// <summary>La conserve est lancée sur un adversaire à moins de cette distance, sans mur entre les deux</summary>
        private const float ThrowMaxDistance = 7f;
        /// <summary>Le caddie est lancé sur un adversaire à moins de cette distance droit devant</summary>
        private const float CartLaunchDistance = 7f;
        /// <summary>Temps max pour se tourner vers la cible avant de lancer</summary>
        private const float ThrowTurnTime = 0.4f;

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
        private PlayerController _throwTarget;
        /// <summary>Pour chaque leurre adverse : le bot s'est-il fait avoir (tiré une fois par leurre)</summary>
        private readonly System.Collections.Generic.Dictionary<Assets.Scripts.Items.CardboardPuck, bool> _decoyFooled = new();
        private float _throwDeadline;
        private float _throwErrorAngle;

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
            // Un lancer en préparation ne doit pas repartir à la réactivation (mode test, touche C)
            _throwTarget = null;
            // Annule aussi une charge en cours (sinon il resterait en Charging, palet bloqué)
            _player.CancelCharge();
        }

        /// <summary>
        /// Le bot pilote un caddie : tir et dash l'enverraient droit devant (PlayerController.TryLaunchCart).
        /// Seul TryUseItem décide alors de l'envoyer (adversaire droit devant) ou de le poser.
        /// </summary>
        private bool IsRidingCart => _player.Items != null && _player.Items.Cart != null && _player.Items.Cart.IsPushed;

        void Update()
        {
            if (_releaseDashTime >= 0 && Time.time >= _releaseDashTime)
            {
                _player.ReleaseDash();
                _releaseDashTime = -1f;
            }

            var puck = PuckController.Main;
            bool playing = _match == null || _match.Phase == MatchPhase.Playing;

            if (_player.State == PlayerState.KO || puck == null || !playing)
            {
                // Enfermé dans un caddie : il martèle les boutons pour sortir
                if (_player.IsTrapped && Random.value < Time.deltaTime * 6f) _player.PressDash();
                _throwTarget = null;
                CancelAim();
                _intent = Intent.Idle;
                _player.SetMoveInput(Vector2.zero);
                return;
            }

            // Batte : se décide à chaque frame (la fenêtre du coup est courte), au rythme de ses réflexes
            UpdateBat(puck);

            if (_intent == Intent.Aim)
            {
                UpdateAim(puck);
                return;
            }

            if (_throwTarget != null)
            {
                UpdateThrow();
                return;
            }

            if (Time.time >= _nextDecisionTime)
            {
                Decide(puck);
                _nextDecisionTime = Time.time + difficulty.reactionTime * Random.Range(0.8f, 1.2f);
            }

            // Réflexe : le palet est à portée de tir
            if (_allowShoot
                && (_intent == Intent.Attack || _intent == Intent.Defend || _intent == Intent.Fetch)
                && _player.State == PlayerState.Default
                && _player.ShootZoneHasPuck
                && puck.Speed <= puck.EjectionSpeed
                && !IsRidingCart)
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

            if (TryChaseDecoy(me, team))
            {
                _intent = Intent.Attack;
                _moveTarget = ClampReachable(me, _moveTarget);
                _hasMoveTarget = true;
                return;
            }

            bool puckReachable = !IsBlocked(me, puckPos, out _);

            if (TryFetchItem(team, me, puckPos, puckVel, targetGoal, out var itemPosition))
            {
                _intent = Intent.Fetch;
                _moveTarget = itemPosition;
            }
            else if (!puckReachable && team != null && team.Goal != null)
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
            TryUseItem(me, puckPos);
        }

        /// <summary>
        /// Va chercher un objet de son camp quand rien ne presse : palet pas en route vers son but,
        /// objet atteignable et proche, coéquipier pas mieux placé.
        /// </summary>
        private bool TryFetchItem(TeamState team, Vector3 me, Vector3 puckPos, Vector3 puckVel, Vector3 targetGoal, out Vector3 itemPosition)
        {
            itemPosition = default;
            var items = _player.Items;
            var spawner = Assets.Scripts.Items.ItemSpawner.Active;
            if (items == null || items.HasItem || spawner == null || spawner.Pickups.Count == 0) return false;

            // Déjà en route : on continue sans retirer au sort
            bool alreadyFetching = _intent == Intent.Fetch;
            if (!alreadyFetching && Random.value > difficulty.itemPickupChance) return false;

            // Danger : le palet approche de son but
            if (team != null && team.Goal != null)
            {
                Vector3 ownGoal = team.GoalPosition;
                bool inOwnHalf = Vector3.Distance(puckPos, ownGoal) < Vector3.Distance(puckPos, targetGoal);
                bool towardOwnGoal = Vector3.Dot(puckVel, ownGoal - puckPos) > 0f;
                if (inOwnHalf && towardOwnGoal && Vector3.Distance(puckPos, ownGoal) < 5f) return false;
            }

            float best = FetchMaxDistance;
            bool found = false;
            foreach (var pickup in spawner.Pickups)
            {
                if (pickup == null) continue;
                Vector3 pos = pickup.Position;
                float d = Vector3.Distance(Flat(me, false), Flat(pos, false));
                if (d >= best || IsBlocked(me, pos, out _) || !IsClosestTeammate(team, pos, d)) continue;
                best = d;
                itemPosition = pos;
                found = true;
            }
            return found;
        }

        /// <summary>En équipe, seul le coéquipier sans objet le plus proche va le chercher</summary>
        private bool IsClosestTeammate(TeamState team, Vector3 position, float myDistance)
        {
            if (team == null) return true;
            foreach (var mate in team.Players)
            {
                if (mate == null || mate == _player || mate.State == PlayerState.KO || (mate.Items != null && mate.Items.HasItem)) continue;
                if (Vector3.Distance(Flat(mate.transform.position, false), Flat(position, false)) < myDistance) return false;
            }
            return true;
        }

        /// <summary>
        /// Boisson : bue quand il y a de la route à faire (rattraper le palet, revenir défendre).
        /// Chocolat : mangé en attaque quand le palet est à portée, juste avant de tirer.
        /// Jamais pendant un effet : il serait remplacé.
        /// </summary>
        private void TryUseItem(Vector3 me, Vector3 puckPos)
        {
            var items = _player.Items;
            if (items == null) return;

            // Sur un caddie : l'envoyer (tir) sur un adversaire droit devant, sinon le lâcher assez vite devant son but (bouclier)
            if (items.Cart != null && items.Cart.IsPushed)
            {
                if (OpponentAhead(me, CartLaunchDistance, 15f) && _player.State == PlayerState.Default)
                {
                    _player.PressShoot();
                    _player.ReleaseShoot();
                }
                else if (Time.time - items.Cart.MountTime > 1.2f) items.PressItem();
                return;
            }
            if (!items.HasItem) return;
            // Batte : décidée à chaque frame dans UpdateBat
            if (items.Held == Assets.Scripts.Items.ItemKind.Bat) return;

            // Caddie en main : sorti en défense, quand le palet est encore loin
            if (items.Held == Assets.Scripts.Items.ItemKind.Cart)
            {
                // TryUse et pas PressItem : près d'un caddie déjà posé, PressItem monterait dessus (priorité au caddie à portée)
                // au lieu de sortir celui-ci, puis le reposerait 1.2 s plus tard, en boucle
                if (_intent == Intent.Defend && Vector3.Distance(Flat(me, false), Flat(puckPos, false)) > 2f && Random.value < difficulty.itemUseChance)
                    items.TryUse();
                return;
            }

            if (items.Held == Assets.Scripts.Items.ItemKind.CanThrower || items.Held == Assets.Scripts.Items.ItemKind.Firecracker)
            {
                if (_intent == Intent.Aim || _intent == Intent.Dodge) return;
                var target = FindThrowTarget(me, items.Held);
                if (target == null || Random.value > difficulty.itemUseChance) return;
                // Se tourne vers la cible (le lancer part devant), puis lance : voir UpdateThrow
                _throwTarget = target;
                _throwDeadline = Time.time + ThrowTurnTime;
                _throwErrorAngle = Random.Range(-difficulty.aimError, difficulty.aimError) * 0.3f;
                return;
            }

            if (items.HasEffect) return;
            if (_intent != Intent.Attack && _intent != Intent.Defend) return;
            float toPuck = Vector3.Distance(Flat(me, false), Flat(puckPos, false));

            switch (items.Held)
            {
                case Assets.Scripts.Items.ItemKind.EnergyDrink:
                    float travel = Vector3.Distance(Flat(me, false), Flat(_moveTarget, false));
                    // Le palet est déjà à portée : pas besoin de vitesse
                    if (travel < DrinkMinTravel || toPuck < 1f) return;
                    break;
                case Assets.Scripts.Items.ItemKind.Chocolate:
                    if (_intent != Intent.Attack || toPuck > ChocolateMaxDistance) return;
                    break;
                case Assets.Scripts.Items.ItemKind.Decoy:
                    // Posé devant lui quand il part à l'attaque, face au but adverse et pas sur le palet : il part vers le défenseur
                    if (_intent != Intent.Attack || toPuck < 1.5f) return;
                    var team = _match != null ? _match.GetTeam(_player) : null;
                    Vector3 goal = ChooseTargetGoal(team, me);
                    if (Vector3.Dot(Flat(_player.Forward), Flat(goal - me)) < 0.6f) return;
                    break;
            }
            if (Random.value > difficulty.itemUseChance) return;
            items.TryUse();
        }

        private float _nextBatRoll;

        /// <summary>
        /// Batte : frappe quand le palet est dans l'arc et que le coup partirait vers le but adverse (ou qu'il arrive
        /// en mettant KO : parade), quand une conserve ou un pétard adverse y entre, ou qu'un adversaire est à portée.
        /// Une tentative par temps de réaction ; réussie selon <see cref="BotDifficulty.itemUseChance"/>.
        /// </summary>
        private void UpdateBat(PuckController puck)
        {
            var items = _player.Items;
            if (items == null || items.Held != Assets.Scripts.Items.ItemKind.Bat || Time.time < _nextBatRoll) return;
            if (_player.State == PlayerState.KO || _player.IsTrapped) return;
            var bat = Assets.Scripts.Items.ItemsTuningController.Config.bat;
            Vector3 me = Flat(transform.position, false);
            Vector3 forward = Flat(_player.Forward);
            bool want = false;

            Vector3 puckPos = Flat(puck.transform.position, false);
            if (InBatArc(me, forward, puckPos, bat, 0.1f))
            {
                var team = _match != null ? _match.GetTeam(_player) : null;
                bool towardGoal = Vector3.Dot(forward, Flat(ChooseTargetGoal(team, me) - me)) > 0.6f;
                bool danger = puck.CanEject && Vector3.Dot(Flat(puck.Rb.linearVelocity, false), me - puckPos) > 0f;
                want = towardGoal || danger;
            }
            foreach (var can in Assets.Scripts.Items.CanProjectile.All)
                if (can != null && IsOpponent(can.Thrower) && InBatArc(me, forward, Flat(can.transform.position, false), bat, 0.5f)) want = true;
            foreach (var firecracker in Assets.Scripts.Items.FirecrackerProjectile.All)
                if (firecracker != null && firecracker.CanBeBatted && IsOpponent(firecracker.Thrower) && InBatArc(me, forward, Flat(firecracker.Position, false), bat, 0.2f)) want = true;
            if (OpponentAhead(me, bat.reach * 0.9f, bat.arcAngle * 0.35f)) want = true;
            if (!want) return;

            _nextBatRoll = Time.time + difficulty.reactionTime;
            if (Random.value > difficulty.itemUseChance) return;
            items.TryUse();
        }

        private bool IsOpponent(PlayerController other) =>
            other != null && other != _player && (other.TeamIndex < 0 || other.TeamIndex != _player.TeamIndex);

        private static bool InBatArc(Vector3 me, Vector3 forward, Vector3 position, Assets.Scripts.Items.BatSettings bat, float extra)
        {
            Vector3 offset = position - me;
            if (offset.magnitude > bat.reach * 0.95f + extra) return false;
            return offset.magnitude < 0.3f || Vector3.Angle(forward, offset) <= bat.arcAngle * 0.45f;
        }

        /// <summary>
        /// Cible d'un objet lancé, sans mur entre les deux (conserve et pétard passent les barrières des joueurs).
        /// Conserve : adversaire le plus proche à moins de 7 m. Pétard : adversaire dont la position prévue à l'explosion
        /// tombe dans la zone (portée ± rayon), et pas de coéquipier dedans ; le bot lui-même est toujours hors de la zone (portée &gt; rayon).
        /// </summary>
        private PlayerController FindThrowTarget(Vector3 me, Assets.Scripts.Items.ItemKind kind)
        {
            int walls = _puckCollisionMask & ~LayerMask.GetMask("Player");
            var petard = Assets.Scripts.Items.ItemsTuningController.Config.firecracker;
            PlayerController best = null;
            float bestScore = float.MaxValue;
            foreach (var other in PlayerController.All)
            {
                if (other == _player || !other.CanBeEjected) continue;
                if (other.TeamIndex >= 0 && other.TeamIndex == _player.TeamIndex) continue;
                Vector3 aim = ThrowAimPoint(me, other, kind);
                float d = Vector3.Distance(Flat(me, false), Flat(aim, false));
                float score;
                if (kind == Assets.Scripts.Items.ItemKind.Firecracker)
                {
                    // Le pétard tombe toujours à sa portée : la cible doit être autour
                    score = Mathf.Abs(d - petard.range);
                    if (score > petard.radius * 0.7f || petard.range <= petard.radius + 0.3f) continue;
                    if (TeammateNear(_player.TeamIndex, me + Flat(aim - me) * petard.range, petard.radius)) continue;
                }
                else
                {
                    score = d;
                    if (d >= ThrowMaxDistance) continue;
                }
                if (Physics.Linecast(me, other.transform.position, walls, QueryTriggerInteraction.Ignore)) continue;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = other;
                }
            }
            return best;
        }

        /// <summary>Un adversaire à portée, dans un cône devant le joueur</summary>
        private bool OpponentAhead(Vector3 me, float distance, float angle)
        {
            Vector3 forward = Flat(_player.Forward);
            foreach (var other in PlayerController.All)
            {
                if (other == _player || other.IsTrapped || other.IsEjected) continue;
                if (other.TeamIndex >= 0 && other.TeamIndex == _player.TeamIndex) continue;
                Vector3 to = Flat(other.transform.position - me, false);
                if (to.magnitude <= distance && Vector3.Angle(forward, to) <= angle) return true;
            }
            return false;
        }

        private static bool TeammateNear(int teamIndex, Vector3 point, float radius)
        {
            if (teamIndex < 0) return false;
            foreach (var p in PlayerController.All)
                if (p.TeamIndex == teamIndex && Vector3.Distance(Flat(p.transform.position, false), Flat(point, false)) < radius) return true;
            return false;
        }

        /// <summary>Où sera la cible quand l'objet arrivera (conserve : temps de vol ; pétard : vol + mèche)</summary>
        private static Vector3 ThrowAimPoint(Vector3 me, PlayerController target, Assets.Scripts.Items.ItemKind kind)
        {
            var config = Assets.Scripts.Items.ItemsTuningController.Config;
            float time = kind == Assets.Scripts.Items.ItemKind.Firecracker
                ? config.firecracker.TotalTime
                : Vector3.Distance(Flat(me, false), Flat(target.transform.position, false)) / Mathf.Max(1f, config.canThrower.speed);
            var body = target.GetComponent<Rigidbody>();
            return target.transform.position + (body != null ? Flat(body.linearVelocity, false) : Vector3.zero) * time;
        }

        /// <summary>Se tourne vers le point où sera la cible à l'arrivée de la conserve, et lance quand il est aligné</summary>
        private void UpdateThrow()
        {
            var target = _throwTarget;
            var items = _player.Items;
            bool throwable = items != null && (items.Held == Assets.Scripts.Items.ItemKind.CanThrower || items.Held == Assets.Scripts.Items.ItemKind.Firecracker);
            if (target == null || !throwable || !target.CanBeEjected)
            {
                _throwTarget = null;
                return;
            }

            Vector3 me = transform.position;
            Vector3 aim = ThrowAimPoint(me, target, items.Held);
            Vector3 dir = Quaternion.Euler(0f, _throwErrorAngle, 0f) * Flat(aim - me);

            // Petit pas dans la direction voulue : le joueur s'oriente vers le stick
            _player.SetMoveInput(new Vector2(dir.x, dir.z) * 0.15f);
            float angle = Vector3.Angle(Flat(_player.Forward), dir);
            if (angle < 6f || (Time.time >= _throwDeadline && angle < 15f))
            {
                items.TryUse();
                _throwTarget = null;
                _player.SetMoveInput(Vector2.zero);
            }
            else if (Time.time >= _throwDeadline) _throwTarget = null;
        }

        /// <summary>
        /// Palet en carton posé par un adversaire : selon sa crédulité, le bot le prend pour le vrai et va l'intercepter
        /// (il ne sait pas lequel est le vrai, comme un joueur). Décidé une fois par leurre.
        /// </summary>
        private bool TryChaseDecoy(Vector3 me, TeamState team)
        {
            foreach (var key in new System.Collections.Generic.List<Assets.Scripts.Items.CardboardPuck>(_decoyFooled.Keys))
                if (key == null || !key.enabled) _decoyFooled.Remove(key);

            foreach (var decoy in Assets.Scripts.Items.CardboardPuck.All)
            {
                if (decoy == null || (team != null && decoy.TeamIndex == team.Index)) continue;
                if (!_decoyFooled.TryGetValue(decoy, out bool fooled))
                {
                    fooled = Random.value < difficulty.decoyGullibility;
                    _decoyFooled[decoy] = fooled;
                }
                if (!fooled) continue;
                _moveTarget = decoy.Position + Flat(decoy.Velocity, false) * Mathf.Min(difficulty.anticipation, 0.3f);
                return true;
            }
            return false;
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
            // Sur un caddie, le dash l'enverrait vers le palet au lieu d'un adversaire
            if (IsRidingCart) return false;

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

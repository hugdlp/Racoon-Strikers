using System.Collections;
using System.Collections.Generic;
using Assets.Scripts.Core;
using Assets.Scripts.Player;
using Assets.Scripts.Tuning;
using UnityEngine;

namespace Assets.Scripts.Puck
{
    public enum PuckState { Free, Stopped, Swerving }

    [RequireComponent(typeof(Rigidbody))]
    public class PuckController : MonoBehaviour
    {
        /// <summary>Tous les palets actifs</summary>
        public static readonly List<PuckController> All = new();
        /// <summary>Le vrai palet du match (les palets en carton sont aussi dans All)</summary>
        public static PuckController Main => All.Find(p => !p.IsDecoy);

        /// <summary>
        /// Lance le palet dans une direction aléatoire au démarrage. Désactivé par le MatchController qui gère la mise en jeu.
        /// </summary>
        public bool LaunchOnStart { get; set; } = true;

        /// <summary>
        /// Vitesse minimale du palet (maintenue en permanence)
        /// </summary>
        [SerializeField] private float minSpeed = 10f;

        /// <summary>
        /// Vitesse à partir de laquelle le palet éjecte le joueur
        /// </summary>
        [SerializeField] private float ejectionSpeed = 15f;

        /// <summary>
        /// Coefficient de friction appliqué à chaque frame (0.99 = légère perte, 0.9 = forte)
        /// </summary>
        [SerializeField] private float friction = 0.99f;

        /// <summary>
        /// Vitesse d'interpolation vers la direction finale du tir (courbe). Plus élevé = courbe plus rapide
        /// </summary>
        [SerializeField] private float swerveStrength = 0.1f;

        /// <summary>
        /// Divise la vitesse du palet pour calculer la puissance de tir. Plus élevé = moins d'inertie transmise
        /// </summary>
        [SerializeField] private float puckSpeedInfluence = 5.0f;

        /// <summary>
        /// Rapidité avec laquelle le palet s'immobilise une fois stoppé par un joueur qui charge
        /// </summary>
        [SerializeField] private float stopBrake = 30f;

        /// <summary>
        /// Un tir qui part plus vite que ça (relancer un palet déjà lancé à pleine vitesse) est un tir ultra :
        /// il traverse les joueurs sans être dévié et éjecte ceux qu'il touche
        /// </summary>
        [SerializeField] private float ultraShotSpeed = 60f;

        /// <summary>Un tir ultra s'arrête à ce rebond sur un mur (2 = il garde un rebond, perdu au deuxième)</summary>
        [SerializeField] private float ultraMaxBounces = 2f;

        /// <summary>
        /// Un tir ultra qui a déjà parcouru plus que cette distance quand il touche un mur s'arrête dès ce rebond
        /// (but raté qui tape le mur adverse) ; en dessous, un petit rebond proche le garde
        /// </summary>
        [SerializeField] private float ultraBounceDistance = 6f;

        /// <summary>Vitesse du palet quand un rebond met fin au tir ultra (sous la vitesse d'éjection : il ne met plus KO)</summary>
        [SerializeField] private float ultraEndSpeed = 15f;

        /// <summary>
        /// Vitesse que le palet ne dépasse jamais (les tirs enchaînés sur un palet déjà rapide multiplient sa vitesse)
        /// </summary>
        [SerializeField] private float maxSpeed = 80f;

        /// <summary>
        /// Temps minimum entre deux pinchs d'un même joueur : sinon le pinch se rejoue à chaque frame tant que le palet est dans sa zone
        /// </summary>
        [SerializeField] private float pinchCooldown = 0.25f;

        /// <summary>
        /// Distance à laquelle un mur devant le palet dévie le pinch le long du mur (le palet coincé "gicle" sur le côté au lieu de rester bloqué)
        /// </summary>
        [SerializeField] private float pinchWallDistance = 0.6f;

        private Rigidbody _rb;
        private Renderer _renderer;
        private Color _originalColor;
        private Collider _lastHitStriker;
        private Collider _lastStopStriker;
        private float _ignoreHitEndTime;
        private float _ignoreStopEndTime;
        private Vector3 _lastFrameVelocity;
        private float _lastStrikeTime = float.NegativeInfinity;
        private Collider _lastPinchCollider;
        private float _lastPinchTime = float.NegativeInfinity;
        private float _lastStopEventTime = float.NegativeInfinity;
        private TuningBinding[] _tuning;
        private Collider _bodyCollider;
        private float _pendingSlow = 1f;
        private readonly List<Collider> _ignoredPlayers = new();
        private int _ultraBounces;          // rebonds sur un mur depuis le début du tir ultra
        private float _ultraDistance;       // distance parcourue depuis le début du tir ultra

        private PuckState _state = PuckState.Free;
        private Vector3 _targetVelocity;

        private Color _stoppedColor = Color.black;
        private Color _minSpeedColor = Color.red;
        private Color _maxSpeedColor = Color.orange;
        private Color _ejectionColor = Color.yellow;


        public Rigidbody Rb => _rb;
        /// <summary>Direction finale de la courbe en cours (tir)</summary>
        public Vector3 TargetVelocity => _targetVelocity;
        public float Friction => friction;
        public float SwerveStrength => swerveStrength;

        /// <summary>Couleur du palet à cette vitesse (arrêté, lent, rapide, met KO)</summary>
        public Color ColorForSpeed(float mag)
        {
            if (mag < 1) return _stoppedColor;
            if (mag < minSpeed) return _minSpeedColor;
            if (mag < ejectionSpeed) return _maxSpeedColor;
            return _ejectionColor;
        }

        public Collider LastStriker => _lastHitStriker;
        /// <summary>Vitesse au pas précédent (avant un choc)</summary>
        public Vector3 LastVelocity => _lastFrameVelocity;
        /// <summary>Palet en carton (objet leurre) : ne marque pas, ne met pas KO</summary>
        public bool IsDecoy { get; set; }
        /// <summary>Tir ultra en cours : traverse les joueurs et les éjecte</summary>
        public bool IsUltra { get; private set; }
        public float UltraShotSpeed => ultraShotSpeed;
        public bool CanEject => !IsDecoy && _lastFrameVelocity.magnitude > ejectionSpeed;
        /// <summary>Tiré (tir ou dash) il y a moins de 0.15 s : un joueur sonné bousculé dessus ne reprend pas ce tir</summary>
        public bool RecentlyStruck => Time.time < _lastStrikeTime + 0.15f;
        public float MinSpeed => minSpeed;
        public float EjectionSpeed => ejectionSpeed;
        public float MaxSpeed => maxSpeed;
        public float Speed => _rb.linearVelocity.magnitude;

        void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _bodyCollider = GetComponent<Collider>();
            _renderer = GetComponent<Renderer>();
            _originalColor = _renderer.material.color;
            _tuning = CreateTuningBindings();
            TuningBinding.ReportOrigins(_tuning);
        }

        void OnEnable()
        {
            All.Add(this);
            PhysicsTuning.Changed += ApplyTuning;
            ApplyTuning();
        }

        void OnDisable()
        {
            All.Remove(this);
            PhysicsTuning.Changed -= ApplyTuning;
        }

        private void ApplyTuning() => TuningBinding.ApplyAll(_tuning, PhysicsTuning.Active);

        /// <summary>Réglages physiques pilotables par une config PhysicsTuning (valeurs d'origine = celles du prefab / de la scène)</summary>
        public TuningBinding[] CreateTuningBindings() => new[]
        {
            new TuningBinding(nameof(PhysicsTuning.puckMinSpeed), () => minSpeed, v => minSpeed = v),
            new TuningBinding(nameof(PhysicsTuning.puckEjectionSpeed), () => ejectionSpeed, v => ejectionSpeed = v),
            new TuningBinding(nameof(PhysicsTuning.puckFriction), () => friction, v => friction = v),
            new TuningBinding(nameof(PhysicsTuning.puckSwerveStrength), () => swerveStrength, v => swerveStrength = v),
            new TuningBinding(nameof(PhysicsTuning.puckSpeedInfluence), () => puckSpeedInfluence, v => puckSpeedInfluence = v),
            new TuningBinding(nameof(PhysicsTuning.puckStopBrake), () => stopBrake, v => stopBrake = v),
            new TuningBinding(nameof(PhysicsTuning.puckUltraShotSpeed), () => ultraShotSpeed, v => ultraShotSpeed = v),
            new TuningBinding(nameof(PhysicsTuning.puckUltraMaxBounces), () => ultraMaxBounces, v => ultraMaxBounces = v),
            new TuningBinding(nameof(PhysicsTuning.puckUltraBounceDistance), () => ultraBounceDistance, v => ultraBounceDistance = v),
            new TuningBinding(nameof(PhysicsTuning.puckUltraEndSpeed), () => ultraEndSpeed, v => ultraEndSpeed = v),
            new TuningBinding(nameof(PhysicsTuning.puckMaxSpeed), () => maxSpeed, v => maxSpeed = v),
            new TuningBinding(nameof(PhysicsTuning.puckPinchCooldown), () => pinchCooldown, v => pinchCooldown = v),
            new TuningBinding(nameof(PhysicsTuning.puckPinchWallDistance), () => pinchWallDistance, v => pinchWallDistance = v),
        };

        void Start()
        {
            if (LaunchOnStart) LaunchRandomly();
        }

        /// <summary>Intensité 0..1 d'une vitesse : 0 sous la vitesse min, 1 à 1.5x la vitesse d'éjection</summary>
        public float SpeedToIntensity(float speed) => Mathf.InverseLerp(minSpeed * 0.5f, ejectionSpeed * 1.5f, speed);

        private PuckHitInfo MakeHitInfo(PuckHitKind kind, Collider playerCol, float intensity) => new PuckHitInfo
        {
            Puck = this,
            Player = playerCol != null ? playerCol.GetComponent<PlayerController>() : null,
            Kind = kind,
            Point = transform.position,
            Direction = _rb.linearVelocity.sqrMagnitude > 0.001f ? _rb.linearVelocity.normalized : Vector3.zero,
            Speed = _rb.linearVelocity.magnitude,
            Intensity = intensity,
        };

        void FixedUpdate()
        {
            if (_pendingSlow < 1f && !_rb.isKinematic) _rb.linearVelocity *= _pendingSlow;
            _pendingSlow = 1f;
            _lastFrameVelocity = _rb.linearVelocity;

            HandleColorWithSpeed();
            // Palet figé (après un but, avant l'engagement) : Unity ignore toute vitesse donnée à un corps kinematic
            if (_rb.isKinematic) return;
            ApplyFriction();
            if (IsUltra && _rb.linearVelocity.magnitude < ejectionSpeed) EndUltra();
            if (IsUltra)
            {
                _ultraDistance += _rb.linearVelocity.magnitude * Time.fixedDeltaTime;
                CheckUltraContacts();
            }

            switch (_state)
            {
                case PuckState.Stopped:
                    if (_rb.linearVelocity.sqrMagnitude > 0.0)
                        _rb.linearVelocity = Vector3.Lerp(_rb.linearVelocity, Vector3.zero, Time.deltaTime * stopBrake);
                    break;

                case PuckState.Swerving:
                    float currentMag = _rb.linearVelocity.magnitude;
                    _rb.linearVelocity = Vector3.Lerp(_rb.linearVelocity, _targetVelocity, swerveStrength * Time.fixedDeltaTime * currentMag / 4.0f).normalized * currentMag;
                    // if (Vector3.Angle(_rb.linearVelocity, _targetVelocity) < 1f) _state = PuckState.Free;
                    break;

                case PuckState.Free:
                    break;
            }
        }

        private void HandleColorWithSpeed()
        {
            _renderer.material.color = ColorForSpeed(_rb.linearVelocity.magnitude);
        }

        private void ApplyFriction()
        {
            float magnitude = _rb.linearVelocity.magnitude;
            // Plafond : rien ne fait aller le palet plus vite que maxSpeed (tirs enchaînés, rebonds)
            if (magnitude > maxSpeed)
            {
                _rb.linearVelocity *= maxSpeed / magnitude;
                magnitude = maxSpeed;
            }

            if (magnitude > minSpeed)
                _rb.linearVelocity *= friction;
            else if (_state == PuckState.Free)
                _rb.linearVelocity = _rb.linearVelocity.normalized * minSpeed;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (_rb.isKinematic) return;
            // Tir ultra qui percute un joueur non ignoré au départ (collider coupé pendant une éjection, réapparu ou arrivé
            // en cours d'ultra ; un collider désactivé perd son IgnoreCollision) : on l'ignore maintenant et on annule la
            // déviation du solveur, l'ultra traverse les joueurs. CheckUltraContacts gère l'éjection.
            if (IsUltra && _bodyCollider != null)
            {
                var hitPlayer = collision.collider.GetComponentInParent<PlayerController>();
                if (hitPlayer != null && hitPlayer.BodyCollider == collision.collider)
                {
                    Physics.IgnoreCollision(_bodyCollider, collision.collider, true);
                    if (!_ignoredPlayers.Contains(collision.collider)) _ignoredPlayers.Add(collision.collider);
                    _rb.linearVelocity = _lastFrameVelocity;
                    return;
                }
            }
            _state = PuckState.Free;
            var contact = collision.contacts[0];
            float impactSpeed = _lastFrameVelocity.magnitude;
            HandleWallReflection(contact.normal);
            HandleUltraBounce();

            GameEvents.RaisePuckBounced(new PuckBounceInfo
            {
                Puck = this,
                Other = collision.collider,
                Point = contact.point,
                Normal = contact.normal,
                Speed = impactSpeed,
                Intensity = SpeedToIntensity(impactSpeed),
            });
        }

        public bool CanBeHitBy(Collider col)
        {
            if (col == _lastHitStriker && Time.time < _ignoreHitEndTime) return false;
            _lastHitStriker = col;
            _ignoreHitEndTime = Time.time + 0.1f;
            return true;
        }

        /// <summary>
        /// Souffle d'une explosion (pétard) : le palet repart à cette vitesse, compté comme frappé par <paramref name="striker"/>
        /// (le but lui revient, et comme pour un tir le palet qu'il a soufflé ne le met pas KO). Sans effet sur un palet figé.
        /// </summary>
        public void ApplyBlast(Vector3 velocity, Collider striker)
        {
            if (_rb.isKinematic) return;
            velocity.y = 0f;
            _state = PuckState.Free;
            _rb.linearVelocity = velocity;
            _lastFrameVelocity = velocity;
            if (striker == null) return;
            _lastHitStriker = striker;
            _ignoreHitEndTime = Time.time + 0.1f;
        }

        /// <summary>
        /// Coup de batte : le palet part tout droit (pas de courbe) dans <paramref name="direction"/>, à <paramref name="speed"/>
        /// ou à sa vitesse d'arrivée si elle est plus grande (parer un tir ultra renvoie un ultra). Compté comme un tir du frappeur
        /// (but, KO, palet en carton qui casse). Marche aussi sur un palet arrêté par un adversaire qui charge (on le lui vole).
        /// </summary>
        public bool BatHit(PlayerController batter, Vector3 direction, float speed)
        {
            if (_rb.isKinematic || batter == null) return false;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f) return false;
            speed = Mathf.Max(speed, _rb.linearVelocity.magnitude, _lastFrameVelocity.magnitude);
            // Un ultra paré change de propriétaire : on le termine, il repart ultra au nom du frappeur.
            // La friction l'a ralenti depuis le tir (65 → ~55 m/s à l'autre bout du terrain) : on le remonte au seuil de l'ultra
            if (IsUltra)
            {
                EndUltra();
                if (!IsDecoy) speed = Mathf.Max(speed, ultraShotSpeed + 1f);
            }
            _state = PuckState.Free;
            _rb.linearVelocity = direction.normalized * speed;
            _lastFrameVelocity = _rb.linearVelocity;
            _lastHitStriker = batter.BodyCollider;
            _ignoreHitEndTime = Time.time + 0.1f;
            // Le dernier joueur qui l'a arrêté (celui qui le tenait en chargeant) ne le rattrape pas dans la foulée :
            // il le re-stopperait à la frame suivante (CanBeStopBy est refusé à ce même joueur pendant la fenêtre)
            _ignoreStopEndTime = Time.time + 0.3f;
            // Palet frappé à côté ou derrière le joueur : il repart à travers lui. Sans ça, il rebondit sur son corps
            // ou le joueur le « pince » (PinchPuck le relance à la vitesse min dans son axe)
            _batterImmune = batter.BodyCollider;
            _batterImmuneUntil = Time.time + BatterImmuneTime;
            if (_bodyCollider != null && _batterImmune != null && _batterImmune.enabled)
            {
                Physics.IgnoreCollision(_bodyCollider, _batterImmune, true);
                if (_restoreBatterCoroutine != null) StopCoroutine(_restoreBatterCoroutine);
                _restoreBatterCoroutine = StartCoroutine(RestoreBatterCollision(_batterImmune));
            }
            GameEvents.RaisePuckHit(MakeHitInfo(PuckHitKind.Shoot, batter.BodyCollider, 1f));
            if (!IsDecoy && speed >= ultraShotSpeed) StartUltra(batter.BodyCollider);
            return true;
        }

        private const float BatterImmuneTime = 0.25f;
        private Collider _batterImmune;
        private float _batterImmuneUntil;
        private Coroutine _restoreBatterCoroutine;

        /// <summary>Le frappeur à la batte ne touche pas le palet qu'il vient d'envoyer, le temps qu'il s'éloigne</summary>
        private bool IsBatterImmune(Collider col) => col != null && col == _batterImmune && Time.time < _batterImmuneUntil;

        private IEnumerator RestoreBatterCollision(Collider batter)
        {
            yield return new WaitForSeconds(BatterImmuneTime);
            _restoreBatterCoroutine = null;
            if (batter == null || _bodyCollider == null) yield break;
            // Parti en ultra : c'est la fin de l'ultra qui rétablira la collision (il ignore déjà tous les joueurs)
            if (IsUltra)
            {
                if (!_ignoredPlayers.Contains(batter)) _ignoredPlayers.Add(batter);
                yield break;
            }
            // Collider coupé entre-temps (frappeur éjecté) : Unity refuse la paire (erreur), elle sera neuve au réveil
            if (batter.enabled && batter.gameObject.activeInHierarchy) Physics.IgnoreCollision(_bodyCollider, batter, false);
        }

        /// <summary>Ralentit le palet au prochain pas physique (après le rebond qu'il calcule lui-même) : caddie</summary>
        public void SlowNextStep(float factor) => _pendingSlow = Mathf.Min(_pendingSlow, Mathf.Clamp01(factor));

        public bool CanBeStopBy(Collider col)
        {
            if (IsBatterImmune(col)) return false;
            if (col == _lastStopStriker && Time.time < _ignoreStopEndTime) return false;
            _lastStopStriker = col;
            _ignoreStopEndTime = Time.time + 0.2f;
            return true;
        }
        public void PinchPuck(Collider playerCol)
        {
            if (_rb.isKinematic || IsUltra || IsBatterImmune(playerCol)) return;
            // PinchPuck est appelé à chaque frame tant que le palet est dans la zone du joueur : un pinch par joueur et par pinchCooldown
            if (playerCol == _lastPinchCollider && Time.time < _lastPinchTime + pinchCooldown) return;
            var playerTransform = playerCol.transform;
            Vector3 directionToPuck = (transform.position - playerTransform.position).normalized;
            Vector3 lookAxis = playerTransform.right;
            Vector3 direction;

            if (_state == PuckState.Stopped)
            {
                _lastStopStriker = playerCol;
                _ignoreStopEndTime = Time.time + 0.2f;
                direction = lookAxis;
            }
            else
            {
                bool isFront = Vector3.Dot(directionToPuck, lookAxis) > -0.7;
                direction = isFront ? lookAxis : -lookAxis;
            }

            _rb.linearVelocity = minSpeed * AvoidWall(direction, lookAxis);
            _state = PuckState.Free;

            GameEvents.RaisePuckHit(MakeHitInfo(PuckHitKind.Pinch, playerCol, 0f));
            _lastPinchCollider = playerCol;
            _lastPinchTime = Time.time;
        }

        /// <summary>
        /// Pinch vers un mur tout proche : le palet repartirait dans le mur et reviendrait dans la zone du joueur (coincé).
        /// On l'envoie le long du mur, du côté où le joueur regarde, légèrement décollé du mur.
        /// </summary>
        private Vector3 AvoidWall(Vector3 direction, Vector3 lookAxis)
        {
            direction.y = 0f;
            direction.Normalize();
            if (pinchWallDistance <= 0f) return direction;

            foreach (var hit in _rb.SweepTestAll(direction, pinchWallDistance, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<PlayerController>() != null) continue; // un joueur n'est pas un mur
                Vector3 normal = hit.normal;
                normal.y = 0f;
                if (normal.sqrMagnitude < 0.0001f) continue;
                normal.Normalize();

                Vector3 tangent = Vector3.Cross(Vector3.up, normal);
                if (Vector3.Dot(tangent, lookAxis) < 0f) tangent = -tangent;
                return (tangent + normal * 0.2f).normalized;
            }
            return direction;
        }

        public (Vector3 baseDir, Vector3 targetDir, float spinDir) ComputeShootDirections(Collider playerCol)
        {
            var playerTransform = playerCol.transform;
            return ComputeShootDirections(playerTransform.position, playerTransform.right, playerTransform.forward);
        }

        /// <summary>
        /// Directions de tir pour un joueur hypothétique (position + axe de visée + axe latéral).
        /// Permet aux bots de tester des visées sans tourner le joueur.
        /// </summary>
        public (Vector3 baseDir, Vector3 targetDir, float spinDir) ComputeShootDirections(Vector3 playerPosition, Vector3 lookAxis, Vector3 sideAxis)
        {
            Vector3 directionToPuck = (transform.position - playerPosition).normalized;

            Vector3 shootA = new Vector3(directionToPuck.z, 0, -directionToPuck.x);
            Vector3 shootB = new Vector3(-directionToPuck.z, 0, directionToPuck.x);

            bool chooseA = Vector3.Dot(shootA, lookAxis) > Vector3.Dot(shootB, lookAxis);
            Vector3 choosedDir = chooseA ? shootA : shootB;
            Vector3 baseDir = Vector3.Lerp(choosedDir, lookAxis, 0.1f).normalized;
            Vector3 finalDir = Vector3.Reflect(baseDir, sideAxis).normalized;

            float shootAlignement = Vector3.Dot(baseDir, finalDir);
            Vector3 shootFinalA = new Vector3(baseDir.z, 0, -baseDir.x);
            Vector3 shootFinalB = new Vector3(-baseDir.z, 0, baseDir.x);
            bool chooseFinal = Vector3.Dot(shootFinalA, lookAxis) > Vector3.Dot(shootFinalB, lookAxis);
            finalDir = shootAlignement < 0
                ? chooseFinal ? shootFinalA : shootFinalB
                : finalDir;

            return (baseDir, finalDir, chooseA ? 1f : -1f);
        }

        public float ComputeShootSpeed(float power)
        {
            var computedPower = Mathf.Max(_lastFrameVelocity.magnitude / puckSpeedInfluence, 1) * power;
            return Mathf.Min(minSpeed * computedPower, maxSpeed);
        }

        /// <summary>
        /// Un tir ultra se gagne en relançant un palet qu'un AUTRE joueur a déjà lancé vite : jamais tout seul
        /// (palet sous contrôle, son propre tir qui revient, chocolat sur un palet lent). À appeler avant CanBeHitBy, qui change le dernier frappeur.
        /// </summary>
        private bool CanGoUltra(Collider shooter) =>
            !IsDecoy
            && _state != PuckState.Stopped
            && _lastHitStriker != null && _lastHitStriker != shooter
            && _lastFrameVelocity.magnitude > ejectionSpeed;

        /// <param name="chargeRatio">0..1, progression de la charge (sert à doser la juiciness)</param>
        public float ExecuteShoot(Collider playerCol, float power, float chargeRatio = 0f)
        {
            var (baseDir, finalDir, spinDir) = ComputeShootDirections(playerCol);
            bool canGoUltra = CanGoUltra(playerCol);
            // Un tir ultra ne se dévie pas
            if (_rb.isKinematic || IsUltra || !CanBeHitBy(playerCol)) return spinDir;

            float speed = ComputeShootSpeed(power);

            _rb.linearVelocity = baseDir * speed;
            _targetVelocity = finalDir * speed;
            _state = PuckState.Swerving;
            _lastStrikeTime = Time.time;

            GameEvents.RaisePuckHit(MakeHitInfo(PuckHitKind.Shoot, playerCol, Mathf.Max(chargeRatio, SpeedToIntensity(speed))));
            if (canGoUltra && speed >= ultraShotSpeed) StartUltra(playerCol);
            return spinDir;
        }

        /// <param name="includeFriction">Applique la friction comme FixedUpdate (trajectoire réelle, plus courte).
        /// Sans friction la trajectoire va plus loin que la réalité.</param>
        public Vector3[] SimulateSwerve(Vector3 baseDir, Vector3 targetDir, float speed, int steps = 30, bool includeFriction = false)
        {
            Vector3[] points = new Vector3[steps];
            Vector3 pos = transform.position;
            Vector3 velocity = baseDir * speed;
            Vector3 targetVelocity = targetDir * speed;

            for (int i = 0; i < steps; i++)
            {
                if (includeFriction && velocity.magnitude > minSpeed) velocity *= friction;
                float mag = velocity.magnitude;
                velocity = Vector3.Lerp(velocity, targetVelocity, swerveStrength * Time.fixedDeltaTime * mag / 4.0f).normalized * mag;
                pos += velocity * Time.fixedDeltaTime;
                points[i] = pos;
            }

            return points;
        }

        /// <summary>
        /// Positions futures du palet depuis son état actuel, un point par pas physique : même formule que FixedUpdate
        /// (friction, vitesse minimale, courbe du tir, freinage s'il est stoppé), rebonds simples sur les murs.
        /// Sert à la visée du dash.
        /// </summary>
        public void PredictTrajectory(float duration, List<Vector3> points, int wallMask)
        {
            points.Clear();
            Vector3 pos = _rb.position;
            Vector3 velocity = _rb.linearVelocity;
            if (_rb.isKinematic) velocity = Vector3.zero;
            float dt = Time.fixedDeltaTime;
            int steps = Mathf.Clamp(Mathf.CeilToInt(duration / dt), 1, 600);
            var body = GetComponent<Collider>();
            float radius = body != null ? Mathf.Min(body.bounds.extents.x, body.bounds.extents.z) : 0.1f;

            // État local : comme OnCollisionEnter, un rebond fait passer le palet en Free (fin de la courbe du tir)
            // sans toucher au vrai _state
            var state = _rb.isKinematic ? PuckState.Free : _state;

            for (int i = 0; i < steps; i++)
            {
                if (velocity.magnitude > minSpeed) velocity *= friction;
                else if (state == PuckState.Free && velocity.sqrMagnitude > 0.0001f) velocity = velocity.normalized * minSpeed;

                if (state == PuckState.Stopped) velocity = Vector3.Lerp(velocity, Vector3.zero, dt * stopBrake);
                else if (state == PuckState.Swerving)
                {
                    float mag = velocity.magnitude;
                    velocity = Vector3.Lerp(velocity, _targetVelocity, swerveStrength * dt * mag / 4.0f).normalized * mag;
                }

                Vector3 move = velocity * dt;
                if (move.sqrMagnitude > 0f && Physics.SphereCast(pos, radius, move.normalized, out var hit, move.magnitude, wallMask, QueryTriggerInteraction.Ignore))
                {
                    velocity = Vector3.Reflect(velocity, new Vector3(hit.normal.x, 0f, hit.normal.z).normalized);
                    // Comme HandleWallReflection : le palet repart au moins à la vitesse min
                    velocity = velocity.normalized * Mathf.Max(velocity.magnitude, minSpeed);
                    state = PuckState.Free;
                }
                else pos += move;
                points.Add(pos);
            }
        }

        private void OnDrawGizmos()
        {
            if (!Application.isPlaying || _rb == null || _state != PuckState.Swerving) return;

            Gizmos.color = Color.red;
            Gizmos.DrawRay(transform.position, _rb.linearVelocity.normalized * 3f);

            Gizmos.color = Color.green;
            Gizmos.DrawRay(transform.position, _targetVelocity.normalized * 3f);
        }

        private void HandleWallReflection(Vector3 normal)
        {
            float speedBefore = Mathf.Max(_lastFrameVelocity.magnitude, minSpeed);

            Vector3 reflectDir = Vector3.Reflect(_lastFrameVelocity.normalized, normal);
            if (Vector3.Dot(reflectDir, normal) < 0.02f || Vector3.Dot(_lastFrameVelocity, reflectDir) < -0.98f)
            {
                Vector3 tangent = Vector3.Cross(normal, Vector3.up);
                reflectDir = Vector3.Slerp(reflectDir, normal + (tangent * 0.05f), 0.05f).normalized;
            }
            _rb.linearVelocity = reflectDir * speedBefore;
            _rb.position += normal * 0.01f;
        }

        public void ExecuteDashShoot(Vector3 dashDirection, Collider playerCol, float power)
        {
            bool canGoUltra = CanGoUltra(playerCol);
            if (_rb.isKinematic || IsUltra || !CanBeHitBy(playerCol)) return;

            // Vector3 directionToPuck = (transform.position - playerCol.transform.position).normalized;
            // if (Vector3.Dot(dashDirection, directionToPuck) < 0) return;

            // float precision = Mathf.Abs(Vector3.Dot(dashDirection, directionToPuck));
            // Vector3 reflectDir = Vector3.Reflect(_lastFrameVelocity.normalized, dashDirection);
            // Vector3 dashVelocity = Vector3.Lerp(reflectDir, dashDirection, 1).normalized;

            _rb.linearVelocity = Mathf.Min(minSpeed * power, maxSpeed) * dashDirection;
            // Le dash envoie tout droit : la courbe d'un tir précédent ne doit pas continuer
            _state = PuckState.Free;
            _lastStrikeTime = Time.time;

            GameEvents.RaisePuckHit(MakeHitInfo(PuckHitKind.DashShoot, playerCol, SpeedToIntensity(_rb.linearVelocity.magnitude)));
            if (canGoUltra && _rb.linearVelocity.magnitude >= ultraShotSpeed) StartUltra(playerCol);
        }

        #region Tir ultra
        /// <summary>Tir ultra : le palet traverse les joueurs (collisions ignorées) jusqu'à repasser sous la vitesse d'éjection</summary>
        private void StartUltra(Collider striker)
        {
            IsUltra = true;
            _ultraBounces = 0;
            _ultraDistance = 0f;
            foreach (var player in PlayerController.All)
            {
                var body = player.BodyCollider;
                // Collider coupé (joueur éjecté / hors jeu) : Unity refuse la paire et l'oublierait au réveil,
                // OnCollisionEnter le rattrape s'il réapparaît pendant l'ultra
                if (body == null || _bodyCollider == null || !body.enabled || !body.gameObject.activeInHierarchy) continue;
                Physics.IgnoreCollision(_bodyCollider, body, true);
                _ignoredPlayers.Add(body);
            }
            GameEvents.RaiseUltraShot(this, striker != null ? striker.GetComponent<PlayerController>() : null);
        }

        private void EndUltra()
        {
            // Un collider coupé entre-temps (victime de l'ultra en plein envol) a déjà perdu l'état ignoré : rien à rétablir,
            // et l'appel sur un collider désactivé loggue une erreur
            foreach (var body in _ignoredPlayers)
                if (body != null && _bodyCollider != null && body.enabled && body.gameObject.activeInHierarchy)
                    Physics.IgnoreCollision(_bodyCollider, body, false);
            _ignoredPlayers.Clear();
            IsUltra = false;
        }

        /// <summary>
        /// Rebond d'un tir ultra sur un mur : il s'arrête au rebond ultraMaxBounces, ou dès ce rebond s'il a déjà parcouru
        /// ultraBounceDistance (but raté qui tape le mur d'en face). Le palet repart alors à ultraEndSpeed : il ne met plus KO.
        /// </summary>
        private void HandleUltraBounce()
        {
            if (!IsUltra) return;
            _ultraBounces++;
            if (_ultraBounces < ultraMaxBounces && _ultraDistance <= ultraBounceDistance) return;

            EndUltra();
            float speed = _rb.linearVelocity.magnitude;
            if (speed > ultraEndSpeed && speed > 0.0001f)
            {
                _rb.linearVelocity *= ultraEndSpeed / speed;
                _lastFrameVelocity = _rb.linearVelocity; // le KO se lit sur cette vitesse : plus de KO dès ce rebond
            }
        }

        /// <summary>Distance au centre d'un joueur sous laquelle un tir ultra le touche</summary>
        private const float UltraHitRadius = 0.45f;

        /// <summary>
        /// À cette vitesse le palet avance de plus d'un demi-mètre par pas : il traverserait les petites zones des joueurs
        /// sans les déclencher. On teste donc tout le segment parcouru pendant le pas.
        /// </summary>
        private void CheckUltraContacts()
        {
            Vector3 from = _rb.position;
            Vector3 to = from + _rb.linearVelocity * Time.fixedDeltaTime;
            from.y = to.y = 0f;
            Vector3 segment = to - from;
            foreach (var player in PlayerController.All.ToArray())
            {
                if (!IsUltra) return;
                Vector3 p = player.transform.position;
                p.y = 0f;
                float t = segment.sqrMagnitude > 0f ? Mathf.Clamp01(Vector3.Dot(p - from, segment) / segment.sqrMagnitude) : 0f;
                if (Vector3.Distance(p, from + segment * t) <= UltraHitRadius) HandleUltraContact(player);
            }
        }

        /// <summary>Un joueur se trouve sur la route d'un tir ultra : il est éjecté, le palet continue sans être dévié</summary>
        public void HandleUltraContact(PlayerController player)
        {
            if (!IsUltra || player == null || player.BodyCollider == _lastHitStriker || !player.CanBeEjected) return;
            var settings = Assets.Scripts.Items.ItemsTuningController.Config.canThrower;
            Vector3 direction = _rb.linearVelocity;
            player.Eject(direction, settings.knockbackSpeed * 1.2f, settings.knockbackTime, settings.outTime, true, settings.respawnImmunity,
                () => Assets.Scripts.Match.MatchController.Instance != null ? Assets.Scripts.Match.MatchController.Instance.GetRespawn(player) : (player.transform.position, -direction),
                settings.flightHeight);
            GameEvents.RaiseUltraHit(this, player);
        }
        #endregion

        public PuckState State => _state;

        public void SetState(PuckState newState)
        {
            if (_rb.isKinematic) return; // palet figé : les joueurs ne peuvent pas le stopper / libérer
            if (IsUltra && newState == PuckState.Stopped) return; // un tir ultra ne s'arrête pas
            bool justStopped = newState == PuckState.Stopped && _state != PuckState.Stopped;
            bool released = _state == PuckState.Stopped && newState == PuckState.Free;
            _state = newState;
            if (released) RelaunchIfStill();

            // Plusieurs joueurs qui chargent autour du palet le font alterner Stopped/Free à chaque frame : une notification max par 0.3s
            if (justStopped && Time.time > _lastStopEventTime + 0.3f)
            {
                _lastStopEventTime = Time.time;
                GameEvents.RaisePuckHit(MakeHitInfo(PuckHitKind.Stop, _lastStopStriker, SpeedToIntensity(_lastFrameVelocity.magnitude)));
            }
        }

        public void Reset()
        {
            if (_state != PuckState.Stopped) return;
            _state = PuckState.Free;
            RelaunchIfStill();
        }

        /// <summary>
        /// Palet libéré après un arrêt long (le freinage l'a mis à zéro) : sans direction, ApplyFriction ne peut pas lui
        /// rendre la vitesse min et il resterait immobile pour toujours (joueur tenant le palet éjecté / enfermé).
        /// On le relance au hasard, comme à l'engagement. Un palet qui bouge encore garde sa direction (ApplyFriction).
        /// </summary>
        private void RelaunchIfStill()
        {
            if (_rb.isKinematic || _rb.linearVelocity.sqrMagnitude > 1e-6f) return;
            Vector2 rd = Random.insideUnitCircle.normalized;
            _rb.linearVelocity = new Vector3(rd.x, 0, rd.y) * minSpeed;
        }

        public void LaunchRandomly()
        {
            StartCoroutine(LaunchRandomlyCoroutine());
        }

        private IEnumerator LaunchRandomlyCoroutine()
        {
            _rb.isKinematic = false;
            _state = PuckState.Free;
            yield return null;
            // Refigé entre-temps (but, nouvelle mise en jeu) : rien à lancer
            if (_rb.isKinematic) yield break;
            Vector2 rd = Random.insideUnitCircle.normalized;
            _rb.linearVelocity = new Vector3(rd.x, 0, rd.y) * minSpeed;
        }

        /// <summary>Immobilise le palet sur place (kinematic) jusqu'au prochain LaunchRandomly</summary>
        public void Freeze()
        {
            if (IsUltra) EndUltra();
            _state = PuckState.Stopped;
            // Déjà kinematic (figé deux fois) : Unity refuse de toucher sa vélocité
            if (!_rb.isKinematic) _rb.linearVelocity = Vector3.zero;
            _rb.isKinematic = true;
            _lastFrameVelocity = Vector3.zero;
        }

        public void ResetPos()
        {
            Freeze();
            transform.position = Vector3.zero;
            // Nouvelle mise en jeu : le frappeur de la manche d'avant ne doit pas marquer avec un palet que personne n'a
            // touché (en FFA un palet sans frappeur ne donne de point à personne). Pas dans Freeze : OnGoal lit LastStriker
            // juste avant de figer, et Freeze sert aussi ailleurs.
            _lastHitStriker = null;
            _lastStopStriker = null;
        }

        /// <summary>Replace le palet immobile (kinematic) à une position, en attente de LaunchRandomly</summary>
        public void ResetPos(Vector3 position)
        {
            position.y = transform.position.y;
            ResetPos();
            _rb.position = position;
            transform.position = position;
            _lastFrameVelocity = Vector3.zero;
        }
    }

}
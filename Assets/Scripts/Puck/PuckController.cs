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

        private Rigidbody _rb;
        private Renderer _renderer;
        private Color _originalColor;
        private Collider _lastHitStriker;
        private Collider _lastStopStriker;
        private float _ignoreHitEndTime;
        private float _ignoreStopEndTime;
        private Vector3 _lastFrameVelocity;
        private Collider _lastPinchCollider;
        private float _lastPinchTime = float.NegativeInfinity;
        private float _lastStopEventTime = float.NegativeInfinity;
        private TuningBinding[] _tuning;

        private PuckState _state = PuckState.Free;
        private Vector3 _targetVelocity;

        private Color _stoppedColor = Color.black;
        private Color _minSpeedColor = Color.red;
        private Color _maxSpeedColor = Color.orange;
        private Color _ejectionColor = Color.yellow;


        public Rigidbody Rb => _rb;
        public Collider LastStriker => _lastHitStriker;
        public bool CanEject => _lastFrameVelocity.magnitude > ejectionSpeed;
        public float MinSpeed => minSpeed;
        public float EjectionSpeed => ejectionSpeed;
        public float Speed => _rb.linearVelocity.magnitude;

        void Awake()
        {
            _rb = GetComponent<Rigidbody>();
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
            _lastFrameVelocity = _rb.linearVelocity;

            HandleColorWithSpeed();
            // Palet figé (après un but, avant l'engagement) : Unity ignore toute vitesse donnée à un corps kinematic
            if (_rb.isKinematic) return;
            ApplyFriction();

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
            var mag = _rb.linearVelocity.magnitude;
            if (mag < 1)
            {
                _renderer.material.color = _stoppedColor;
            }
            else if (mag < minSpeed)
            {
                _renderer.material.color = _minSpeedColor;
            }
            else if (mag >= minSpeed && mag < ejectionSpeed)
            {
                _renderer.material.color = _maxSpeedColor;
            }
            else
            {
                _renderer.material.color = _ejectionColor;
            }
        }

        private void ApplyFriction()
        {
            if (_rb.linearVelocity.magnitude > minSpeed)
                _rb.linearVelocity *= friction;
            else if (_state == PuckState.Free)
                _rb.linearVelocity = _rb.linearVelocity.normalized * minSpeed;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (_rb.isKinematic) return;
            _state = PuckState.Free;
            var contact = collision.contacts[0];
            float impactSpeed = _lastFrameVelocity.magnitude;
            HandleWallReflection(contact.normal);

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

        public bool CanBeStopBy(Collider col)
        {
            if (col == _lastStopStriker && Time.time < _ignoreStopEndTime) return false;
            _lastStopStriker = col;
            _ignoreStopEndTime = Time.time + 0.2f;
            return true;
        }
        public void PinchPuck(Collider playerCol)
        {
            if (_rb.isKinematic) return;
            var playerTransform = playerCol.transform;
            Vector3 directionToPuck = (transform.position - playerTransform.position).normalized;
            Vector3 lookAxis = playerTransform.right;

            if (_state == PuckState.Stopped)
            {
                _lastStopStriker = playerCol;
                _ignoreStopEndTime = Time.time + 0.2f;
                _rb.linearVelocity = minSpeed * lookAxis;
            }
            else
            {
                bool isFront = Vector3.Dot(directionToPuck, lookAxis) > -0.7;
                _rb.linearVelocity = minSpeed * (isFront ? lookAxis : -lookAxis);
            }

            _state = PuckState.Free;

            // PinchPuck est appelé à chaque frame tant que le palet touche le joueur : on ne notifie qu'une fois par contact
            if (playerCol != _lastPinchCollider || Time.time > _lastPinchTime + 0.2f)
                GameEvents.RaisePuckHit(MakeHitInfo(PuckHitKind.Pinch, playerCol, 0f));
            _lastPinchCollider = playerCol;
            _lastPinchTime = Time.time;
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
            return minSpeed * computedPower;
        }

        /// <param name="chargeRatio">0..1, progression de la charge (sert à doser la juiciness)</param>
        public float ExecuteShoot(Collider playerCol, float power, float chargeRatio = 0f)
        {
            var (baseDir, finalDir, spinDir) = ComputeShootDirections(playerCol);
            if (_rb.isKinematic || !CanBeHitBy(playerCol)) return spinDir;

            float speed = ComputeShootSpeed(power);

            _rb.linearVelocity = baseDir * speed;
            _targetVelocity = finalDir * speed;
            _state = PuckState.Swerving;

            GameEvents.RaisePuckHit(MakeHitInfo(PuckHitKind.Shoot, playerCol, Mathf.Max(chargeRatio, SpeedToIntensity(speed))));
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
            if (_rb.isKinematic || !CanBeHitBy(playerCol)) return;

            // Vector3 directionToPuck = (transform.position - playerCol.transform.position).normalized;
            // if (Vector3.Dot(dashDirection, directionToPuck) < 0) return;

            // float precision = Mathf.Abs(Vector3.Dot(dashDirection, directionToPuck));
            // Vector3 reflectDir = Vector3.Reflect(_lastFrameVelocity.normalized, dashDirection);
            // Vector3 dashVelocity = Vector3.Lerp(reflectDir, dashDirection, 1).normalized;

            _rb.linearVelocity = minSpeed * power * dashDirection;

            GameEvents.RaisePuckHit(MakeHitInfo(PuckHitKind.DashShoot, playerCol, SpeedToIntensity(_rb.linearVelocity.magnitude)));
        }

        public PuckState State => _state;

        public void SetState(PuckState newState)
        {
            if (_rb.isKinematic) return; // palet figé : les joueurs ne peuvent pas le stopper / libérer
            bool justStopped = newState == PuckState.Stopped && _state != PuckState.Stopped;
            _state = newState;

            // Plusieurs joueurs qui chargent autour du palet le font alterner Stopped/Free à chaque frame : une notification max par 0.3s
            if (justStopped && Time.time > _lastStopEventTime + 0.3f)
            {
                _lastStopEventTime = Time.time;
                GameEvents.RaisePuckHit(MakeHitInfo(PuckHitKind.Stop, _lastStopStriker, SpeedToIntensity(_lastFrameVelocity.magnitude)));
            }
        }

        public void Reset()
        {
            if (_state == PuckState.Stopped) _state = PuckState.Free;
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
            Vector2 rd = Random.insideUnitCircle.normalized;
            _rb.linearVelocity = new Vector3(rd.x, 0, rd.y) * minSpeed;
        }

        /// <summary>Immobilise le palet sur place (kinematic) jusqu'au prochain LaunchRandomly</summary>
        public void Freeze()
        {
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
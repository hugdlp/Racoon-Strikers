using System;
using System.Collections;
using Assets.Scripts.PlayerZones;
using Assets.Scripts.Puck;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Assets.Scripts.Player
{
    public enum PlayerState { Default, Dashing, Charging, Shooting, Gliding, Straff, KO }

    public class PlayerController : MonoBehaviour
    {
        [Header("Settings")]
        /// <summary>Vitesse de déplacement normale</summary>
        [SerializeField] private float speed = 15f;
        /// <summary>Vitesse de déplacement pendant le dash</summary>
        [SerializeField] private float dashSpeed = 25f;
        [SerializeField] private float straffSpeed = 25f;

        /// <summary>Vitesse de déplacement pendant la glissade</summary>
        [SerializeField] private float glideSpeed = 20f;
        /// <summary>Durée max en secondes en dessous de laquelle le tir est considéré comme un tap (tir faible instantané)</summary>
        [SerializeField] private float tapThreshold = 0.2f;
        /// <summary>Durée max de la charge en secondes (100% = shootMaxPower)</summary>
        [SerializeField] private float maxChargeTime = 1.0f;
        /// <summary>Durée en secondes pour atteindre la trajectoire complète (60 steps)</summary>
        [SerializeField] private float maxSwerveFeedbackTime = 1.0f;
        /// <summary>Durée max du dash en secondes</summary>
        [SerializeField] private float dashTime = 1.0f;
        [SerializeField] private float strafTime = 0.1f;
        /// <summary>Durée max de la glissade en secondes</summary>
        [SerializeField] private float glideTime = 1.0f;
        /// <summary>Puissance de tir minimale (tap ou début de charge)</summary>
        [SerializeField] private float shootMinPower = 1.0f;
        /// <summary>Puissance de tir maximale (charge complète)</summary>
        [SerializeField] private float shootMaxPower = 1.0f;
        /// <summary>Puissance transmise au palet lors d'un dash</summary>
        [SerializeField] private float dashPower = 1.0f;
        /// <summary>Friction lors de la glissade</summary>
        [SerializeField] private float glideFriction = 0.95f;
        [SerializeField] private float glideCurveStrength = 1;

        [Header("Cooldowns")]
        /// <summary>Temps minimum entre deux dashs</summary>
        [SerializeField] private float dashCooldown = 0.5f;
        /// <summary>Temps minimum entre deux tirs</summary>
        [SerializeField] private float shootCooldown = 0.3f;

        [Header("References")]
        [SerializeField] private ShootTriggerController shootTrigger;
        [SerializeField] private DashTriggerController dashTrigger;
        [SerializeField] private DashShootTriggerController dashShootTrigger;
        [SerializeField] private StraffTriggerController straffTrigger;
        [SerializeField] private StopTriggerController stopTrigger;
        [SerializeField] private PlayerVisuals visuals;
        [SerializeField] private LineRenderer swerveTraj;

        private Rigidbody _rb;
        private BoxCollider _collider;

        private PlayerState _state = PlayerState.Default;
        private Vector2 _moveInput;
        private float _chargeStartTime;
        private float _chargeElapsedTime;
        private float _glideElapsedTime;
        private float _glideCurrentSpeed;
        private float _aimElapsedTime;
        private float _nextDashTime;
        private float _nextShootTime;
        private bool _wantsToCharge;
        private bool _wantsToDash;
        private Vector3 _dashDirection;
        private bool _dashPuckHit;
        private int _playerID;
        private Coroutine _straffCoroutine;
        private Coroutine _dashCoroutine;

        public PlayerState State => _state;
        public bool IsCharging => _chargeElapsedTime > tapThreshold;

        void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _collider = GetComponent<BoxCollider>();
        }

        public void OnPlayerJoined(PlayerInput input)
        {
            _playerID = input.playerIndex;
            transform.position = (_playerID % 2 == 0) ? new Vector3(-5, 0.164f, 0) : new Vector3(5, 0.164f, 0);
        }

        void Update()
        {
            switch (_state)
            {
                case PlayerState.Charging:
                    visuals.Charge(_chargeElapsedTime / maxChargeTime);
                    HandleChargeLogic();
                    HandleChargeSwerve();
                    break;
                case PlayerState.Default:
                    visuals.SetDefault();
                    HandlePuckCollision();
                    HandleChargeIntention();
                    _straffCoroutine = null;
                    break;
                case PlayerState.Dashing:
                    visuals.Dash();
                    HandleChargeIntention();
                    break;
                case PlayerState.Straff:
                    visuals.Dash();
                    HandleChargeIntention();
                    break;
                case PlayerState.Shooting:
                    visuals.Shoot();
                    HandleChargeIntention();
                    break;
                case PlayerState.KO:

                    break;
                case PlayerState.Gliding:
                    visuals.Dash();
                    HandlePuckCollision();
                    HandleChargeIntention();
                    break;
            }
        }

        void OnCollisionEnter(Collision collision)
        {
            if (_state == PlayerState.Gliding || _state == PlayerState.Dashing)
            {
                if (_dashCoroutine != null) StopCoroutine(_dashCoroutine);
                _state = PlayerState.Default;

            }
        }

        void FixedUpdate()
        {
            switch (_state)
            {
                case PlayerState.Charging:
                    ApplyMovement();
                    break;
                case PlayerState.Default:
                    ApplyMovement();
                    break;
                case PlayerState.Straff:
                    ApplyStraffMovement();
                    break;
                case PlayerState.Dashing:
                    HandleDashMovement();
                    break;
                case PlayerState.Shooting:
                    ApplyMovement();
                    break;
                case PlayerState.Gliding:
                    ApplyGliding();
                    break;
            }
        }

        private void HandleChargeLogic()
        {
            float duration = Time.time - _chargeStartTime;
            _chargeElapsedTime = duration;
            if (duration > tapThreshold) visuals.PulseScale(duration / maxChargeTime);


            //puck logic
            if (!_wantsToCharge) return;

            if (stopTrigger.PuckExitedFlag && stopTrigger.Puck.State == PuckState.Stopped)
            {
                stopTrigger.Puck.SetState(PuckState.Free);
                return;
            }

            if (stopTrigger.HasPuck)
            {
                if (!stopTrigger.Puck.CanBeStopBy(_collider)) return;
                stopTrigger.Puck.SetState(PuckState.Stopped);
            }
        }

        private void HandleChargeSwerve()
        {
            if (!shootTrigger.HasPuck)
            {
                swerveTraj.enabled = false;
                return;
            }

            //min et max
            _aimElapsedTime += Time.deltaTime;
            var simulatedSteps = (int)Math.Max(60 * Math.Min(_aimElapsedTime / maxSwerveFeedbackTime, 1), 10);

            var (baseDir, targetDir, spinDir) = shootTrigger.Puck.ComputeShootDirections(_collider);
            var speed = shootTrigger.Puck.ComputeShootSpeed(ComputeChargePower());
            var points = shootTrigger.Puck.SimulateSwerve(baseDir, targetDir, speed, simulatedSteps);

            swerveTraj.positionCount = points.Length;
            swerveTraj.SetPositions(points);
            swerveTraj.enabled = true;
        }

        private void HandleChargeIntention()
        {
            if (_wantsToCharge
                && Time.time >= _nextShootTime
                && _state != PlayerState.Charging
                && _state != PlayerState.Dashing)
            {
                _state = PlayerState.Charging;
                _chargeStartTime = Time.time;
                _chargeElapsedTime = 0;
            }

            _aimElapsedTime = 0;
            swerveTraj.enabled = false;
        }

        private void HandlePuckCollision()
        {
            if (stopTrigger.HasPuck)
            {
                if (stopTrigger.Puck.CanEject && stopTrigger.Puck.LastStriker != _collider) KnockOut();
                stopTrigger.Puck.PinchPuck(_collider);
            }
        }

        private void ApplyMovement()
        {
            Vector3 moveDir = new Vector3(_moveInput.x, 0, _moveInput.y);
            float currentSpeed = speed;
            if (_state == PlayerState.Charging)
            {
                if (stopTrigger.HasPuck)
                {
                    currentSpeed = 0;
                }
                else
                {
                    currentSpeed = speed * 0.2f;
                }
            }

            _rb.linearVelocity = moveDir * currentSpeed;

            if (moveDir != Vector3.zero)
                transform.right = Vector3.Slerp(transform.right, moveDir, Time.deltaTime * 20f);
        }

        private void ApplyStraffMovement()
        {
            if (_straffCoroutine != null) return;
            _straffCoroutine = StartCoroutine(StraffCoroutine());
        }

        private void ApplyGliding()
        {
            if (!_wantsToDash)
            {
                _state = PlayerState.Default;
                return;
            }

            Vector3 moveDir = new Vector3(_moveInput.x, 0, _moveInput.y);
            Vector3 dashRight = Vector3.Cross(Vector3.up, _dashDirection).normalized;
            float lateralInput = Vector3.Dot(moveDir, dashRight);
            _dashDirection = (_dashDirection + dashRight * (lateralInput * glideCurveStrength * Time.deltaTime)).normalized;


            if (_glideElapsedTime <= 0)
            {
                _glideCurrentSpeed = glideSpeed;

            }
            else
            {
                _glideCurrentSpeed *= Mathf.Pow(glideFriction, Time.deltaTime);
            }

            transform.right = _dashDirection;
            _rb.linearVelocity = _glideCurrentSpeed * _dashDirection;

            _glideElapsedTime += Time.deltaTime;
            if (_glideElapsedTime > glideTime) _state = PlayerState.Default;
        }

        private void HandleDashMovement()
        {
            if (stopTrigger.HasPuck && shootTrigger.Puck.State == PuckState.Stopped)
            {
                stopTrigger.Puck.PinchPuck(_collider);
                return;
            }
            if (_dashPuckHit) return;
            if (dashShootTrigger.HasPuck)
            {
                var computedDashTime = ComputeDashTime(dashTime, dashTrigger.Puck);
                var dashRatio = computedDashTime / dashTime;
                var minDashPower = dashPower / 3f;
                var computedDashPower = dashShootTrigger.Puck.State == PuckState.Stopped ? minDashPower : Math.Max(minDashPower, dashPower * dashRatio);

                dashShootTrigger.Puck.ExecuteDashShoot(_dashDirection, _collider, computedDashPower);
                _dashPuckHit = true;
            }
        }

        public void KnockOut()
        {
            visuals.SetDefault();
            visuals.ResetScale();
            _rb.linearVelocity = Vector3.zero;
            _state = PlayerState.KO;
            StartCoroutine(visuals.KOCoroutine(() => _state = PlayerState.Default));
            _dashPuckHit = false;
        }

        #region Input Handlers
        public void OnMove(InputAction.CallbackContext context) => _moveInput = context.ReadValue<Vector2>();

        public void OnShoot(InputAction.CallbackContext context)
        {
            if (context.performed)
            {
                _wantsToCharge = true;
            }
            else if (context.canceled)
            {
                _wantsToCharge = false;
                if (_state == PlayerState.Charging)
                {
                    float duration = (float)(Time.time - _chargeStartTime);
                    ExecuteShootSequence(ComputeChargePower());
                    visuals.ResetScale();
                    _nextShootTime = Time.time + shootCooldown;
                }
            }
        }


        public void OnDash(InputAction.CallbackContext context)
        {
            if (context.performed && (_state == PlayerState.Default || _state == PlayerState.Charging) && Time.time >= _nextDashTime)
            {
                _nextDashTime = Time.time + dashCooldown;
                _dashCoroutine = StartCoroutine(DashCoroutine());
                _glideElapsedTime = 0;
                _wantsToDash = true;
            }

            if (context.canceled)
            {
                _wantsToDash = false;
            }
        }
        #endregion

        private void ExecuteShootSequence(float power)
        {
            _state = PlayerState.Shooting;
            float spinDir = 1;

            StartCoroutine(ExpandCoroutine());



            if (shootTrigger.HasPuck)
            {
                spinDir = shootTrigger.Puck.ExecuteShoot(_collider, power);
            }
            else if (straffTrigger.HasPuck)
            {
                spinDir = straffTrigger.Puck.ExecuteShoot(_collider, shootMinPower);
                _state = PlayerState.Straff;
            }

            StartCoroutine(visuals.SpinCoroutine(spinDir, () => _state = PlayerState.Default));
        }

        private Vector3 ComputeDashDirection(PuckController puck, float predictionTime = 0.08f)
        {
            Vector3 predictedPuckPos = puck.transform.position + (puck.Rb.linearVelocity * predictionTime);

            Vector3 dashDir = (predictedPuckPos - transform.position).normalized;

            return new Vector3(dashDir.x, 0, dashDir.z);
        }

        private float ComputeDashTime(float dashMaxTime, PuckController puck)
        {
            float dist = Vector3.Distance(transform.position, puck.transform.position);
            return dashMaxTime * Mathf.Max(Mathf.Clamp01(dist), 0.05f);
        }

        private float ComputeChargePower()
        {
            float duration = Time.time - _chargeStartTime;
            return duration < tapThreshold
                ? shootMinPower
                : Mathf.Lerp(shootMinPower, shootMaxPower, duration / maxChargeTime);
        }

        private IEnumerator DashCoroutine()
        {
            _state = PlayerState.Dashing;
            _dashPuckHit = false;

            if (stopTrigger.HasPuck && stopTrigger.Puck.State == PuckState.Stopped)
            {
                _state = PlayerState.Default;
                yield break;
            }

            Vector3 dashDir = dashTrigger.HasPuck
                ? ComputeDashDirection(dashTrigger.Puck)
                : transform.right;

            var computedDashTime = dashTrigger.HasPuck
                  ? ComputeDashTime(dashTime, dashTrigger.Puck)
                  : dashTime;

            var dashRatio = computedDashTime / dashTime;

            _rb.angularDamping = 0;
            transform.right = dashDir;
            _dashDirection = dashDir;

            _rb.angularVelocity = Vector3.zero;

            _rb.linearVelocity = dashDir * dashSpeed * dashRatio;



            for (float a = 0; a < computedDashTime; a += Time.deltaTime)
            {
                yield return null;
                if (_dashPuckHit) a = computedDashTime;
            }

            transform.right = dashDir;
            _rb.angularDamping = 15;

            if (_dashPuckHit)
            {
                _rb.linearVelocity = Vector3.zero;
                _dashPuckHit = false;

                yield return new WaitForSeconds(0.1f);

                _state = PlayerState.Default;
            }
            else
            {
                _state = _wantsToDash ? PlayerState.Gliding : PlayerState.Default;
            }
        }

        private IEnumerator StraffCoroutine()
        {

            Vector3 straffDir = straffTrigger.HasPuck
                ? ComputeDashDirection(straffTrigger.Puck, 0)
                : transform.right;

            _rb.angularDamping = 0;
            transform.right = straffDir;

            _rb.angularVelocity = Vector3.zero;
            _rb.linearVelocity = straffDir * straffSpeed;

            transform.right = straffDir;
            _rb.angularDamping = 15;


            yield return new WaitForSeconds(strafTime);

            _state = PlayerState.Default;
            _straffCoroutine = null;
        }


        private IEnumerator ExpandCoroutine()
        {
            shootTrigger.ExpandCollider();
            yield return new WaitForSeconds(0.3f);
            shootTrigger.ResetCollider();
        }

        private void OnDrawGizmos()
        {
            if (!Application.isPlaying || _rb == null || !_wantsToCharge || _state != PlayerState.Charging) return;

            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, 1f);
        }

    }
}
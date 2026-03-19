using System;
using System.Collections;
using Assets.Scripts.PlayerZones;
using Assets.Scripts.Puck;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Assets.Scripts.Player
{
    public enum PlayerState { Default, Dashing, Charging, Shooting, KO }

    public class PlayerController : MonoBehaviour
    {
        [Header("Settings")]
        [SerializeField] private float speed = 15f;
        [SerializeField] private float dashSpeed = 25f;
        [SerializeField] private float tapThreshold = 0.2f;
        [SerializeField] private float maxChargeTime = 1.0f;
        [SerializeField] private float dashTime = 1.0f;
        [SerializeField] private float shootMinPower = 1.0f;
        [SerializeField] private float shootMaxPower = 1.0f;
        [SerializeField] private float dashPower = 1.0f;

        [Header("Cooldowns")]
        [SerializeField] private float dashCooldown = 0.5f;
        [SerializeField] private float shootCooldown = 0.3f;

        [Header("References")]
        [SerializeField] private ShootTriggerController shootTrigger;
        [SerializeField] private DashTriggerController dashTrigger;
        [SerializeField] private DashShootTriggerController dashShootTrigger;
        [SerializeField] private StopTriggerController stopTrigger;
        [SerializeField] private PlayerVisuals visuals;

        private Rigidbody _rb;
        private BoxCollider _collider;

        private PlayerState _state = PlayerState.Default;
        private Vector2 _moveInput;
        private float _chargeStartTime;
        private float _nextDashTime;
        private float _nextShootTime;
        private bool _wantsToCharge;
        private Vector3 _dashDirection;
        private readonly int IgnorePuckLayer = 6;
        private readonly int PlayerLayer = 8;
        private int _playerID;

        public PlayerState State => _state;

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
                    visuals.Charge();
                    gameObject.layer = IgnorePuckLayer;
                    HandleChargeLogic();
                    break;
                case PlayerState.Default:
                    visuals.SetDefault();
                    gameObject.layer = PlayerLayer;
                    HandleChargeIntention();
                    break;
                case PlayerState.Dashing:
                    visuals.Dash();
                    gameObject.layer = IgnorePuckLayer;
                    HandleChargeIntention();
                    break;
                case PlayerState.Shooting:
                    visuals.Shoot();
                    gameObject.layer = IgnorePuckLayer;
                    break;
                case PlayerState.KO:
                    gameObject.layer = PlayerLayer;
                    break;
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
                case PlayerState.Dashing:
                    HandleDashMovement();
                    break;
                case PlayerState.Shooting:
                    break;
            }
        }

        private void HandleChargeLogic()
        {

            float duration = Time.realtimeSinceStartup - _chargeStartTime;
            if (duration > tapThreshold)
            {
                visuals.PulseScale(duration / maxChargeTime);

                if (stopTrigger.HasPuck && stopTrigger.Puck.State != PuckState.Stopped)
                {
                    if (!shootTrigger.Puck.CanEject) stopTrigger.Puck.SetState(PuckState.Stopped);
                }

                if (shootTrigger.PuckExitedFlag)
                {
                    shootTrigger.Puck?.Reset();
                }
                else if (shootTrigger.HasPuck && shootTrigger.Puck.State != PuckState.Slowed && shootTrigger.Puck.State != PuckState.Stopped)
                {
                    if (!shootTrigger.Puck.CanEject) shootTrigger.Puck.SetState(PuckState.Slowed);
                }

                if (stopTrigger.PuckExitedFlag && stopTrigger.Puck.State != PuckState.Slowed)
                {
                    stopTrigger.Puck.Reset();
                }
            }
        }

        private void HandleChargeIntention()
        {
            if (_wantsToCharge && _state != PlayerState.Charging && _state != PlayerState.Dashing && Time.time >= _nextShootTime)
            {
                _state = PlayerState.Charging;
                _chargeStartTime = Time.time;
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

        private void HandleDashMovement()
        {
            if (dashShootTrigger.HasPuck && dashShootTrigger.Puck.State != PuckState.Swerving)
            {
                dashShootTrigger.Puck.ExecuteDashShoot(_dashDirection, _collider, dashPower);
            }
        }

        public void KnockOut()
        {
            visuals.SetDefault();
            visuals.ResetScale();
            _rb.linearVelocity = Vector3.zero;
            _state = PlayerState.KO;
            StartCoroutine(visuals.KOCoroutine(() => _state = PlayerState.Default));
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
                    ExecuteShootSequence(duration < tapThreshold ? shootMinPower : Mathf.Lerp(shootMinPower, shootMaxPower, duration / maxChargeTime));

                    _state = PlayerState.Default;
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
                StartCoroutine(DashCoroutine());
            }
        }
        #endregion

        private void OnDrawGizmos()
        {
            if (!Application.isPlaying || _rb == null || !_wantsToCharge || _state != PlayerState.Charging) return;

            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, 1f);
        }

        private void ExecuteShootSequence(float power)
        {
            _state = PlayerState.Shooting;
            float spinDir = 1;

            StartCoroutine(ExpandCoroutine());

            if (shootTrigger.HasPuck)
                spinDir = shootTrigger.Puck.ExecuteShoot(_collider, power);

            StartCoroutine(visuals.SpinCoroutine(spinDir, () => _state = PlayerState.Default));
        }

        private IEnumerator DashCoroutine()
        {
            _state = PlayerState.Dashing;

            Vector3 dashDir = dashTrigger.HasPuck
                ? ComputeDashDirection(dashTrigger.Puck)
                : transform.right;

            _rb.angularDamping = 0;
            transform.right = dashDir;
            _dashDirection = dashDir;

            _rb.angularVelocity = Vector3.zero;

            _rb.linearVelocity = dashDir * dashSpeed;

            var computedDashTime = dashTrigger.HasPuck
                ? ComputeDashTime(dashTime, dashTrigger.Puck)
                : dashTime;

            yield return new WaitForSeconds(computedDashTime);

            _rb.linearVelocity = Vector3.zero;
            transform.right = dashDir;

            yield return new WaitForSeconds(0.1f);

            _rb.angularDamping = 15;
            _state = PlayerState.Default;
        }

        private Vector3 ComputeDashDirection(PuckController puck)
        {
            float predictionTime = 0.08f;
            Vector3 predictedPuckPos = puck.transform.position + (puck.Rb.linearVelocity * predictionTime);

            Vector3 dashDir = (predictedPuckPos - transform.position).normalized;

            return new Vector3(dashDir.x, 0, dashDir.z);
        }

        private float ComputeDashTime(float dashMaxTime, PuckController puck)
        {
            float dist = Vector3.Distance(transform.position, puck.transform.position);
            return dashMaxTime * Mathf.Max(Mathf.Clamp01(dist), 0.05f);
        }

        private IEnumerator ExpandCoroutine()
        {
            shootTrigger.ExpandCollider();
            yield return new WaitForSeconds(0.3f);
            shootTrigger.ResetCollider();
        }
    }
}
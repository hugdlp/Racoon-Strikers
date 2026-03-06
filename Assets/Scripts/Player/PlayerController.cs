using System;
using System.Collections;
using Assets.Scripts.PlayerZones;
using Assets.Scripts.Puck;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Assets.Scripts.Player
{
    public enum PlayerState { Default, Dashing, Charging, Shooting }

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
        
        [Header("Cooldowns")]
        [SerializeField] private float dashCooldown = 0.5f;
        [SerializeField] private float shootCooldown = 0.3f;

        [Header("References")]
        [SerializeField] private ShootTriggerController shootTrigger;
        [SerializeField] private DashTriggerController dashTrigger;
        [SerializeField] private PlayerVisuals visuals;
        private Rigidbody _rb;

        private PlayerState _state = PlayerState.Default;
        private Vector2 _moveInput;
        private float _chargeStartTime;
        private float _nextDashTime;
        private float _nextShootTime;
        private bool _wantsToCharge;

        public PlayerState State => _state;

        void Awake() => _rb = GetComponent<Rigidbody>();

        void Update()
        {
            switch (_state)
            {
                case PlayerState.Charging :
                    visuals.Charge();
                    HandleChargeLogic();
                    break;
                case PlayerState.Default:
                    visuals.SetDefault();
                    HandleChargeIntention();
                    break;
                case PlayerState.Dashing:
                    visuals.Dash();
                    HandleChargeIntention();
                    break;
                case PlayerState.Shooting:
                    visuals.Shoot();
                    break;
            }
        }
        void FixedUpdate()
        {
             switch (_state)
            {
                case PlayerState.Charging :
                    ApplyMovement();
                    break;
                case PlayerState.Default:
                    ApplyMovement();
                    break;
                case PlayerState.Dashing:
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
                
                if (shootTrigger.CanShoot)
                {
                    shootTrigger.PuckController.Slow();
                }
            }
        }

        private void HandleChargeIntention()
        {
            if (_wantsToCharge && _state != PlayerState.Charging && Time.time >= _nextShootTime)
            {
                _state = PlayerState.Charging;
                _chargeStartTime = Time.time;
            }
        }

        private void ApplyMovement()
        {
            Vector3 moveDir = new Vector3(_moveInput.x, 0, _moveInput.y);
            float currentSpeed = _state == PlayerState.Charging ? (speed * 0.2f) : speed;
        
            _rb.linearVelocity = moveDir * currentSpeed;

            if (moveDir != Vector3.zero)
                transform.right = Vector3.Slerp(transform.right, moveDir, Time.deltaTime * 20f);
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
                    ExecuteShootSequence(duration < tapThreshold ? shootMinPower : Mathf.Lerp(shootMinPower, shootMaxPower, duration/maxChargeTime));
                    
                    _state = PlayerState.Default;
                    visuals.ResetScale();
                    _nextShootTime = Time.time + shootCooldown;
                }
            }
        }

        public void OnDash(InputAction.CallbackContext context)
        {
            if (context.performed && _state == PlayerState.Default && Time.time >= _nextDashTime) 
            {
                _nextDashTime = Time.time + dashCooldown;
                StartCoroutine(DashRoutine());
            }
        }
        #endregion

        private void ExecuteShootSequence(float power)
        {
            _state = PlayerState.Shooting;
            float spinDir = 1;

            StartCoroutine(ExpandCoroutine());
        
            if (shootTrigger.CanShoot)
                spinDir = shootTrigger.PuckController.ExecuteShoot(transform, power);

            StartCoroutine(visuals.SpinRoutine(spinDir,power, () => _state = PlayerState.Default));
        }

        private IEnumerator DashRoutine()
        {
            _state = PlayerState.Dashing;
            Vector3 dashDir = dashTrigger.CanDash 
                ?  ComputeDashDirection(dashTrigger.PuckController)
                :  transform.right;
            

            _rb.linearVelocity = dashDir * dashSpeed;
            float elapsed = 0;

            while (elapsed < dashTime)
            {
                elapsed += Time.deltaTime;

                transform.right = Vector3.Slerp(transform.right, new Vector3(dashDir.x, 0, dashDir.z), Time.deltaTime * 30f);

                _rb.linearVelocity = dashDir * dashSpeed;

                yield return null;
            }

            _state = PlayerState.Default;
        }

        private Vector3 ComputeDashDirection(PuckController puck)
        {
            float predictionTime = 0.1f; 
            Vector3 predictedPuckPos = puck.transform.position + (puck.Rb.linearVelocity * predictionTime);
            
            Vector3 dashDir = (predictedPuckPos - transform.position).normalized;
            
            return dashDir;
        }

        private IEnumerator ExpandCoroutine()
        {
            shootTrigger.ExpandCollider();
            yield return new WaitForSeconds(0.2f);
            shootTrigger.ResetCollider();
        }
    }
}
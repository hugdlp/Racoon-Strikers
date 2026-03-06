using System.Collections;
using Assets.Scripts.Player;
using UnityEngine;

namespace Assets.Scripts.Puck
{
    public enum PuckState { Free, Slowed, Stopped, Swerving }

    [RequireComponent(typeof(Rigidbody))]
    public class PuckController : MonoBehaviour
    {
        [SerializeField] private float minSpeed = 10f;
        [SerializeField] private float slowSpeed = 5f;
        [SerializeField] private float friction = 0.99f;
        [SerializeField] private float swerveStrength = 0.1f;
        [SerializeField] private float dashPower = 1.0f;

        private Rigidbody _rb;
        private Renderer _renderer;
        private Color _originalColor;
        private Collider _lastStriker;
        private float _ignoreEndTime;
        private Vector3 _lastFrameVelocity;
        
        private PuckState _state = PuckState.Free;
        private Vector3 _targetVelocity;

        public Rigidbody Rb => _rb;

        void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _renderer = GetComponent<Renderer>();
            _originalColor = _renderer.material.color;
        }

        void Start()
        {
            LaunchRandomly();
        }

        void FixedUpdate()
        {
            _lastFrameVelocity = _rb.linearVelocity;

            switch (_state)
            {
                case PuckState.Stopped:
                    _renderer.material.color = Color.white;
                    _rb.linearVelocity = Vector3.Lerp(_rb.linearVelocity, Vector3.zero, Time.deltaTime * 30f);
                    break;

                case PuckState.Swerving:
                    _renderer.material.color = Color.yellow;
                    float currentMag = _rb.linearVelocity.magnitude;
                    _rb.linearVelocity = Vector3.Lerp(_rb.linearVelocity, _targetVelocity, swerveStrength * Time.fixedDeltaTime * currentMag/4.0f).normalized * currentMag;
                    if (Vector3.Angle(_rb.linearVelocity, _targetVelocity) < 1f) _state = PuckState.Free;
                    break;

                case PuckState.Free:
                    ApplyFriction();
                    _renderer.material.color = Color.red;
                    break;
                case PuckState.Slowed:
                    _renderer.material.color = Color.black;
                    ApplyFriction();
                    break;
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
            GameObject obj = collision.gameObject;

            if (!obj.CompareTag("Player"))
            {
                _state = PuckState.Free; 
                HandleWallReflection(collision);
                return;
            } 

            Collider playerCol = collision.collider;
            if (playerCol == _lastStriker && Time.time < _ignoreEndTime) return;

            _lastStriker = playerCol;
            _ignoreEndTime = Time.time + 0.1f; 

            var playerController = obj.GetComponent<PlayerController>();

            switch (playerController.State)
            {
                case PlayerState.Charging:
                    _state = PuckState.Stopped;
                    break;

                case PlayerState.Dashing:
                    _state = PuckState.Free; 
                    HandleDash(collision);
                    break;
                case PlayerState.Shooting:
                    _state = PuckState.Swerving; 
                    break;
                case PlayerState.Default:
                default:
                    _state = PuckState.Free;
                    HandleWallReflection(collision);
                    break;
            }
        }

        public float ExecuteShoot(Transform playerTransform, float power)
        {
            //Clean flags (not sure abt to do this)
            _lastStriker = null; 
            _ignoreEndTime = 0;

            Vector3 directionToPuck = (transform.position - playerTransform.position).normalized;
            Vector3 lookAxis = playerTransform.right;
            Vector3 sideAxis = playerTransform.forward;

            Vector3 shootA = new Vector3(directionToPuck.z, 0, -directionToPuck.x);
            Vector3 shootB = new Vector3(-directionToPuck.z, 0, directionToPuck.x);

            float forwardAlignement = Vector3.Dot(directionToPuck, sideAxis); //1 is front, -1 is behind
            float frontAlignement = Mathf.Abs(Vector3.Dot(directionToPuck, lookAxis));
            float lookDirCoeff = 0.1f;

            bool chooseA = Vector3.Dot(shootA, lookAxis) > Vector3.Dot(shootB, lookAxis);
            Vector3 choosedDir = chooseA ? shootA : shootB;
            Vector3 baseDir = Vector3.Lerp(choosedDir, lookAxis, lookDirCoeff).normalized;
            Vector3 finalDir = Vector3.Reflect(baseDir, sideAxis).normalized;

            float shootAlignement = Vector3.Dot(baseDir, finalDir);
            Vector3 shootFinalA = new Vector3(baseDir.z, 0, -baseDir.x);
            Vector3 shootFinalB = new Vector3(-baseDir.z, 0, baseDir.x);
            bool chooseFinal = Vector3.Dot(shootFinalA, lookAxis) > Vector3.Dot(shootFinalB, lookAxis);
            finalDir = shootAlignement < 0
                ? chooseFinal 
                    ? shootFinalA
                    : shootFinalB
                : finalDir;

            float finalSpeed = minSpeed * power;
            _rb.linearVelocity = baseDir * finalSpeed;
            _targetVelocity = finalDir * finalSpeed;
            
            _state = PuckState.Swerving;
            return chooseA ? 1f : -1f;
        }

        private void OnDrawGizmos()
        {
            if (!Application.isPlaying || _rb == null || _state != PuckState.Swerving) return;

            Gizmos.color = Color.red;
            Gizmos.DrawRay(transform.position, _rb.linearVelocity.normalized * 3f);

            Gizmos.color = Color.green;
            Gizmos.DrawRay(transform.position, _targetVelocity.normalized * 3f);
        }

        private void HandleWallReflection(Collision collision)
        {
            Vector3 normal = collision.contacts[0].normal;
            float speedBefore = Mathf.Max(_lastFrameVelocity.magnitude, minSpeed);
    
            Vector3 reflectDir = Vector3.Reflect(_lastFrameVelocity.normalized, normal);
            _rb.linearVelocity = reflectDir * speedBefore;
            _rb.position += normal * 0.01f;
        }

        private void HandleDash(Collision collision)
        {
            Vector3 dashDir = collision.collider.transform.right;
            _rb.linearVelocity = dashDir * minSpeed * dashPower;
        }

        public void SetState(PuckState newState) => _state = newState;

        public void Slow() 
        {
            _state = PuckState.Slowed;
            _rb.linearVelocity = Vector3.Lerp(_rb.linearVelocity, _rb.linearVelocity.normalized * slowSpeed, 0.1f);
        }

        public void Reset() 
        {
            if(_state == PuckState.Slowed) _state = PuckState.Free;
        }

        private void LaunchRandomly()
        {
            Vector2 rd = Random.insideUnitCircle.normalized;
            _rb.linearVelocity = new Vector3(rd.x, 0, rd.y) * minSpeed;
        }
    }

}
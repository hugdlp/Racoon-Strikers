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
        [SerializeField] private float ejectionSpeed = 15f;
        [SerializeField] private float slowSpeed = 5f;
        [SerializeField] private float friction = 0.99f;
        [SerializeField] private float swerveStrength = 0.1f;
        [SerializeField] private float inertia = 5.0f;

        private Rigidbody _rb;
        private Renderer _renderer;
        private Color _originalColor;
        private Collider _lastStriker;
        private float _ignoreEndTime;
        private Vector3 _lastFrameVelocity;

        private PuckState _state = PuckState.Free;
        private Vector3 _targetVelocity;

        private Color _stoppedColor = Color.black;
        private Color _minSpeedColor = Color.red;
        private Color _maxSpeedColor = Color.orange;
        private Color _ejectionColor = Color.yellow;

        public Rigidbody Rb => _rb;
        public Collider LastStriker => _lastStriker;
        public bool CanEject => _lastFrameVelocity.magnitude > ejectionSpeed;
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

            HandleColorWithSpeed();

            switch (_state)
            {
                case PuckState.Stopped:
                    if (_rb.linearVelocity.sqrMagnitude > 0.1)
                        _rb.linearVelocity = Vector3.Lerp(_rb.linearVelocity, Vector3.zero, Time.deltaTime * 30f);
                    break;

                case PuckState.Swerving:
                    float currentMag = _rb.linearVelocity.magnitude;
                    _rb.linearVelocity = Vector3.Lerp(_rb.linearVelocity, _targetVelocity, swerveStrength * Time.fixedDeltaTime * currentMag / 4.0f).normalized * currentMag;
                    // if (Vector3.Angle(_rb.linearVelocity, _targetVelocity) < 1f) _state = PuckState.Free;
                    break;

                case PuckState.Free:
                    ApplyFriction();
                    break;
                case PuckState.Slowed:
                    //TODO to be reworked
                    _rb.linearVelocity = Vector3.Lerp(_rb.linearVelocity, _rb.linearVelocity.normalized * slowSpeed, Time.deltaTime * 2f);
                    ApplyFriction();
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
            _state = PuckState.Free;

            HandleWallReflection(collision);
        }

        public float ExecuteShoot(Collider playerCol, float power)
        {
            _lastStriker = playerCol;
            _ignoreEndTime = Time.time + 0.1f;

            var playerTransform = playerCol.transform;
            var computedPower = Mathf.Max(_lastFrameVelocity.magnitude / inertia, 1) * power;

            Vector3 directionToPuck = (transform.position - playerTransform.position).normalized;
            Vector3 lookAxis = playerTransform.right;
            Vector3 sideAxis = playerTransform.forward;

            Vector3 shootA = new Vector3(directionToPuck.z, 0, -directionToPuck.x);
            Vector3 shootB = new Vector3(-directionToPuck.z, 0, directionToPuck.x);

            float forwardAlignement = Vector3.Dot(directionToPuck, sideAxis);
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

            float finalSpeed = minSpeed * computedPower;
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
            _lastStriker = playerCol;
            _ignoreEndTime = Time.time + 0.1f;

            var playerTransform = playerCol.transform;

            Vector3 directionToPuck = (transform.position - playerTransform.position).normalized;
            Vector3 lookAxis = dashDirection;
            float precision = Mathf.Abs(Vector3.Dot(lookAxis, directionToPuck));

            Vector3 reflectDir = Vector3.Reflect(_lastFrameVelocity.normalized, lookAxis);

            Vector3 dashVelocity = Vector3.Lerp(reflectDir, lookAxis, precision).normalized;

            // _rb.position = playerTransform.position + dashDir * 0.2f;

            _rb.linearVelocity = dashVelocity * minSpeed * power;
            // _targetVelocity = dashVelocity * minSpeed * power;

            // _state = PuckState.Swerving;
        }

        public PuckState State => _state;
        public void SetState(PuckState newState) => _state = newState;

        public void Reset()
        {
            if (_state == PuckState.Slowed) _state = PuckState.Free;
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

        public void ResetPos()
        {
            _state = PuckState.Stopped;
            _rb.linearVelocity = Vector3.zero;
            _rb.isKinematic = true;
            transform.position = Vector3.zero;
        }
    }

}
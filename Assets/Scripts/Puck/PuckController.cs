using System.Collections;
using Assets.Scripts.Player;
using UnityEngine;

namespace Assets.Scripts.Puck
{
    public enum PuckState { Free, Stopped, Swerving }

    [RequireComponent(typeof(Rigidbody))]
    public class PuckController : MonoBehaviour
    {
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

        private Rigidbody _rb;
        private Renderer _renderer;
        private Color _originalColor;
        private Collider _lastHitStriker;
        private Collider _lastStopStriker;
        private float _ignoreHitEndTime;
        private float _ignoreStopEndTime;
        private Vector3 _lastFrameVelocity;

        private PuckState _state = PuckState.Free;
        private Vector3 _targetVelocity;

        private Color _stoppedColor = Color.black;
        private Color _minSpeedColor = Color.red;
        private Color _maxSpeedColor = Color.orange;
        private Color _ejectionColor = Color.yellow;


        public Rigidbody Rb => _rb;
        public Collider LastStriker => _lastHitStriker;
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
            ApplyFriction();

            switch (_state)
            {
                case PuckState.Stopped:
                    if (_rb.linearVelocity.sqrMagnitude > 0.0)
                        _rb.linearVelocity = Vector3.Lerp(_rb.linearVelocity, Vector3.zero, Time.deltaTime * 30f);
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
            _state = PuckState.Free;
            HandleWallReflection(collision.contacts[0].normal);
            return;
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

        }

        public (Vector3 baseDir, Vector3 targetDir, float spinDir) ComputeShootDirections(Collider playerCol)
        {
            var playerTransform = playerCol.transform;
            Vector3 directionToPuck = (transform.position - playerTransform.position).normalized;
            Vector3 lookAxis = playerTransform.right;
            Vector3 sideAxis = playerTransform.forward;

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

        public float ExecuteShoot(Collider playerCol, float power)
        {
            var (baseDir, finalDir, spinDir) = ComputeShootDirections(playerCol);
            if (!CanBeHitBy(playerCol)) return spinDir;

            float speed = ComputeShootSpeed(power);

            _rb.linearVelocity = baseDir * speed;
            _targetVelocity = finalDir * speed;
            _state = PuckState.Swerving;

            return spinDir;
        }

        public Vector3[] SimulateSwerve(Vector3 baseDir, Vector3 targetDir, float speed, int steps = 30)
        {
            Vector3[] points = new Vector3[steps];
            Vector3 pos = transform.position;
            Vector3 velocity = baseDir * speed;
            Vector3 targetVelocity = targetDir * speed;

            for (int i = 0; i < steps; i++)
            {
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
            if (!CanBeHitBy(playerCol)) return;

            // Vector3 directionToPuck = (transform.position - playerCol.transform.position).normalized;
            // if (Vector3.Dot(dashDirection, directionToPuck) < 0) return;

            // float precision = Mathf.Abs(Vector3.Dot(dashDirection, directionToPuck));
            // Vector3 reflectDir = Vector3.Reflect(_lastFrameVelocity.normalized, dashDirection);
            // Vector3 dashVelocity = Vector3.Lerp(reflectDir, dashDirection, 1).normalized;

            _rb.linearVelocity = minSpeed * power * dashDirection;
        }

        public PuckState State => _state;
        public void SetState(PuckState newState) => _state = newState;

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

        public void ResetPos()
        {
            _state = PuckState.Stopped;
            _rb.linearVelocity = Vector3.zero;
            _rb.isKinematic = true;
            transform.position = Vector3.zero;
        }
    }

}
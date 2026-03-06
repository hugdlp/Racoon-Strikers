using System;
using System.Collections;
using UnityEngine;

namespace Assets.Scripts.Player
{
    public class PlayerVisuals : MonoBehaviour
    {
        private Vector3 _baseScale;
        private Renderer _renderer;
        private Color _originalColor;
        [SerializeField] private float spinDuration;
        private void Awake()
        {
            _baseScale = transform.localScale;           
            _renderer = GetComponent<Renderer>();
            _originalColor = _renderer.material.color;
        }

        void Start()
        {

        }

        public void Dash()
        {
            _renderer.material.color = Color.beige;
        }

        public void Charge()
        {
            _renderer.material.color = Color.yellow;
        }

        public void SetDefault()
        {
            _renderer.material.color = _originalColor;
        }

        public void Shoot()
        {
            _renderer.material.color = Color.darkRed;
        }

        public void PulseScale(float chargeRatio)
        {
            float pulse = _baseScale.z + Mathf.PingPong(Time.time * 0.8f, 0.1f * Mathf.Clamp01(chargeRatio));
            transform.localScale = new Vector3(_baseScale.x, _baseScale.y, pulse);
        }

        public void ResetScale() => transform.localScale = _baseScale;

        public IEnumerator SpinRoutine(float direction, float power, Action onComplete)
        {
            Quaternion startRot = transform.rotation;
            float elapsed = 0;

            while (elapsed <  spinDuration * (1-(power/5.0f)))
            {
                elapsed += Time.deltaTime;
                var a = elapsed / Math.Max(spinDuration, 0.001f);
                transform.rotation = startRot * Quaternion.Euler(0, 360 * direction * a, 0);
                yield return null;
            }

            transform.rotation = startRot;
            onComplete?.Invoke();
        }
    }
}
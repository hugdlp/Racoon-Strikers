using System;
using System.Collections;
using UnityEngine;

namespace Assets.Scripts.Player
{
    public class PlayerVisuals : MonoBehaviour
    {
        private Vector3 _baseScale;
        private Quaternion _baseLocalRotation;
        private Renderer _renderer;
        private Color _originalColor;
        [SerializeField] private DecalController shootDecal;
        [SerializeField] private DecalController chargeDecal;
        [SerializeField] private DecalController stopDecal;
        [SerializeField] private float spinDuration;
        private void Awake()
        {
            _baseScale = transform.localScale;
            _baseLocalRotation = transform.localRotation;
            _renderer = GetComponent<Renderer>();
            _originalColor = _renderer.material.color;
        }

        /// <summary>Annule la rotation d'une animation de tir / KO interrompue</summary>
        public void ResetRotation() => transform.localRotation = _baseLocalRotation;

        /// <summary>Sonné : aplati et blanc le temps de l'étourdissement (ResetScale / SetDefault pour revenir)</summary>
        public void Hit()
        {
            _renderer.material.color = Color.white;
            transform.localScale = new Vector3(_baseScale.x * 1.15f, _baseScale.y * 0.75f, _baseScale.z * 1.15f);
        }

        void Start()
        {

        }

        /// <summary>Change la couleur "au repos" du joueur (couleur d'équipe)</summary>
        public void SetBaseColor(Color color)
        {
            _originalColor = color;
            _renderer.material.color = color;
            // Les cercles au sol (zones de tir, d'arrêt, charge) prennent aussi la couleur de l'équipe
            shootDecal.SetTint(color);
            chargeDecal.SetTint(color);
            stopDecal.SetTint(color);
        }

        public void Dash()
        {
            _renderer.material.color = Color.beige;
        }

        public void Charge(float chargeRatio)
        {
            _renderer.material.color = Color.yellow;
            shootDecal.Display();
            stopDecal.Display();
            chargeDecal.SetSize(Math.Min(0.7f + 0.8f * chargeRatio, 1.5f)); //from 0.7 to 1.5
            chargeDecal.Display();
        }

        public void SetDefault()
        {
            _renderer.material.color = _originalColor;
            shootDecal.Hide();
            chargeDecal.Hide();
            stopDecal.Hide();
        }

        public void Shoot()
        {
            _renderer.material.color = Color.darkRed;
        }

        public void PulseScale(float chargeRatio)
        {
            // float pulse = _baseScale.z + Mathf.PingPong(Time.time * 0.8f, 0.1f * Mathf.Clamp01(chargeRatio));
            // transform.localScale = new Vector3(_baseScale.x, _baseScale.y, pulse);
        }

        public void ResetScale() => transform.localScale = _baseScale;

        public IEnumerator SpinCoroutine(float direction, Action onComplete)
        {
            Quaternion startRot = transform.rotation;
            float elapsed = 0;

            while (elapsed < spinDuration)
            {
                elapsed += Time.deltaTime;
                var a = elapsed / Math.Max(spinDuration, 0.001f);
                transform.rotation = startRot * Quaternion.Euler(0, 360 * direction * a, 0);
                yield return null;
            }

            transform.rotation = startRot;

            onComplete?.Invoke();
        }

        public IEnumerator KOCoroutine(Action onComplete)
        {
            _renderer.material.color = Color.blue;

            Quaternion startRot = transform.rotation;
            float elapsed = 0;
            float KOSpinDuration = 0.8f;
            while (elapsed < KOSpinDuration)
            {
                elapsed += Time.deltaTime;
                var a = elapsed / Math.Max(KOSpinDuration, 0.001f);
                transform.rotation = startRot * Quaternion.Euler(0, 360 * 3 * a, 0);
                yield return null;
            }

            transform.rotation = startRot;

            yield return new WaitForSeconds(0.5f);

            onComplete?.Invoke();
        }
    }
}
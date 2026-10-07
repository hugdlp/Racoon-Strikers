using UnityEngine;

namespace Assets.Scripts.PlayerZones
{
    public class ShootTriggerController : BaseTriggerController
    {
        [SerializeField] private float baseRadius = 1.5f;
        [SerializeField] private float expandedRadius = 1.8f;

        private bool _expanded;

        /// <summary>Rayon normal (réglages physiques : appliqué tout de suite si la zone n'est pas élargie)</summary>
        public float BaseRadius
        {
            get => baseRadius;
            set
            {
                baseRadius = value;
                if (!_expanded) Sphere.radius = value;
            }
        }

        /// <summary>Rayon juste après un tir</summary>
        public float ExpandedRadius
        {
            get => expandedRadius;
            set
            {
                expandedRadius = value;
                if (_expanded) Sphere.radius = value;
            }
        }

        protected override void Awake()
        {
            base.Awake();
            ResetCollider();
        }

        public void ExpandCollider()
        {
            _expanded = true;
            _collider.radius = expandedRadius;
        }

        public void ResetCollider()
        {
            _expanded = false;
            _collider.radius = baseRadius;
        }

        protected override void OnTriggerExit(Collider other)
        {
            if (other.CompareTag("Puck") && _puckController != null)
            {
                _puckController.Reset();
            }
            base.OnTriggerExit(other);
        }
    }
}
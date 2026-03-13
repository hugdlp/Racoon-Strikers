using UnityEngine;

namespace Assets.Scripts.PlayerZones
{
    public class ShootTriggerController : BaseTriggerController
    {
        [SerializeField] private float baseRadius = 1.5f;
        [SerializeField] private float expandedRadius = 1.8f;

        protected override void Awake()
        {
            base.Awake();
            ResetCollider();
        }

        public void ExpandCollider() => _collider.radius = expandedRadius;
        public void ResetCollider() => _collider.radius = baseRadius;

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
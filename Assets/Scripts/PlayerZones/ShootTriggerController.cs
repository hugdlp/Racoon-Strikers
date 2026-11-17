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

        // Pas de puck.Reset() à la sortie : il libérait le palet quel que soit celui qui le tenait, donc la ShootZone
        // d'un autre joueur (coéquipier, adversaire de l'autre côté de la ligne) qui s'éloigne ou qui rétrécit après
        // un tir lâchait le palet arrêté par le porteur. Le porteur n'en a pas besoin : sa StopZone est au même centre
        // et plus petite, le palet en sort d'abord et StopTriggerController / HandleChargeLogic le libèrent alors.
        protected override void OnTriggerExit(Collider other)
        {
            base.OnTriggerExit(other);
        }
    }
}
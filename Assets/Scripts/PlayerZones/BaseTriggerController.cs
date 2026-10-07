using System.Collections;
using Assets.Scripts.Puck;
using UnityEngine;

namespace Assets.Scripts.PlayerZones
{
    [RequireComponent(typeof(SphereCollider))]
    public abstract class BaseTriggerController : MonoBehaviour
    {
        protected PuckController _puckController;
        protected SphereCollider _collider;

        public bool HasPuck => _puckController != null;
        public bool PuckExitedFlag = false;
        public PuckController Puck => _puckController;

        /// <summary>Rayon du trigger (échelle locale). Utilisable avant Awake (réglages physiques)</summary>
        public float Radius
        {
            get => Sphere.radius;
            set => Sphere.radius = value;
        }

        protected SphereCollider Sphere => _collider != null ? _collider : _collider = GetComponent<SphereCollider>();

        protected virtual void Awake()
        {
            _collider = GetComponent<SphereCollider>();
            _collider.isTrigger = true;
        }

        protected virtual void OnTriggerEnter(Collider other)
        {
            if (other.CompareTag("Puck"))
            {
                _puckController = other.GetComponent<PuckController>();
            }
        }

        protected virtual void OnTriggerExit(Collider other)
        {
            if (other.CompareTag("Puck") && _puckController is not null)
            {
                PuckExitedFlag = true;
                StartCoroutine(DisablePuck());
            }
        }

        IEnumerator DisablePuck()
        {
            yield return null;
            _puckController = null;
            PuckExitedFlag = false;
        }
    }
}
using Assets.Scripts.Puck;
using UnityEngine;

namespace Assets.Scripts.PlayerZones
{
    [RequireComponent(typeof(SphereCollider))]
    public class ShootTriggerController : MonoBehaviour
    {

        [SerializeField] private float baseRadius = 1.5f;
        [SerializeField] private float expandedRadius = 1.8f;

        private Rigidbody _puck;
        private SphereCollider _collider;

        public bool CanShoot => _puck != null;
        public PuckController PuckController => CanShoot? _puck.GetComponent<PuckController>() : null;

        void Awake()
        {
            _collider = GetComponent<SphereCollider>();
            ResetCollider();
        }
        // Start is called once before the first execution of Update after the MonoBehaviour is created
        void Start()
        {

        }

        // Update is called once per frame
        void Update()
        {
        
        }

        public void ExpandCollider()
        {
            _collider.radius = expandedRadius;
        }

        public void ResetCollider() {
            _collider.radius = baseRadius;
        }

        private void OnTriggerEnter(Collider other)
        {
            if(other.CompareTag("Puck"))
            {
                _puck = other.attachedRigidbody;
            }  
        }

        private void OnTriggerExit(Collider other)
        {
            if (other.CompareTag("Puck"))
            {
                _puck.GetComponent<PuckController>().Reset();
                _puck = null;
            }
        }
    }
}

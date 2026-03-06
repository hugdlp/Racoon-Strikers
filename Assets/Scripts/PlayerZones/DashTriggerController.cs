using Assets.Scripts.Puck;
using UnityEngine;

namespace Assets.Scripts.PlayerZones
{
    [RequireComponent(typeof(SphereCollider))]
    public class DashTriggerController : MonoBehaviour
    {
        private Rigidbody _puck;
        private SphereCollider _collider;

        public bool CanDash => _puck != null;
        public PuckController PuckController => CanDash? _puck.GetComponent<PuckController>() : null;

        void Awake()
        {
            _collider = GetComponent<SphereCollider>();
        }
        // Start is called once before the first execution of Update after the MonoBehaviour is created
        void Start()
        {

        }

        // Update is called once per frame
        void Update()
        {
        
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
                _puck = null;
            }
        }
    }
}
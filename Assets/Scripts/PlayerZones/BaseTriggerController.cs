using System.Collections;
using System.Collections.Generic;
using Assets.Scripts.Puck;
using UnityEngine;

namespace Assets.Scripts.PlayerZones
{
    [RequireComponent(typeof(SphereCollider))]
    public abstract class BaseTriggerController : MonoBehaviour
    {
        /// <summary>
        /// Palets dans la zone. Il peut y en avoir plusieurs (palet en carton de l'objet leurre) : chacun est suivi
        /// séparément, sinon la sortie de l'un ferait oublier l'autre.
        /// </summary>
        private readonly List<PuckController> _pucks = new();
        protected SphereCollider _collider;

        /// <summary>Palet de la zone le plus proche du centre (null s'il n'y en a pas)</summary>
        protected PuckController _puckController => Puck;

        public bool HasPuck => Puck != null;
        public bool PuckExitedFlag = false;

        public PuckController Puck
        {
            get
            {
                PuckController best = null;
                float bestDistance = float.MaxValue;
                for (int i = _pucks.Count - 1; i >= 0; i--)
                {
                    var puck = _pucks[i];
                    // Palet détruit (carton cassé) ou désactivé : il ne sortira jamais de la zone
                    if (puck == null || !puck.isActiveAndEnabled)
                    {
                        _pucks.RemoveAt(i);
                        continue;
                    }
                    float d = (puck.transform.position - transform.position).sqrMagnitude;
                    if (d < bestDistance)
                    {
                        bestDistance = d;
                        best = puck;
                    }
                }
                return best;
            }
        }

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
            if (!other.CompareTag("Puck")) return;
            var puck = other.GetComponent<PuckController>();
            if (puck != null && !_pucks.Contains(puck)) _pucks.Add(puck);
        }

        protected virtual void OnTriggerExit(Collider other)
        {
            if (!other.CompareTag("Puck")) return;
            var puck = other.GetComponent<PuckController>();
            if (puck == null || !_pucks.Contains(puck)) return;
            PuckExitedFlag = true;
            StartCoroutine(DisablePuck(puck));
        }

        // Le palet reste visible une frame après sa sortie (la charge en a besoin pour le relâcher)
        IEnumerator DisablePuck(PuckController puck)
        {
            yield return null;
            _pucks.Remove(puck);
            PuckExitedFlag = false;
        }

        void OnDisable()
        {
            _pucks.Clear();
            PuckExitedFlag = false;
        }
    }
}

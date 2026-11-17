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

        /// <summary>
        /// Palets sortis de la zone depuis moins d'une frame (encore comptés dans la zone). Suivis par palet : la sortie
        /// du palet en carton ne doit pas faire libérer le vrai palet tenu, et un palet qui ressort puis rentre avant
        /// la fin de la frame (rebond sur un mur tout proche, 2 pas physiques par frame) ne doit pas être oublié.
        /// </summary>
        private readonly HashSet<PuckController> _leaving = new();

        /// <summary>Un palet vient de sortir de la zone (vrai pendant une frame)</summary>
        public bool PuckExitedFlag => _leaving.Count > 0;

        /// <summary>Ce palet vient de sortir de la zone (encore compté dedans pendant une frame)</summary>
        public bool IsLeaving(PuckController puck) => puck != null && _leaving.Contains(puck);

        /// <summary>
        /// Repasse en Free les palets arrêtés (Stopped) qui viennent de sortir de la zone, et seulement eux
        /// (pas le palet le plus proche, qui peut être un autre palet tenu). Vrai si au moins un a été libéré.
        /// </summary>
        public bool ReleaseExitedStoppedPucks()
        {
            bool released = false;
            foreach (var puck in _leaving)
            {
                if (puck == null || puck.State != PuckState.Stopped) continue;
                puck.SetState(PuckState.Free);
                released = true;
            }
            return released;
        }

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
            if (puck == null) return;
            // Rentré avant que sa sortie ne soit prise en compte : il est dans la zone, on annule la sortie
            _leaving.Remove(puck);
            if (!_pucks.Contains(puck)) _pucks.Add(puck);
        }

        protected virtual void OnTriggerExit(Collider other)
        {
            if (!other.CompareTag("Puck")) return;
            var puck = other.GetComponent<PuckController>();
            if (puck == null || !_pucks.Contains(puck)) return;
            _leaving.Add(puck);
            StartCoroutine(DisablePuck(puck));
        }

        // Le palet reste visible une frame après sa sortie (la charge en a besoin pour le relâcher)
        IEnumerator DisablePuck(PuckController puck)
        {
            yield return null;
            // Rentré entre-temps (OnTriggerEnter a annulé la sortie) : il reste dans la zone
            if (_leaving.Remove(puck)) _pucks.Remove(puck);
        }

        void OnDisable()
        {
            _pucks.Clear();
            _leaving.Clear();
        }
    }
}

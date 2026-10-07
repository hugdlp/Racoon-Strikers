using Assets.Scripts.Puck;
using UnityEngine;

namespace Assets.Scripts.Match
{
    [RequireComponent(typeof(BoxCollider))]
    public class GoalTriggerNotifier : MonoBehaviour
    {
        private Collider _collider;

        void Awake()
        {
            _collider = GetComponent<BoxCollider>();
        }

        void OnTriggerEnter(Collider other)
        {
            if (!other.CompareTag("Puck")) return;

            //envoi d'un message au match
            var match = MatchController.Instance;
            if (match != null) match.OnGoal(_collider, other.GetComponent<PuckController>());
        }
    }
}

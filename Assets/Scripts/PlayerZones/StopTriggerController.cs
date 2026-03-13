
using Assets.Scripts.Player;
using UnityEngine;

namespace Assets.Scripts.PlayerZones
{
    public class StopTriggerController : BaseTriggerController
    {
        protected override void OnTriggerEnter(Collider other)
        {
            base.OnTriggerEnter(other);
            if (other.CompareTag("Puck") && _puckController != null && _puckController.CanEject)
            {
                GetComponentInParent<PlayerController>().KnockOut();
            }
        }
    }
}

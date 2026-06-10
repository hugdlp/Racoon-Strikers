
using Assets.Scripts.Player;
using Assets.Scripts.Puck;
using UnityEngine;

namespace Assets.Scripts.PlayerZones
{
    [RequireComponent(typeof(Collider))]
    public class StopTriggerController : BaseTriggerController
    {

        private PlayerController _player;
        private Collider _playerCollider;

        private void Start()
        {
            _player = GetComponentInParent<PlayerController>();
            _playerCollider = _player.GetComponent<Collider>();
        }

        void Update()
        {
            if (_puckController == null) return;
            //disable stop 
            if (_puckController.State == PuckState.Stopped && PuckExitedFlag) _puckController.SetState(PuckState.Free);
        }

        protected override void OnTriggerEnter(Collider other)
        {
            base.OnTriggerEnter(other);
            if (!other.CompareTag("Puck") || _puckController == null) return;


            if (_puckController.CanEject && _player.State != PlayerState.Dashing)
            {
                if (!_puckController.CanBeHitBy(_playerCollider)) return;
                _puckController.PinchPuck(_playerCollider);
                _player.KnockOut();
            }

            // if (_player.State == PlayerState.Charging)
            // {
            //     if (!_puckController.CanBeHitBy(_playerCollider)) return;
            //     _puckController.SetState(PuckState.Stopped);
            //     return;
            // }

            // _puckController.SetState(PuckState.Free);
            // if (!_puckController.CanBeHitBy(_playerCollider)) return;
            // _puckController.PinchPuck(_playerCollider);
        }

    }
}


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
            if (!other.CompareTag("Puck")) return;
            // Le palet qui vient d'entrer (il peut y en avoir deux : palet en carton)
            var puck = other.GetComponent<PuckController>();
            if (puck == null) return;

            // Tir ultra : pas d'arrêt ni de KO, le joueur est éjecté et le palet continue
            if (puck.IsUltra)
            {
                puck.HandleUltraContact(_player);
                return;
            }


            if (puck.CanEject && _player.State != PlayerState.Dashing)
            {
                if (!puck.CanBeHitBy(_playerCollider)) return;
                puck.PinchPuck(_playerCollider);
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

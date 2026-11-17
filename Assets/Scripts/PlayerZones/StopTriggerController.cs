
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
            // Un palet arrêté qui sort de la zone redevient libre. Seulement celui qui sort : le palet le plus proche
            // peut être un autre palet, tenu au centre (la sortie du palet en carton ne doit pas libérer le vrai)
            ReleaseExitedStoppedPucks();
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

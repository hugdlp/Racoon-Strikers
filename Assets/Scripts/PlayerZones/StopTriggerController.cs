
using Assets.Scripts.Player;
using Assets.Scripts.Puck;
using UnityEngine;

namespace Assets.Scripts.PlayerZones
{
    /// <summary>
    /// Zone d'arrêt (autour du corps) : réception du palet quand le joueur charge, et KO quand il arrive au-dessus
    /// de la vitesse d'éjection. Voir PlayerController.TryPuckImpact.
    /// </summary>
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

            // En dash, le palet est frappé par la zone de frappe en dash, pas reçu ici
            if (_player.State == PlayerState.Dashing) return;

            // Palet rapide : KO (règles : pas son propre tir, friendly fire du mode), puis il repart doucement
            if (!_player.TryPuckImpact(puck)) return;
            if (puck.CanBeHitBy(_playerCollider)) puck.PinchPuck(_playerCollider);
        }

    }
}

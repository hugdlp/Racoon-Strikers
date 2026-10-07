using UnityEngine;

namespace Assets.Scripts.Juice
{
    /// <summary>
    /// Fait suivre un effet à un objet en position seulement : il ne tourne pas avec lui
    /// (un joueur KO tourne sur lui-même, ses effets ne doivent pas tourbillonner).
    /// </summary>
    public class FxFollow : MonoBehaviour
    {
        public Transform target;
        public Vector3 offset;
        [Tooltip("Hauteur minimale : l'effet ne passe pas sous le sol")]
        public float minHeight;

        private void LateUpdate()
        {
            if (target == null) return;
            Vector3 position = target.position + offset;
            if (position.y < minHeight) position.y = minHeight;
            transform.position = position;
        }
    }
}

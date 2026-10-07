using UnityEngine;

namespace Assets.Scripts.Juice
{
    public enum FxAnchorPoint
    {
        /// <summary>Centre de l'objet (palet)</summary>
        Center,
        /// <summary>Bout de la queue du raton (frappe)</summary>
        Tail,
        /// <summary>Pieds (dash, glissade, charge)</summary>
        Feet,
        /// <summary>Tête (KO)</summary>
        Head,
        /// <summary>Entrée du but (célébration)</summary>
        GoalMouth,
    }

    /// <summary>
    /// Emplacement où apparaissent les particules sur un objet (joueur, palet, but).
    /// À placer sur un enfant du prefab et à positionner à la main. Sans ancre, la position de l'objet est utilisée.
    /// </summary>
    public class FxAnchor : MonoBehaviour
    {
        public FxAnchorPoint point;

        public static Transform Find(Component root, FxAnchorPoint point)
        {
            if (root == null) return null;
            foreach (var anchor in root.GetComponentsInChildren<FxAnchor>(true))
                if (anchor.point == point) return anchor.transform;
            return null;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = point switch
            {
                FxAnchorPoint.Tail => Color.yellow,
                FxAnchorPoint.Feet => Color.cyan,
                FxAnchorPoint.Head => Color.magenta,
                FxAnchorPoint.GoalMouth => Color.green,
                _ => Color.white,
            };
            Gizmos.DrawWireSphere(transform.position, 0.15f);
        }
    }
}

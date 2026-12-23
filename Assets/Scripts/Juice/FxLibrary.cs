using System;
using System.Collections.Generic;
using UnityEngine;

namespace Assets.Scripts.Juice
{
    /// <summary>Effets ponctuels déclenchés par un événement de gameplay</summary>
    public enum FxEvent
    {
        PuckShoot,
        PuckShootCharged,
        PuckDashShoot,
        PuckPinch,
        PuckStop,
        PuckBounce,
        PlayerDash,
        PlayerKnockOut,
        Goal,
        MatchWin,
        // Objets (ajoutés à la fin : les slots déjà réglés gardent leur numéro)
        /// <summary>Explosion du pétard</summary>
        ItemExplosion,
        /// <summary>Joueur touché par un objet qui l'éjecte (départ de l'envol)</summary>
        PlayerEjected,
        /// <summary>Joueur éjecté qui disparaît</summary>
        PlayerVanish,
        /// <summary>Joueur qui revient en jeu après une éjection</summary>
        PlayerRespawn,
        /// <summary>Conserve qui s'écrase sur un mur</summary>
        CanWallHit,
        /// <summary>Palet leurre qui disparaît</summary>
        DecoyPoof,
        /// <summary>Pétard qui touche le sol / rebondit</summary>
        ItemBounce,
        // Contacts entre joueurs
        /// <summary>Joueur sonné (coup de queue, tacle)</summary>
        PlayerHit,
    }

    /// <summary>Effets continus, actifs tant qu'un état dure</summary>
    public enum FxLoop
    {
        /// <summary>Palet au-dessus de la vitesse d'éjection (peut mettre KO)</summary>
        PuckFast,
        PlayerCharging,
        /// <summary>Dash et glissade</summary>
        PlayerGliding,
    }

    [Serializable]
    public class FxSlot
    {
        public FxEvent fxEvent;
        [Tooltip("Prefabs de particules instanciés ensemble (vide = pas d'effet)")]
        public List<GameObject> prefabs = new();
        [Min(0.01f)] public float scale = 1f;
        [Tooltip("Oriente l'effet (axe Z) dans la direction de l'impact / la normale du mur")]
        public bool alignToDirection = true;
        [Tooltip("Durée avant destruction (s). 0 = calculée d'après les ParticleSystem")]
        [Min(0)] public float lifetime;
    }

    [Serializable]
    public class FxLoopSlot
    {
        public FxLoop loop;
        [Tooltip("Prefab attaché à l'ancre de l'objet, ses ParticleSystem sont joués/arrêtés selon l'état")]
        public GameObject prefab;
        [Min(0.01f)] public float scale = 1f;
    }

    /// <summary>
    /// Emplacements des particules de la juiciness : un slot par événement / état.
    /// Les slots manquants sont ajoutés automatiquement, il suffit d'y glisser des prefabs.
    /// </summary>
    [CreateAssetMenu(fileName = "FxLibrary", menuName = "Raccoon Strikers/Bibliothèque FX")]
    public class FxLibrary : ScriptableObject
    {
        public List<FxSlot> events = new();
        public List<FxLoopSlot> loops = new();

        public FxSlot Get(FxEvent fxEvent) => events.Find(s => s.fxEvent == fxEvent);
        public FxLoopSlot Get(FxLoop loop) => loops.Find(s => s.loop == loop);

        private void Reset() => EnsureAllSlots();
        private void OnValidate() => EnsureAllSlots();

        public void EnsureAllSlots()
        {
            foreach (FxEvent e in Enum.GetValues(typeof(FxEvent)))
                if (Get(e) == null) events.Add(new FxSlot { fxEvent = e, alignToDirection = e != FxEvent.Goal && e != FxEvent.MatchWin });

            foreach (FxLoop l in Enum.GetValues(typeof(FxLoop)))
                if (Get(l) == null) loops.Add(new FxLoopSlot { loop = l });
        }
    }
}

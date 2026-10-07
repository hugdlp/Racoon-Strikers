using System;

namespace Assets.Scripts.Tuning
{
    /// <summary>
    /// Relie un champ d'un objet de gameplay à une valeur de <see cref="PhysicsTuning"/>.
    /// La valeur d'origine est mémorisée à la création : sans config (ou case décochée), c'est elle qui est remise.
    /// </summary>
    public sealed class TuningBinding
    {
        /// <summary>Nom du champ dans PhysicsTuning (utiliser nameof)</summary>
        public readonly string Name;
        /// <summary>Valeur d'origine de l'objet (prefab / scène)</summary>
        public readonly float Origin;

        private readonly Func<float> _get;
        private readonly Action<float> _set;

        public TuningBinding(string name, Func<float> get, Action<float> set)
        {
            Name = name;
            _get = get;
            _set = set;
            Origin = get();
        }

        public float Current => _get();

        public void Apply(PhysicsTuning tuning)
        {
            float target = tuning != null ? tuning.Get(Name).Resolve(Origin) : Origin;
            // Rien n'est réécrit quand la valeur ne change pas : sans réglage actif, l'objet reste strictement intact
            if (_get() != target) _set(target);
        }

        public static void ApplyAll(TuningBinding[] bindings, PhysicsTuning tuning)
        {
            if (bindings == null) return;
            foreach (var binding in bindings) binding.Apply(tuning);
        }

        /// <summary>Publie les valeurs d'origine (affichées par l'inspecteur et le panneau en jeu)</summary>
        public static void ReportOrigins(TuningBinding[] bindings)
        {
            if (bindings == null) return;
            foreach (var binding in bindings) PhysicsTuning.ReportOrigin(binding.Name, binding.Origin);
        }
    }
}

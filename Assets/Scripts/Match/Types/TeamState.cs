using System.Collections.Generic;
using Assets.Scripts.Player;
using UnityEngine;

namespace Assets.Scripts.Match
{
    /// <summary>
    /// État d'une équipe pendant un match (créé par le MatchController à partir du GameModeConfig).
    /// </summary>
    public class TeamState
    {
        public readonly int Index;
        public readonly TeamDefinition Definition;
        /// <summary>Collider du but défendu (null si l'arène n'a pas de but pour cette équipe)</summary>
        public readonly Collider Goal;
        public readonly List<PlayerController> Players = new();
        public int Score;

        public TeamState(int index, TeamDefinition definition, Collider goal)
        {
            Index = index;
            Definition = definition;
            Goal = goal;
        }

        public string Name => Definition.name;
        public Color Color => Definition.color;
        public int Capacity => Definition.playerCount;
        public bool HasRoom => Players.Count < Capacity;
        public Vector3 GoalPosition => Goal != null ? Goal.bounds.center : Vector3.zero;
    }
}

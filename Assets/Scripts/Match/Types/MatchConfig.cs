using System;
using System.Collections.Generic;
using UnityEngine;
using System.Linq;

[Serializable]
public class MatchConfig
{
    public List<Team> teams;

    public Team FindTeamByGoalCollider(Collider goalCollider)
    {
        return this.teams.Find((t) => t.goal == goalCollider);
    }

    public Team FindOtherTeamByGoalCollider(Collider goalCollider)
    {
        return this.teams.Find((t) => t.goal != goalCollider);
    }

    public Team FindTeamByPlayer(Collider playerCollider)
    {
        return this.teams.Find((t) => t.players.Contains(playerCollider));
    }
}
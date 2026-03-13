using System;
using System.Collections.Generic;
using Assets.Scripts.Player;
using UnityEngine;
using UnityEngine.UI;

[Serializable]
public class Team
{
    public List<Collider> players;
    public Collider goal;
    public int pointCount;
    public Text pointText;
}
using System.Collections;
using System.Collections.Generic;
using Assets.Scripts.Puck;
using Unity.VisualScripting;
using UnityEngine;

public class MatchController : MonoBehaviour
{
    [SerializeField] private MatchConfig matchConfig;
    [SerializeField] private CanvasGroup pointsCanvas;
    [SerializeField] private PuckController Puck;

    public void ManagePoint(Collider goalCollider, Collider lastStriker)
    {
        var winTeam = matchConfig.FindOtherTeamByGoalCollider(goalCollider);
        winTeam.pointCount += 1;
        winTeam.pointText.text = "" + winTeam.pointCount;
        StartCoroutine(DisplayPoints());
    }
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {

    }

    // Update is called once per frame
    void Update()
    {

    }

    IEnumerator DisplayPoints()
    {
        Puck.ResetPos();
        pointsCanvas.alpha = 1;
        yield return new WaitForSeconds(3);
        pointsCanvas.alpha = 0;
        Puck.LaunchRandomly();
    }
}

using System.Text.RegularExpressions;
using Assets.Scripts.Puck;
using UnityEngine;

[RequireComponent(typeof(BoxCollider))]
public class GoalTriggerNotifier : MonoBehaviour
{
    private Collider _collider;
    void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Puck"))
        {
            //envoi d'un message au match
            FindAnyObjectByType<MatchController>().ManagePoint(_collider, other.GetComponent<PuckController>().LastStriker);
        }
    }

    void OnTriggerExit(Collider other)
    {

    }

    void Awake()
    {
        _collider = GetComponent<BoxCollider>();
    }

    void Update()
    {

    }
}

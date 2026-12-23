using System.Collections;
using UnityEngine;

public class KillYourself : MonoBehaviour
{
    [SerializeField] private float lifeDuration;
    private void Start()
    {
        StartCoroutine(WaitAndKillYourself());
    }

    private IEnumerator WaitAndKillYourself()
    {
        yield return new WaitForSeconds(lifeDuration);
        Destroy(gameObject);
    }
}

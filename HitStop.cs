using System.Collections;
using UnityEngine;

public class HitStop : MonoBehaviour
{
    private static HitStop instance;
    private Coroutine routine;
    private float previousTimeScale = 1f;

    private void Awake()
    {
        instance = this;
    }

    public static void Freeze(float duration = 0.08f)
    {
        if (instance == null) return;
        instance.StartFreeze(duration);
    }

    private void StartFreeze(float duration)
    {
        // Restart cleanly if a freeze is already running
        if (routine != null)
        {
            StopCoroutine(routine);
            Time.timeScale = previousTimeScale;
        }
        routine = StartCoroutine(FreezeRoutine(duration));
    }

    private IEnumerator FreezeRoutine(float duration)
    {
        previousTimeScale = Time.timeScale;
        Time.timeScale = 0f;

        // Realtime variant: not affected by timeScale
        yield return new WaitForSecondsRealtime(duration);

        // Si le joueur a mis en pause pendant le freeze, on ne relance pas le temps
        Time.timeScale = PauseMenu.IsPaused ? 0f : previousTimeScale;
        routine = null;
    }

    private void OnDisable()
    {
        // Safety: never leave the game stuck at timeScale 0
        if (routine != null) Time.timeScale = previousTimeScale;
    }
}
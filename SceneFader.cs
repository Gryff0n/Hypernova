using System;
using System.Collections;
using UnityEngine;

public class SceneFader : MonoBehaviour
{
    public static SceneFader Instance { get; private set; }

    [SerializeField] private CanvasGroup fadeGroup;
    [SerializeField] private float fadeOutDuration = 0.4f; // to black
    [SerializeField] private float fadeInDuration = 0.4f;  // back to the scene

    private Coroutine current;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(transform.root.gameObject); // root requis par Unity
        fadeGroup.alpha = 0f;
    }

    /// <summary>Fades to black, then calls onBlack once the screen is fully black.</summary>
    public void FadeOut(Action onBlack) => Play(FadeOutRoutine(onBlack));

    /// <summary>Fades from black back to the scene.</summary>
    public void FadeIn() => Play(FadeInRoutine());

    private void Play(IEnumerator routine)
    {
        if (current != null) StopCoroutine(current);
        current = StartCoroutine(routine);
    }

    private IEnumerator FadeOutRoutine(Action onBlack)
    {
        fadeGroup.blocksRaycasts = true; // block clicks during the transition
        yield return Fade(1f, fadeOutDuration);
        current = null;
        onBlack?.Invoke();
    }

    private IEnumerator FadeInRoutine()
    {
        yield return Fade(0f, fadeInDuration);
        fadeGroup.blocksRaycasts = false;
        current = null;
    }

    private IEnumerator Fade(float target, float duration)
    {
        float start = fadeGroup.alpha;
        float t = 0f;

        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            fadeGroup.alpha = Mathf.Lerp(start, target, t / duration);
            yield return null;
        }

        fadeGroup.alpha = target;
    }
}
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Écran "Best played with controller" : fade-in du message + logo manette,
/// pause, puis fade to black et chargement de la scène suivante.
/// À placer sur un GameObject de la scène (ex: "SplashController").
/// </summary>
public class ControllerSplash : MonoBehaviour
{
    [Header("Références UI")]
    [Tooltip("CanvasGroup qui contient le texte + le logo")]
    [SerializeField] private CanvasGroup content;
    [Tooltip("CanvasGroup d'une image noire plein écran (alpha 0 au départ)")]
    [SerializeField] private CanvasGroup blackOverlay;

    [Header("Timings (secondes)")]
    [SerializeField] private float fadeInDuration = 1f;
    [SerializeField] private float displayDuration = 3f;
    [SerializeField] private float fadeToBlackDuration = 1f;
    [Tooltip("Petite pause dans le noir avant de charger la scène")]
    [SerializeField] private float blackHoldDuration = 0.25f;

    [Header("Scène suivante")]
    [Tooltip("Nom de la scène à charger. Laisse vide pour charger la scène suivante dans les Build Settings.")]
    [SerializeField] private string nextSceneName = "";

    [Header("Options")]
    [Tooltip("Permet de passer l'écran en appuyant sur une touche / un bouton")]
    [SerializeField] private bool allowSkip = true;

    private bool skipRequested;

    private void Start()
    {
        if (content != null) content.alpha = 0f;
        if (blackOverlay != null) blackOverlay.alpha = 0f;
        StartCoroutine(Sequence());
    }

    private void Update()
    {
        if (!allowSkip || skipRequested) return;

        skipRequested = AnySkipInput();
    }

    private static bool AnySkipInput()
    {
#if ENABLE_INPUT_SYSTEM
        // Nouveau Input System
        var keyboard = Keyboard.current;
        if (keyboard != null && keyboard.anyKey.wasPressedThisFrame) return true;

        var mouse = Mouse.current;
        if (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame)) return true;

        var pad = Gamepad.current;
        if (pad != null &&
            (pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame ||
             pad.buttonWest.wasPressedThisFrame || pad.buttonNorth.wasPressedThisFrame ||
             pad.startButton.wasPressedThisFrame)) return true;

        var touch = Touchscreen.current;
        if (touch != null && touch.primaryTouch.press.wasPressedThisFrame) return true;

        return false;
#elif ENABLE_LEGACY_INPUT_MANAGER
        // Ancien Input Manager
        return Input.anyKeyDown;
#else
        return false;
#endif
    }

    private IEnumerator Sequence()
    {
        // 1. Fade-in du contenu
        yield return Fade(content, 0f, 1f, fadeInDuration);

        // 2. Affichage (interrompu si skip)
        float t = 0f;
        while (t < displayDuration && !skipRequested)
        {
            t += Time.unscaledDeltaTime;
            yield return null;
        }

        // 3. Fade to black
        yield return Fade(blackOverlay, 0f, 1f, fadeToBlackDuration);
        yield return new WaitForSecondsRealtime(blackHoldDuration);

        // 4. Chargement de la scène suivante
        AsyncOperation op = string.IsNullOrEmpty(nextSceneName)
            ? SceneManager.LoadSceneAsync(SceneManager.GetActiveScene().buildIndex + 1)
            : SceneManager.LoadSceneAsync(nextSceneName);

        while (op != null && !op.isDone) yield return null;
    }

    private static IEnumerator Fade(CanvasGroup group, float from, float to, float duration)
    {
        if (group == null) yield break;

        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            group.alpha = Mathf.Lerp(from, to, t / duration);
            yield return null;
        }
        group.alpha = to;
    }
}
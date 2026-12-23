using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Retry d'un niveau SANS recharger la scène : le vaisseau, la course, les obstacles et les caméras
/// sont remis à leur état de départ en une frame, derrière un fondu au noir très court.
///
/// Créé automatiquement par SceneLoader dans chaque niveau (= scène qui contient un RaceManager) :
/// rien à placer dans les scènes. Pour régler le fondu dans l'inspector, tu peux aussi en poser un
/// à la main sur un objet du niveau (SceneLoader n'en crée un que s'il n'y en a pas déjà).
///
/// Appelé via SceneLoader.Reload() (touche R / Y, bouton Retry).
/// </summary>
public class LevelResetter : MonoBehaviour
{
    public static LevelResetter Instance { get; private set; }

    [Header("Fondu au retry (overlay noir intégré, indépendant du SceneFader)")]
    [SerializeField] private bool useFade = true;
    [SerializeField] private float fadeOutDuration = 0.12f;
    [SerializeField] private float fadeInDuration = 0.2f;

    private CanvasGroup overlay;
    private bool resetting;

    private RaceManager race;
    private Spaceship ship;
    private RaceEndScreen endScreen;
    private CameraFollow cameraFollow;
    private CameraSpeedZoom cameraZoom;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>Lance le retry (avec fondu si activé). Ignoré si un retry est déjà en cours.</summary>
    public void RequestReset()
    {
        if (resetting) return;
        resetting = true;

        // Ferme le panel de pause et reprend le jeu tout de suite, pas après le fondu
        PauseMenu.ResumeAll();

        if (useFade && (fadeOutDuration > 0f || fadeInDuration > 0f))
        {
            StartCoroutine(ResetWithFade());
        }
        else
        {
            ResetLevel();
            resetting = false;
        }
    }

    private IEnumerator ResetWithFade()
    {
        EnsureOverlay();

        yield return FadeTo(1f, fadeOutDuration);
        ResetLevel();
        yield return null; // une frame pour que le niveau remis à zéro soit rendu avant de rouvrir l'écran
        yield return FadeTo(0f, fadeInDuration);

        resetting = false;
    }

    private IEnumerator FadeTo(float target, float duration)
    {
        float start = overlay.alpha;
        float t = 0f;

        // unscaledDeltaTime : fonctionne aussi en pause (Time.timeScale = 0)
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            overlay.alpha = Mathf.Lerp(start, target, t / duration);
            yield return null;
        }

        overlay.alpha = target;
    }

    private void EnsureOverlay()
    {
        if (overlay != null) return;

        GameObject go = new GameObject("RetryFade", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup), typeof(Image));
        go.transform.SetParent(transform, false);

        Canvas canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000; // au-dessus de tout le reste de l'UI

        Image image = go.GetComponent<Image>();
        image.color = Color.black;
        image.raycastTarget = false;

        overlay = go.GetComponent<CanvasGroup>();
        overlay.alpha = 0f;
        overlay.interactable = false;
        overlay.blocksRaycasts = false;
    }

    private void ResolveReferences()
    {
        if (race == null) race = FindFirstObjectByType<RaceManager>(FindObjectsInactive.Include);
        if (ship == null) ship = FindFirstObjectByType<Spaceship>(FindObjectsInactive.Include);
        if (endScreen == null) endScreen = FindFirstObjectByType<RaceEndScreen>(FindObjectsInactive.Include);
        if (cameraFollow == null) cameraFollow = FindFirstObjectByType<CameraFollow>(FindObjectsInactive.Include);
        if (cameraZoom == null) cameraZoom = FindFirstObjectByType<CameraSpeedZoom>(FindObjectsInactive.Include);
    }

    private readonly List<GameObject> ghostVfx = new List<GameObject>();

    // Appelle ça dans ResetLevel(), juste après la boucle des KillYourself
    private void RecycleVfx()
    {
        // 1. Les restes de l'avant-dernier essai disparaissent
        foreach (GameObject g in ghostVfx)
            if (g != null) Destroy(g);
        ghostVfx.Clear();

        // 2. Ceux de l'essai qui vient de finir deviennent les "fantômes"
        foreach (ParticleSystem ps in FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None))
        {
            if (ps.transform.parent != null) continue;     // seulement les prefabs instanciés à la racine
            if (ps.main.loop) continue;                    // ignore les effets d'ambiance en boucle
            if (ps.GetComponentInParent<Spaceship>() != null) continue;
            ghostVfx.Add(ps.gameObject);
        }
    }

    /// <summary>Remet tout le niveau à son état de départ, immédiatement.</summary>
    private void ResetLevel()
    {
        ResolveReferences();

        // Pause : on reprend d'abord (Time.timeScale = 1, actions du vaisseau réactivées)
        PauseMenu.ResumeAll();

        // Rockets en vol, puis effets temporaires (explosions, particules...)
        foreach (Rocket rocket in FindObjectsByType<Rocket>(FindObjectsSortMode.None))
            Destroy(rocket.gameObject);

        foreach (KillYourself temporary in FindObjectsByType<KillYourself>(FindObjectsSortMode.None))
            Destroy(temporary.gameObject);

        RecycleVfx();

        // Obstacles détruits par une rocket (désactivés) ou déplacés
        foreach (Obstacle obstacle in FindObjectsByType<Obstacle>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            obstacle.ResetState();

        // Le vaisseau d'abord : RestartRace() lui rend ensuite le contrôle et le replace au départ
        if (ship != null) ship.ResetState();
        if (race != null) race.RestartRace();
        if (endScreen != null) endScreen.Hide();

        CameraShake.Cancel();
        if (cameraFollow != null) cameraFollow.SnapToTarget();
        if (cameraZoom != null) cameraZoom.Snap();

        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(null);

        Debug.Log("[LevelResetter] Niveau réinitialisé");
    }
}
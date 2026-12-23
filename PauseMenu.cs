using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using System.Collections.Generic;

/// <summary>
/// Pause du jeu : P (clavier) ou bouton Menu / Start (manette) ouvre le panel de pause et met
/// Time.timeScale à 0. Le même bouton (ou le bouton Resume de l'UI) reprend la partie.
///
/// MISE EN PLACE (dans la scène du niveau)
///  1. Crée le panel de pause dans ton Canvas, avec un bouton Resume dont l'OnClick appelle
///     PauseMenu.Resume().
///  2. Ajoute ce composant sur un objet DIFFÉRENT du panel (par exemple le Canvas) : le panel est
///     désactivé quand on n'est pas en pause, il ne doit donc pas porter le script.
///  3. Assigne le panel, le bouton Resume (sélectionné à l'ouverture pour la manette / le clavier)
///     et les InputActionReference de gameplay du vaisseau (Move, Fire, Boost : les mêmes que dans
///     Spaceship) pour qu'on ne puisse ni tirer ni booster pendant la pause.
///
/// Depuis un autre script : PauseMenu.IsPaused, et sur l'instance Pause() / Resume() / Toggle().
/// Si le niveau est quitté ou rechargé pendant la pause (R / Y, bouton Restart ou Menu principal),
/// le temps est remis à la normale automatiquement.
/// </summary>
public class PauseMenu : MonoBehaviour
{
    /// <summary>true tant que le jeu est en pause (utilisé par HitStop pour ne pas relancer le temps).</summary>
    public static bool IsPaused { get; private set; }

    [Header("UI")]
    [Tooltip("Panel affiché pendant la pause (ne doit PAS être l'objet qui porte ce script)")]
    [SerializeField] private GameObject panel;
    [Tooltip("Élément sélectionné à l'ouverture (le bouton Resume), pour la navigation manette / clavier")]
    [SerializeField] private Selectable firstSelected;

    [Header("Gameplay")]
    [Tooltip("Actions du vaisseau (Move, Fire, Boost...) désactivées pendant la pause. Mettre les mêmes que dans Spaceship.")]
    [SerializeField] private InputActionReference[] gameplayActions;
    [Tooltip("(Optionnel) Course du niveau : on ne peut plus mettre en pause une fois la ligne d'arrivée franchie")]
    [SerializeField] private RaceManager race;

    private InputAction pauseAction;
    private bool paused;
    private static readonly List<PauseMenu> instances = new List<PauseMenu>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        IsPaused = false;
        instances.Clear();
    }

    private void Awake()
    {
        instances.Add(this);

        if (panel == gameObject)
            Debug.LogError("PauseMenu : le panel ne doit pas être l'objet qui porte ce script (il serait désactivé avec lui).", this);

        if (gameplayActions == null || gameplayActions.Length == 0)
            Debug.LogWarning("PauseMenu : aucune action de gameplay assignée, le vaisseau pourra tirer et booster pendant la pause.", this);

        pauseAction = new InputAction("Pause", InputActionType.Button);
        pauseAction.AddBinding("<Keyboard>/p");
        pauseAction.AddBinding("<Gamepad>/start");

        if (panel != null) panel.SetActive(false);
    }

    private void OnEnable() => pauseAction.Enable();

    private void OnDisable() => pauseAction.Disable();

    private void OnDestroy()
    {
        instances.Remove(this);

        if (paused)
        {
            paused = false;
            IsPaused = false;
            Time.timeScale = 1f;
            SetGameplayInput(true);
            InputSystem.ResumeHaptics();
        }

        pauseAction?.Dispose();
    }

    private void Update()
    {
        if (pauseAction.WasPressedThisFrame())
            Toggle();
    }

    public void Toggle()
    {
        if (paused) Resume();
        else Pause();
    }

    public void Pause()
    {
        if (paused) return;

        if (race == null) race = FindFirstObjectByType<RaceManager>(FindObjectsInactive.Include);
        if (race == null) Debug.LogWarning("[PauseMenu] Aucun RaceManager trouvé. Scène active : " + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
        if (race != null && !race.IsRunning) return;


        paused = true;
        IsPaused = true;

        Time.timeScale = 0f;
        SetGameplayInput(false);
        CameraShake.Cancel();
        InputSystem.ResetHaptics();   // coupe les moteurs de toutes les manettes

        if (panel != null) panel.SetActive(true);
        SelectFirst();
    }

    /// <summary>À brancher sur l'OnClick du bouton Resume.</summary>
    public void Resume()
    {
        // Tolère un panel resté affiché alors que 'paused' est faux
        if (!paused && (panel == null || !panel.activeSelf)) return;
        ForceResume();
    }

    /// <summary>Ferme tous les panels de pause et reprend le jeu, quel que soit l'état interne.</summary>
    public static void ResumeAll()
    {
        for (int i = instances.Count - 1; i >= 0; i--)
            if (instances[i] != null) instances[i].ForceResume();

        if (instances.Count > 1)
            Debug.LogWarning($"[PauseMenu] {instances.Count} instances dans la scène : il devrait n'y en avoir qu'une.");
    }

    private void ForceResume()
    {
        paused = false;
        IsPaused = false;
        Time.timeScale = 1f;
        SetGameplayInput(true);
        InputSystem.ResumeHaptics();

        if (panel != null) panel.SetActive(false);
        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(null);
    }

    private void SetGameplayInput(bool enabled)
    {
        if (gameplayActions == null) return;

        foreach (InputActionReference reference in gameplayActions)
        {
            if (reference == null || reference.action == null) continue;

            if (enabled) reference.action.Enable();
            else reference.action.Disable();
        }
    }

    private void SelectFirst()
    {
        if (firstSelected == null || EventSystem.current == null) return;

        EventSystem.current.SetSelectedGameObject(null);
        EventSystem.current.SetSelectedGameObject(firstSelected.gameObject);
    }
}
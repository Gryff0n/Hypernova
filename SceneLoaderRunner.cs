using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Objet persistant cr par SceneLoader : lit la touche de retry et sert de support aux coroutines.</summary>
public class SceneLoaderRunner : MonoBehaviour
{
    private InputAction retryAction;
    private RaceManager race;

    private void Awake()
    {
        retryAction = new InputAction("Retry", InputActionType.Button);
        retryAction.AddBinding("<Keyboard>/r");
        retryAction.AddBinding("<Gamepad>/buttonNorth"); // Y (Xbox) / Triangle (PlayStation)
    }

    private void OnEnable() => retryAction.Enable();

    private void OnDisable() => retryAction.Disable();

    private void OnDestroy() => retryAction.Dispose();

    private void Start() => SceneLoader.EnsureSceneHandled();

    private void Update()
    {
        if (!retryAction.WasPressedThisFrame()) return;

        Debug.Log($"[SceneLoader] Touche retry détectée (IsInLevel = {SceneLoader.IsInLevel})");
        if (!SceneLoader.IsInLevel) return;

        // Course terminée : la touche ne fait plus rien (le bouton de l'écran de fin reste utilisable)
        if (race == null) race = FindFirstObjectByType<RaceManager>();
        if (race != null && race.HasFinished) return;

        SceneLoader.Reload(true);
    }
}
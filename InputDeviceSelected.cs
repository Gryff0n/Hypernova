using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Bascule automatiquement entre "manette" et "souris" selon le dernier périphérique utilisé :
///  - manette utilisée -> curseur masqué et verrouillé (la souris n'agit plus sur l'UI)
///  - souris bougée / cliquée -> curseur de nouveau visible et libre
///
/// Créé automatiquement au lancement du jeu : rien à placer dans les scènes.
/// </summary>
public class InputDeviceCursor : MonoBehaviour
{
    // Seuil d'actionnement d'un contrôle de manette (évite que le drift d'un stick ne déclenche le mode manette)
    private const float GamepadThreshold = 0.3f;
    // Déplacement minimal de la souris (en pixels / frame) pour repasser en mode souris
    private const float MouseMoveThreshold = 2f;

    public static bool UsingGamepad { get; private set; }

    private static InputDeviceCursor instance;

    // Dernier élément d'UI sélectionné pendant qu'on jouait à la manette
    private GameObject lastGamepadSelection;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
        UsingGamepad = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        if (instance != null) return;

        GameObject holder = new GameObject("InputDeviceCursor");
        instance = holder.AddComponent<InputDeviceCursor>();
        DontDestroyOnLoad(holder);
    }

    private void Start()
    {
        Apply(false);
    }

    private void Update()
    {
        if (UsingGamepad)
        {
            // On mémorise la sélection tant qu'on est à la manette
            // (la sélection modifiée par la souris, elle, n'est pas mémorisée)
            RememberSelection();
            if (MouseUsed()) Apply(false);
        }
        else
        {
            if (GamepadUsed())
            {
                Apply(true);
                RestoreSelection();
            }
        }
    }

    private void RememberSelection()
    {
        EventSystem es = EventSystem.current;
        if (es == null) return;

        GameObject selected = es.currentSelectedGameObject;
        if (selected != null && selected.activeInHierarchy)
            lastGamepadSelection = selected;
    }

    // Au retour à la manette : on remet la dernière sélection (si elle existe encore),
    // sinon on retombe sur le "First Selected" de l'EventSystem si rien n'est sélectionné.
    private void RestoreSelection()
    {
        EventSystem es = EventSystem.current;
        if (es == null) return;

        if (IsValidSelection(lastGamepadSelection))
        {
            es.SetSelectedGameObject(lastGamepadSelection);
        }
        else if (es.currentSelectedGameObject == null && IsValidSelection(es.firstSelectedGameObject))
        {
            es.SetSelectedGameObject(es.firstSelectedGameObject);
        }
    }

    private static bool IsValidSelection(GameObject go)
    {
        if (go == null || !go.activeInHierarchy) return false;

        Selectable selectable = go.GetComponent<Selectable>();
        return selectable == null || selectable.IsInteractable();
    }

    // Le curseur est remis à l'état voulu quand la fenêtre reprend le focus
    // (le verrouillage est perdu quand on alt-tab ou qu'on appuie sur Échap dans l'éditeur).
    private void OnApplicationFocus(bool hasFocus)
    {
        if (hasFocus) Apply(UsingGamepad);
    }

    private static void Apply(bool gamepad)
    {
        UsingGamepad = gamepad;
        Cursor.visible = !gamepad;
        Cursor.lockState = gamepad ? CursorLockMode.Locked : CursorLockMode.None;
    }

    private static bool GamepadUsed()
    {
        Gamepad pad = Gamepad.current;
        if (pad == null || !pad.wasUpdatedThisFrame) return false;

        foreach (InputControl control in pad.allControls)
        {
            // On ne regarde que les boutons, gâchettes et sticks (pas les contrôles composites en doublon)
            if (control is ButtonControl || control is StickControl)
            {
                if (control.IsActuated(GamepadThreshold)) return true;
            }
        }
        return false;
    }

    private static bool MouseUsed()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null || !mouse.wasUpdatedThisFrame) return false;

        return mouse.delta.ReadValue().magnitude > MouseMoveThreshold
            || mouse.leftButton.wasPressedThisFrame
            || mouse.rightButton.wasPressedThisFrame
            || mouse.middleButton.wasPressedThisFrame
            || mouse.scroll.ReadValue().sqrMagnitude > 0f;
    }
}
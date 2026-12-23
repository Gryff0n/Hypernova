using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// À poser sur un bouton ou un slider : son au survol, à la sélection manette et au clic.
/// Sur un slider : le son de survol joue quand la valeur change (pas de son de clic).
/// Fonctionne en pause.
/// </summary>
[RequireComponent(typeof(Selectable))]
public class UISfx : MonoBehaviour,
    IPointerEnterHandler, ISelectHandler, IPointerClickHandler, ISubmitHandler
{
    [SerializeField] private Sfx.Sound hoverSound = Sfx.Sound.UIHover;
    [SerializeField] private Sfx.Sound clickSound = Sfx.Sound.UIClick;

    [Header("Slider")]
    [Tooltip("Délai minimum entre deux sons pendant qu'on fait glisser un slider")]
    [SerializeField] private float sliderSoundInterval = 0.06f;

    private Selectable selectable;
    private Slider slider;
    private float enabledAt;
    private float lastSliderSoundAt = -999f;

    private void Awake()
    {
        selectable = GetComponent<Selectable>();
        slider = selectable as Slider;
    }

    private void OnEnable()
    {
        enabledAt = Time.unscaledTime;
        if (slider != null) slider.onValueChanged.AddListener(OnSliderChanged);
    }

    private void OnDisable()
    {
        if (slider != null) slider.onValueChanged.RemoveListener(OnSliderChanged);
    }

    private bool CanPlay => selectable == null || selectable.interactable;

    // Slider : son à chaque changement de valeur, limité pour ne pas saturer en glissant
    private void OnSliderChanged(float value)
    {
        if (!CanPlay) return;
        if (Time.unscaledTime - lastSliderSoundAt < sliderSoundInterval) return;

        lastSliderSoundAt = Time.unscaledTime;
        Sfx.Play(hoverSound);
    }

    // Souris : survol
    public void OnPointerEnter(PointerEventData eventData)
    {
        if (CanPlay) Sfx.Play(hoverSound);
    }

    // Manette : navigation. Ignoré à la souris (un clic sélectionne le bouton) et juste après
    // l'apparition du menu (sélection automatique du premier bouton).
    public void OnSelect(BaseEventData eventData)
    {
        if (!CanPlay) return;
        if (!InputDeviceCursor.UsingGamepad) return;
        if (Time.unscaledTime - enabledAt < 0.15f) return;
        Sfx.Play(hoverSound);
    }

    // Souris : clic (pas sur un slider, où le son joue au changement de valeur)
    public void OnPointerClick(PointerEventData eventData)
    {
        if (CanPlay && slider == null) Sfx.Play(clickSound);
    }

    // Manette / clavier : validation
    public void OnSubmit(BaseEventData eventData)
    {
        if (CanPlay && slider == null) Sfx.Play(clickSound);
    }
}
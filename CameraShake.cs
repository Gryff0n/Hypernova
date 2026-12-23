using UnityEngine;
using UnityEngine.InputSystem;
using System.Runtime.InteropServices;
/// <summary>
/// À mettre sur la Camera (ou n'importe quel objet de la scène).
/// Ce script ne déplace PAS la camera : il calcule un décalage (CameraShake.Offset)
/// que CameraFollow ajoute à sa propre position.
///
/// Utilisation depuis n'importe quel script :
///     CameraShake.SmallShake();
///     CameraShake.MediumShake();
///     CameraShake.BigShake();
///     CameraShake.Shake(0.3f, 0.5f, 25f, false);   // version entièrement personnalisée
/// Les valeurs des trois presets se règlent dans l'inspecteur du composant.
/// </summary>
public class CameraShake : MonoBehaviour
{
    [System.Serializable]
    public struct ShakePreset
    {
        [Tooltip("Amplitude max du tremblement (en unités du monde)")]
        public float magnitude;

        [Tooltip("Durée en secondes")]
        public float duration;

        [Tooltip("Secousses par seconde. 0 = aléatoire à chaque frame (nerveux), > 0 = mouvement fluide (ex : 15 à 30)")]
        public float frequency;

        [Tooltip("true = l'intensité diminue jusqu'à 0, false = constante puis arrêt net")]
        public bool fadeOut;

        public ShakePreset(float magnitude, float duration, float frequency = 0f, bool fadeOut = true)
        {
            this.magnitude = magnitude;
            this.duration = duration;
            this.frequency = frequency;
            this.fadeOut = fadeOut;
        }
    }

    [Header("Presets")]
    [SerializeField] private ShakePreset small = new ShakePreset(0.1f, 0.1f);
    [SerializeField] private ShakePreset medium = new ShakePreset(0.25f, 0.2f);
    [SerializeField] private ShakePreset big = new ShakePreset(0.5f, 0.4f);

    [Header("Haptics (manette)")]
    [SerializeField] private bool enableHaptics = true;
    [Tooltip("Force de shake qui correspond à une vibration maximale. Un shake >= à cette valeur = 100%.")]
    [SerializeField] private float hapticReferenceMagnitude = 0.5f;
    [Tooltip("Moteur grave (vibration lourde)")]
    [SerializeField, Range(0f, 1f)] private float lowMotorMultiplier = 1f;
    [Tooltip("Moteur aigu (vibration fine)")]
    [SerializeField, Range(0f, 1f)] private float highMotorMultiplier = 0.6f;

    private bool hapticsActive;

    private static CameraShake instance;

    private Vector3 currentOffset;
    private float magnitude;
    private float duration;
    private float timeRemaining;
    private float frequency;
    private bool fadeOut;
    private Vector2 noiseSeed;

    /// <summary>Décalage actuel dû au shake, à ajouter à la position de la camera.</summary>
    public static Vector3 Offset => instance != null ? instance.currentOffset : Vector3.zero;

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern void WebGamepadRumble(int durationMs, float weak, float strong);
    [DllImport("__Internal")] private static extern void WebGamepadStopRumble();
    private float nextWebHaptic;
#endif

    private void Awake()
    {
        instance = this;
    }

    private void OnDestroy()
    {
        StopHaptics();
        if (instance == this) instance = null;
    }

    // ------------------------------------------------------------------
    // API publique
    // ------------------------------------------------------------------

    /// <summary>
    /// Tremblement entièrement personnalisable. Ne fait rien s'il n'y a pas de CameraShake dans la scène.
    /// </summary>
    /// <param name="magnitude">Amplitude max du tremblement (en unités du monde).</param>
    /// <param name="duration">Durée en secondes.</param>
    /// <param name="frequency">Secousses par seconde. 0 = position aléatoire à chaque frame (très nerveux),
    /// valeur > 0 = mouvement plus fluide (ex : 15 à 30).</param>
    /// <param name="fadeOut">true = l'intensité diminue jusqu'à 0, false = intensité constante puis arrêt net.</param>
    public static void Shake(float magnitude, float duration, float frequency = 0f, bool fadeOut = true)
    {
        if (instance == null) return;
        instance.StartShake(magnitude, duration, frequency, fadeOut);
    }

    /// <summary>Annule le shake en cours et coupe les vibrations (utilisé par la pause).</summary>
    public static void Cancel()
    {
        if (instance == null) return;
        instance.timeRemaining = 0f;
        instance.currentOffset = Vector3.zero;
        instance.StopHaptics();
    }

    public static void SmallShake() => PlayPreset(instance != null ? instance.small : default);
    public static void MediumShake() => PlayPreset(instance != null ? instance.medium : default);
    public static void BigShake() => PlayPreset(instance != null ? instance.big : default);

    // ------------------------------------------------------------------
    // Interne
    // ------------------------------------------------------------------

    private void UpdateHaptics(float strength)
    {
        if (!enableHaptics) return;

        float intensity = Mathf.Clamp01(strength / Mathf.Max(0.0001f, hapticReferenceMagnitude));

#if UNITY_WEBGL && !UNITY_EDITOR
    // Don't spam the browser every frame: send a short effect ~20 times/sec
    if (Time.unscaledTime < nextWebHaptic) return;
    nextWebHaptic = Time.unscaledTime + 0.05f;
    WebGamepadRumble(100, intensity * highMotorMultiplier, intensity * lowMotorMultiplier);
    hapticsActive = true;
#else
        Gamepad pad = Gamepad.current;
        if (pad == null) return;
        pad.SetMotorSpeeds(intensity * lowMotorMultiplier, intensity * highMotorMultiplier);
        hapticsActive = true;
#endif
    }

    private void StopHaptics()
    {
        if (!hapticsActive) return;
        hapticsActive = false;

#if UNITY_WEBGL && !UNITY_EDITOR
    WebGamepadStopRumble();
#else
        Gamepad pad = Gamepad.current;
        if (pad != null) pad.ResetHaptics();
#endif
    }

    private void OnDisable() => StopHaptics();
    private static void PlayPreset(ShakePreset preset)
    {
        Shake(preset.magnitude, preset.duration, preset.frequency, preset.fadeOut);
    }

    private void StartShake(float newMagnitude, float newDuration, float newFrequency, bool newFadeOut)
    {
        // Un shake plus faible ne vient pas écraser un shake plus fort encore en cours
        if (newMagnitude < CurrentStrength()) return;

        magnitude = newMagnitude;
        duration = Mathf.Max(0.01f, newDuration);
        timeRemaining = duration;
        frequency = newFrequency;
        fadeOut = newFadeOut;
        noiseSeed = new Vector2(Random.value * 100f, Random.value * 100f);
    }

    private float CurrentStrength()
    {
        if (timeRemaining <= 0f) return 0f;
        return fadeOut ? magnitude * (timeRemaining / duration) : magnitude;
    }

    // Update s'exécute avant tous les LateUpdate : CameraFollow lit donc toujours un offset à jour
    private void Update()
    {
        if (timeRemaining <= 0f)
        {
            currentOffset = Vector3.zero;
            StopHaptics();
            return;
        }

        timeRemaining -= Time.deltaTime;

        if (timeRemaining <= 0f)
        {
            currentOffset = Vector3.zero;
            StopHaptics();
            return;
        }

        float strength = CurrentStrength();
        Vector2 offset;

        if (frequency > 0f)
        {
            float t = (duration - timeRemaining) * frequency;
            offset = new Vector2(
                Mathf.PerlinNoise(noiseSeed.x, t) * 2f - 1f,
                Mathf.PerlinNoise(noiseSeed.y, t) * 2f - 1f) * strength;
        }
        else
        {
            offset = Random.insideUnitCircle * strength;
        }

        currentOffset = offset;
        UpdateHaptics(strength);
    }
}
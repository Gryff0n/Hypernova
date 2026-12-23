using UnityEngine;

/// <summary>
/// Fait dériver doucement la caméra du menu (dérive + léger balancement + "respiration" du zoom)
/// pour animer le fond étoilé via le parallax de StarfieldLayer.
/// À placer sur la Main Camera de la scène Menu.
/// </summary>
[RequireComponent(typeof(Camera))]
public class MenuCameraDrift : MonoBehaviour
{
    [Header("Dérive continue (unités / seconde)")]
    [SerializeField] private Vector2 driftSpeed = new Vector2(0.35f, 0.08f);

    [Header("Balancement")]
    [SerializeField] private Vector2 swayAmplitude = new Vector2(0.6f, 0.4f);
    [SerializeField] private float swayPeriod = 14f;

    [Header("Respiration du zoom (caméra orthographique)")]
    [SerializeField] private bool breathe = true;
    [SerializeField] private float breatheAmount = 0.25f;
    [SerializeField] private float breathePeriod = 22f;

    private Camera cam;
    private Vector3 startPos;
    private float startSize;

    private void Awake()
    {
        cam = GetComponent<Camera>();
        startPos = transform.position;
        startSize = cam.orthographic ? cam.orthographicSize : 0f;
    }

    private void Update()
    {
        // unscaledTime : continue de bouger même si le menu met Time.timeScale à 0
        float t = Time.unscaledTime;

        float swayPhase = t * Mathf.PI * 2f / Mathf.Max(0.01f, swayPeriod);
        Vector2 sway = new Vector2(
            Mathf.Sin(swayPhase) * swayAmplitude.x,
            Mathf.Sin(swayPhase * 0.7f + 1.3f) * swayAmplitude.y);

        Vector2 offset = driftSpeed * t + sway;
        transform.position = new Vector3(startPos.x + offset.x, startPos.y + offset.y, startPos.z);

        if (breathe && cam.orthographic)
        {
            float breathePhase = t * Mathf.PI * 2f / Mathf.Max(0.01f, breathePeriod);
            cam.orthographicSize = startSize + Mathf.Sin(breathePhase) * breatheAmount;
        }
    }
}
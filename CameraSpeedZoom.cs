using UnityEngine;

[RequireComponent(typeof(Camera))]
public class CameraSpeedZoom : MonoBehaviour
{
    [Header("Target")]
    [SerializeField] private Rigidbody2D target;

    [Header("Zoom Range (Orthographic Size)")]
    [SerializeField] private float minSize = 5f;    // zoom when standing still
    [SerializeField] private float maxSize = 9f;    // zoom at full speed

    [Header("Speed Mapping")]
    [SerializeField] private float speedForMaxZoom = 10f; // speed at which the camera is fully zoomed out (match your ship's maxSpeed)
    [SerializeField] private AnimationCurve zoomCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f); // shape of the zoom (x = speed %, y = zoom %)

    [Header("Smoothing")]
    [SerializeField] private float zoomOutSpeed = 2f; // how fast it zooms out when accelerating
    [SerializeField] private float zoomInSpeed = 1f;  // how fast it zooms back in when slowing down

    private Camera cam;

    private void Awake()
    {
        cam = GetComponent<Camera>();
        cam.orthographic = true;
        cam.orthographicSize = minSize;
    }

    /// <summary>Remet le zoom à celui du vaisseau à l'arrêt (après un retry).</summary>
    public void Snap()
    {
        if (cam == null) cam = GetComponent<Camera>();
        cam.orthographicSize = minSize;
    }

    private void LateUpdate()
    {
        if (target == null) return;

        // 0 = still, 1 = at speedForMaxZoom or faster
        float speedPercent = Mathf.Clamp01(target.linearVelocity.magnitude / speedForMaxZoom);

        // Apply the curve, then map to the size range
        float targetSize = Mathf.Lerp(minSize, maxSize, zoomCurve.Evaluate(speedPercent));

        // Use a different smoothing speed depending on zoom direction
        float speed = targetSize > cam.orthographicSize ? zoomOutSpeed : zoomInSpeed;
        float t = 1f - Mathf.Exp(-speed * Time.deltaTime);

        cam.orthographicSize = Mathf.Lerp(cam.orthographicSize, targetSize, t);
    }
}
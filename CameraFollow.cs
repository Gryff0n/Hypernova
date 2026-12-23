using UnityEngine;

public class CameraFollow : MonoBehaviour
{
    public enum LookAheadMode
    {
        Facing,   // look ahead in the direction the ship is pointing
        Velocity, // look ahead in the direction the ship is drifting
        None      // plain follow, no look-ahead
    }

    public enum SpriteFacing { Up, Right, Down, Left }

    [Header("Target")]
    [SerializeField] private Transform target;

    [Header("Look Ahead")]
    [SerializeField] private LookAheadMode lookAheadMode = LookAheadMode.Facing;
    [SerializeField] private float lookAheadDistance = 3f;   // how far in front of the ship the camera aims
    [SerializeField] private SpriteFacing spriteFacing = SpriteFacing.Up; // which way your sprite points (Facing mode)
    [SerializeField] private float velocityMultiplier = 0.3f; // Velocity mode: look-ahead per unit of speed

    [Header("Extra Offset")]
    [SerializeField] private Vector2 offset = Vector2.zero;  // fixed offset added on top (world space)
    [SerializeField] private float cameraZ = -10f;

    [Header("Smoothing")]
    [SerializeField] private float followSpeed = 4f;         // higher = snappier, lower = lazier

    private Rigidbody2D targetRb;

    // Position "propre" de la camera, sans le d�calage du shake.
    // C'est elle qui est liss�e : on ne lit jamais transform.position pour ne pas r�injecter le shake dans le suivi.
    private Vector3 basePosition;

    private void Start()
    {
        basePosition = transform.position;

        if (target != null)
        {
            targetRb = target.GetComponent<Rigidbody2D>();
            // Start centered on the target so the camera doesn't swoop in at launch
            basePosition = GetDesiredPosition();
            transform.position = basePosition;
        }
    }

    /// <summary>Recale imm�diatement la cam�ra sur la cible (apr�s un retry, sans glissement).</summary>
    public void SnapToTarget()
    {
        if (target == null) return;

        basePosition = GetDesiredPosition();
        transform.position = basePosition + CameraShake.Offset;
    }

    private void LateUpdate()
    {
        if (target == null) return;

        // Frame-rate independent lerp
        float t = 1f - Mathf.Exp(-followSpeed * Time.deltaTime);
        basePosition = Vector3.Lerp(basePosition, GetDesiredPosition(), t);

        // Position suivie + d�calage du camera shake
        transform.position = basePosition + CameraShake.Offset;
    }

    private Vector3 GetDesiredPosition()
    {
        Vector2 pos = (Vector2)target.position + offset + GetLookAhead();
        return new Vector3(pos.x, pos.y, cameraZ);
    }

    private Vector2 GetLookAhead()
    {
        switch (lookAheadMode)
        {
            case LookAheadMode.Facing:
                return GetFacingDirection() * lookAheadDistance;

            case LookAheadMode.Velocity:
                if (targetRb == null) return Vector2.zero;
                return Vector2.ClampMagnitude(targetRb.linearVelocity * velocityMultiplier, lookAheadDistance);

            default:
                return Vector2.zero;
        }
    }

    private Vector2 GetFacingDirection()
    {
        switch (spriteFacing)
        {
            case SpriteFacing.Right: return target.right;
            case SpriteFacing.Down: return -target.up;
            case SpriteFacing.Left: return -target.right;
            default: return target.up;
        }
    }
}
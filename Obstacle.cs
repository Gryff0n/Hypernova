using UnityEngine;

public class Obstacle : MonoBehaviour
{
    private Rigidbody2D rb;
    [Header("Rotation Speed Parameters")]
    [SerializeField] private float rotationSpeedMax = 100f;
    [SerializeField] private float rotationSpeedMin = 100f;
    private float rotationSpeed;
    private Vector3 initialPosition;
    private Quaternion initialRotation;

    private void Awake()
    {
        initialPosition = transform.position;
        initialRotation = transform.rotation;
    }

    /// <summary>Réactive l'obstacle (s'il a été détruit par une rocket) et le remet à sa place de départ.</summary>
    public void ResetState()
    {
        gameObject.SetActive(true);
        transform.SetPositionAndRotation(initialPosition, initialRotation);

        if (rb == null) rb = GetComponent<Rigidbody2D>();
        if (rb == null) return;

        rb.position = initialPosition;
        rb.rotation = initialRotation.eulerAngles.z;
        rb.linearVelocity = Vector2.zero;
        rb.angularVelocity = 0f;
    }

    private void Start()
    {
        rb = GetComponent<Rigidbody2D>();
        rotationSpeed = Random.Range(rotationSpeedMin, rotationSpeedMax);
    }

    void FixedUpdate()
    {
        // Apply constant torque to rotate continuously
        rb.AddTorque(rotationSpeed * Time.fixedDeltaTime);
    }
}
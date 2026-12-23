using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
public class Rocket : MonoBehaviour
{
    // D�calage du point d'impact vers l'int�rieur du mur, pour tomber dans la bonne tuile
    private const float ImpactInset = 0.1f;

    [Header("Speed")]
    [Tooltip("Acc�l�ration constante appliqu�e vers l'avant (unit�s par seconde�)")]
    [SerializeField] private float acceleration = 15f;

    [Header("Security")]
    [Tooltip("Lifetime before the rocket explodes on its own (default = 0/never)")]
    [SerializeField] private float lifeTime = 5f;

    [Header("Trail")]
    [SerializeField] private ParticleSystem reactorParticles;
    [SerializeField] private float maxEmissionRate = 5f;
    private ParticleSystem.EmissionModule reactorEmitter;

    [Header("Explosion")]
    [Tooltip("Rayon de l'explosion (unit�s monde) : toutes les tuiles destructibles dans ce rayon sont d�truites")]
    [SerializeField] private float explosionRadius = 1.5f;
    [Tooltip("Layers pris en compte pour d�tecter les tilemaps destructibles")]
    [SerializeField] private LayerMask destructibleLayers = ~0;
    [Tooltip("Prefab de VFX instanci� � l'explosion (optionnel)")]
    [SerializeField] private GameObject explosionVfxPrefab;
    [Tooltip("Son jou� � l'explosion (optionnel)")]
    [SerializeField] private AudioClip explosionSfx;
    [SerializeField, Range(0f, 1f)] private float explosionSfxVolume = 1f;

    [Header("Player damage")]
    [Tooltip("D�g�ts (points de durabilit�) inflig�s au vaisseau s'il est dans le rayon (0 = aucun)")]
    [SerializeField] private int playerDamage = 1;
    [Tooltip("Rayon (unit�s monde) dans lequel le vaisseau subit des d�g�ts")]
    [SerializeField] private float playerDamageRadius = 1.5f;
    [Tooltip("Layers pris en compte pour d�tecter le vaisseau")]
    [SerializeField] private LayerMask playerLayers = ~0;

    [Header("Obstacles")]
    [SerializeField] private GameObject obstaclesDestroyParticles;

    private Rigidbody2D rb;
    private bool hasExploded;
    private Vector2 direction;
    private float startSpeed; // vitesse du vaisseau au moment du tir

    // �vite d'appeler plusieurs fois le m�me tilemap dans une explosion
    private readonly HashSet<DestructibleTilemap> hitTilemaps = new HashSet<DestructibleTilemap>();

    // �vite de d�truire plusieurs fois le m�me obstacle (plusieurs colliders) dans une explosion
    private readonly HashSet<Obstacle> hitObstacles = new HashSet<Obstacle>();

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        reactorEmitter = reactorParticles.emission;
    }

    /// <summary>
    /// � appeler juste apr�s l'Instantiate : la rocket d�marre � la vitesse (scalaire) du vaisseau,
    /// dans le sens o� elle est orient�e.
    /// </summary>
    public void Initialize(float shooterSpeed)
    {
        startSpeed = shooterSpeed;
    }

    private void Start()
    {
        // La rocket part dans le sens o� elle a �t� instanci�e (orientation du vaisseau au moment du tir)
        direction = transform.up;
        rb.linearVelocity = direction * startSpeed;

        reactorEmitter.rateOverDistance = maxEmissionRate;

        // Fin de vie : la rocket explose au lieu de simplement dispara�tre
        if (lifeTime > 0f)
            Invoke(nameof(ExplodeInPlace), lifeTime);
    }

    private void FixedUpdate()
    {
        if (hasExploded) return;

        // Acc�l�ration constante vers l'avant
        rb.linearVelocity += direction * acceleration * Time.fixedDeltaTime;
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        HandleHit(collision);
    }

    private void HandleHit(Collision2D collision)
    {
        Collider2D other = collision.collider;

        //on ignore le vaisseau
        if (other.GetComponent<Spaceship>()) return;

        if (hasExploded) return; // �vite de toucher deux fois dans la m�me frame

        // Le point de contact est sur le bord du mur : on le d�cale l�g�rement vers l'int�rieur
        Vector2 impactPoint = collision.GetContact(0).point + direction * ImpactInset;
        Explode(impactPoint);
    }

    // Utilis� pour la fin de vie (Invoke ne peut pas passer de param�tre)
    private void ExplodeInPlace()
    {
        // Le VFX est d�j� instanci� dans Explode()
        Explode(transform.position);
    }

    /// <summary>
    /// Point d'entr�e unique de l'explosion (impact ou fin de vie).
    /// </summary>
    private void Explode(Vector2 point)
    {
        if (hasExploded) return;
        hasExploded = true;

        DestroyTiles(point);
        DamagePlayer(point);
        Sfx.Play(Sfx.Sound.Explosion);

        // VFX
        if (explosionVfxPrefab != null)
            Instantiate(explosionVfxPrefab, point, Quaternion.identity);

        // SFX
        if (explosionSfx != null)
            Sfx.PlayClip(explosionSfx, explosionSfxVolume);

        // Camera shake
        CameraShake.MediumShake();

        Destroy(gameObject);
    }

    private void DestroyTiles(Vector2 point)
    {
        hitTilemaps.Clear();
        hitObstacles.Clear();

        // Rayon minimal pour que la d�tection fonctionne m�me avec un rayon d'explosion de 0
        float queryRadius = Mathf.Max(explosionRadius, 0.05f);
        Collider2D[] colliders = Physics2D.OverlapCircleAll(point, queryRadius, destructibleLayers);

        foreach (Collider2D col in colliders)
        {
            // Tilemaps destructibles
            DestructibleTilemap tilemap = col.GetComponentInParent<DestructibleTilemap>();
            if (tilemap != null && hitTilemaps.Add(tilemap))
                tilemap.DestroyInRadius(point, explosionRadius);

            // Obstacles : d�truits s'ils sont dans le rayon de l'explosion
            Obstacle obstacle = col.GetComponentInParent<Obstacle>();
            if (obstacle != null && hitObstacles.Add(obstacle))
            {
                Instantiate(obstaclesDestroyParticles, obstacle.transform.position, Quaternion.identity);
                // Désactivé et non détruit : LevelResetter le remet en place au retry
                obstacle.gameObject.SetActive(false);
            }
        }
    }

    // Blesse le vaisseau s'il se trouve dans le rayon de l'explosion
    private void DamagePlayer(Vector2 point)
    {
        if (playerDamage <= 0) return;

        Collider2D[] colliders = Physics2D.OverlapCircleAll(point, playerDamageRadius, playerLayers);

        foreach (Collider2D col in colliders)
        {
            Spaceship ship = col.GetComponentInParent<Spaceship>();
            if (ship == null) continue;

            ship.TakeDamage(playerDamage);
            break; // un seul coup m�me si le vaisseau a plusieurs colliders
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.5f, 0f, 0.8f);
        Gizmos.DrawWireSphere(transform.position, explosionRadius);
        Gizmos.color = new Color(1f, 0.1f, 0.1f, 0.8f);
        Gizmos.DrawWireSphere(transform.position, playerDamageRadius);
    }
}
using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

struct DamageThresholds
{
    public int durabilityThreshold;
    public Sprite spriteToSet;
}


[RequireComponent(typeof(Rigidbody2D))]
public class Spaceship : MonoBehaviour
{
    private enum BoostState { None, Boosting }
    [SerializeField] private InputActionReference moveReference;
    [SerializeField] private InputActionReference fireReference;
    [SerializeField] private InputActionReference boostReference;   // LT (manette) / clic droit (souris)

    [Header("Abilities")]
    [SerializeField] private bool canShoot = true;
    [SerializeField] private bool canBoost = true;

    [Header("Movement")]
    [SerializeField] private float thrust = 15f;        // acceleration strength
    [SerializeField] private float maxSpeed = 10f;      // hard speed cap (0 = no cap)
    [SerializeField] private float friction = 0.5f;     // 0 = never slows down, higher = stops faster
    [SerializeField] private float overspeedDeceleration = 60f; // vitesse perdue par seconde quand on depasse maxSpeed (apres un boost par ex.)

    [Header("Rotation")]
    [SerializeField] private float rotationSpeed = 360f; // degrees per second
    [SerializeField] private float angleOffset = -90f;

    [Header("Trail")]
    [SerializeField] private ParticleSystem reactorParticles;
    [SerializeField] private ParticleSystem reactorDashParticles;
    [SerializeField] private float maxEmissionRate = 5f;
    [SerializeField] private float maxParticleSpeed = 5f;
    private ParticleSystem.EmissionModule reactorEmitter;
    private ParticleSystem.EmissionModule reactorDashEmitter;
    private ParticleSystem.MainModule reactorMainModule;

    [Header("Weapon")]
    [SerializeField] private GameObject missilePrefab;
    [SerializeField] private GameObject shootParticlesPrefab;
    [SerializeField] private Transform firePoint;        // enfant du vaisseau, place devant le nez (optionnel)
    [SerializeField] private float fireCooldown = 0.4f;  // delai minimum entre deux tirs
    [SerializeField] private float recoilForce = 3f;     // recul applique au vaisseau a chaque tir (0 = aucun)
    [SerializeField] private float rocketStartSpeed = 10f; // equals player current speed + this float.

    [Header("Boost")]
    [Tooltip("Duree du boost en secondes (le boost demarre instantanement a l'appui)")]
    [SerializeField] private float boostDuration = 0.8f;
    [Tooltip("Acceleration maximale (unites/s2). Multipliee par la valeur de la courbe.")]
    [SerializeField] private float boostAcceleration = 100f;
    [Tooltip("X = progression du boost (0 -> 1), Y = multiplicateur d'acceleration. Y > 0 : accelere dans la direction du nez. Y < 0 : freine (jamais de marche arriere).")]
    [SerializeField]
    private AnimationCurve boostCurve = new AnimationCurve(
        new Keyframe(0f, 1f),
        new Keyframe(0.2f, 0.8f),
        new Keyframe(0.5f, 0.1f),
        new Keyframe(0.75f, -0.4f),
        new Keyframe(1f, -0.5f));
    [Tooltip("Vitesse max pendant le boost (0 = pas de limite)")]
    [SerializeField] private float boostMaxSpeed = 40f;
    [Tooltip("Delai minimum entre la fin d'un boost et le suivant")]
    [SerializeField] private float boostCooldown = 1f;
    [Tooltip("Si coche, le vaisseau peut encore tourner pendant l'acceleration. Sinon la direction est figee au declenchement.")]
    [SerializeField] private bool steerDuringBoost = false;

    [Header("Boost - Effects")]
    [SerializeField] private float boostShakeMagnitude = 0.8f;
    [SerializeField] private float boostShakeDuration = 0.35f;
    [Tooltip("0 = aleatoire a chaque frame (tres nerveux), > 0 = plus fluide")]
    [SerializeField] private float boostShakeFrequency = 0f;

    [Header("Health & Damage")]
    [SerializeField] private int durability;
    [SerializeField] private int speedLimit;
    [SerializeField] private DamageThresholds[] thresholds;
    [SerializeField] private GameObject takeDamageParticlesPrefabs;
    [SerializeField] private GameObject deathParticlesPrefab;
    [SerializeField] private float deathWaitDuration = 2f;
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private float damageFreezeDuration = 0.08f;

    [Header("DeathMessage")]
    [SerializeField] private GameObject deathMessage;

    [Tooltip("Vitesse à laquelle le volume du moteur rattrape sa cible (plus haut = plus réactif)")]
    [SerializeField] private float engineVolumeSmoothing = 15f;
    private float engineVolume;


    private Rigidbody2D rb;
    private Vector2 moveInput;
    private float nextFireTime;
    private bool controlsEnabled = true;
    private bool isInvulnerable;
    private bool isDead;

    // État de départ, mémorisé pour ResetState() (retry sans recharger la scène)
    private int initialDurability;
    private bool initialCanShoot;
    private bool initialCanBoost;
    private Sprite initialSprite;

    // Boost
    private BoostState boostState = BoostState.None;
    private float boostTimer;
    private float nextBoostTime;
    private Vector2 boostDirection;

    [Header("Sounds")]
    private SfxLoop engineLoop;

    public void SetInvulnerable(bool value) => isInvulnerable = value;

    public void SetControlsEnabled(bool enabled) => controlsEnabled = enabled;

    public void SetCanShoot(bool value) => canShoot = value;
    public void SetCanBoost(bool value) => canBoost = value;
    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        rb.gravityScale = 0f;

        initialDurability = durability;
        initialCanShoot = canShoot;
        initialCanBoost = canBoost;
        if (TryGetComponent(out SpriteRenderer ownRenderer)) initialSprite = ownRenderer.sprite;

        reactorEmitter = reactorParticles.emission;
        reactorMainModule = reactorParticles.main;
        reactorDashEmitter = reactorDashParticles.emission;

        reactorEmitter.enabled = false;
    }

    private void OnEnable()
    {
        moveReference.action.Enable();
        fireReference.action.Enable();
        if (boostReference != null) boostReference.action.Enable();
    }

    private void OnDisable()
    {
        moveReference.action.Disable();
        fireReference.action.Disable();
        if (boostReference != null) boostReference.action.Disable();
        boostState = BoostState.None;
    }

    private void Update()
    {
        moveInput = controlsEnabled
        ? Vector2.ClampMagnitude(moveReference.action.ReadValue<Vector2>(), 1f)
        : Vector2.zero;

        // Reacteur : seul un des deux systemes emet, les particules deja emises continuent de vivre
        bool boosting = boostState == BoostState.Boosting;

        reactorEmitter.enabled = !boosting;
        reactorDashEmitter.enabled = boosting;

        if (!boosting)
        {
            reactorEmitter.rateOverDistance = moveInput.sqrMagnitude * maxEmissionRate;
            reactorMainModule.startSpeed = moveInput.sqrMagnitude * maxParticleSpeed;
        }

        // Un tir par appui. Pour du tir en continu en maintenant la touche,
        // remplace WasPressedThisFrame() par IsPressed() : le cooldown limite déjà la cadence.
        if (canShoot && controlsEnabled && fireReference.action.WasPressedThisFrame() && Time.time >= nextFireTime)
        {
            Fire();
            nextFireTime = Time.time + fireCooldown;
        }

        // Boost
        if (canBoost && controlsEnabled && boostReference != null
            && boostState == BoostState.None
            && Time.time >= nextBoostTime
            && boostReference.action.WasPressedThisFrame())
        {
            StartBoost();
        }

        // Audio management :

        float targetEngine = PauseMenu.IsPaused ? 0f : moveInput.magnitude;

        // Lerp rapide vers la cible. unscaledDeltaTime : continue de fonctionner en pause
        // (le moteur s'éteint alors en fondu au lieu de rester bloqué).
        engineVolume = Mathf.Lerp(engineVolume, targetEngine,
            1f - Mathf.Exp(-engineVolumeSmoothing * Time.unscaledDeltaTime));

        if (engineVolume > 0.01f)
        {
            if (engineLoop == null) engineLoop = Sfx.PlayLoop(Sfx.Sound.Engine, transform, engineVolume);
            else engineLoop.Volume = engineVolume;
        }
        else if (engineLoop != null)
        {
            engineLoop.Stop();   // volume retombé à zéro : la boucle disparaît
            engineLoop = null;
            engineVolume = 0f;
        }
    }

    private void FixedUpdate()
    {
        // Les controles coupes (fin de course...) ou le boost desactive annulent un boost en cours
        if (boostState != BoostState.None && (!controlsEnabled || !canBoost))
            boostState = BoostState.None;

        // Friction (read every physics step so you can tweak it live in the Inspector)
        // Pendant le boost, la vitesse est entierement pilotee par le boost : pas de friction.
        rb.linearDamping = boostState == BoostState.Boosting ? 0f : friction;

        switch (boostState)
        {
            case BoostState.Boosting:
                UpdateBoostAcceleration();
                break;

            default:
                // Thrust
                rb.AddForce(moveInput * thrust, ForceMode2D.Force);

                // Optional speed cap (la vitesse en trop, apres un boost, redescend progressivement)
                if (maxSpeed > 0f)
                {
                    float speed = rb.linearVelocity.magnitude;
                    if (speed > maxSpeed)
                    {
                        float newSpeed = Mathf.MoveTowards(speed, maxSpeed, overspeedDeceleration * Time.fixedDeltaTime);
                        rb.linearVelocity *= newSpeed / speed;
                    }
                }
                break;
        }

        // Rotate toward the direction you're thrusting
        bool canRotate = boostState != BoostState.Boosting || steerDuringBoost;
        if (canRotate && moveInput.sqrMagnitude > 0.01f)
        {
            float targetAngle = Mathf.Atan2(moveInput.y, moveInput.x) * Mathf.Rad2Deg + angleOffset;
            float newAngle = Mathf.MoveTowardsAngle(rb.rotation, targetAngle, rotationSpeed * Time.fixedDeltaTime);
            rb.MoveRotation(newAngle);
        }
    }

    // ------------------------------------------------------------------
    // Boost
    // ------------------------------------------------------------------

    // Declenchement instantane du boost, sur la frame de l'appui :
    // inertie remise a zero, direction figee sur le nez du vaisseau, gros screenshake.
    private void StartBoost()
    {
        boostState = BoostState.Boosting;
        boostTimer = 0f;
        boostDirection = transform.up;

        rb.linearVelocity = Vector2.zero;

        CameraShake.Shake(boostShakeMagnitude, boostShakeDuration, boostShakeFrequency, true);
        Sfx.Play(Sfx.Sound.Boost);
        GetComponent<Animator>().SetTrigger("Boost");
    }

    // Acceleration pilotee par la courbe
    private void UpdateBoostAcceleration()
    {
        float duration = Mathf.Max(0.01f, boostDuration);
        boostTimer += Time.fixedDeltaTime;
        float t = boostTimer / duration;

        if (t >= 1f)
        {
            boostState = BoostState.None;
            nextBoostTime = Time.time + boostCooldown;
            return;
        }

        float accel = boostAcceleration * boostCurve.Evaluate(t);
        Vector2 velocity = rb.linearVelocity;

        if (accel >= 0f)
        {
            Vector2 direction = steerDuringBoost ? (Vector2)transform.up : boostDirection;
            velocity += direction * accel * Time.fixedDeltaTime;
        }
        else
        {
            // Valeur negative : on freine, sans jamais repartir en marche arriere
            velocity = Vector2.MoveTowards(velocity, Vector2.zero, -accel * Time.fixedDeltaTime);
        }

        if (boostMaxSpeed > 0f)
            velocity = Vector2.ClampMagnitude(velocity, boostMaxSpeed);

        rb.linearVelocity = velocity;
    }

    private void Fire()
    {
        if (missilePrefab == null) return;

        Instantiate(shootParticlesPrefab, firePoint.position, transform.rotation);
        Sfx.Play(Sfx.Sound.Shoot);

        Transform origin = firePoint != null ? firePoint : transform;

        // La rocket est tiree dans le sens ou fait face le vaisseau
        GameObject rocketObject = Instantiate(missilePrefab, origin.position, origin.rotation);

        // Elle démarre à la vitesse actuelle du vaisseau (sa norme, pas sa direction)
        if (rocketObject.TryGetComponent(out Rocket rocket))
            rocket.Initialize(rb.linearVelocity.magnitude + rocketStartSpeed);

        // Recul : impulsion a l'oppose de la direction de tir
        rb.AddForce(-transform.up * recoilForce, ForceMode2D.Impulse);

        CameraShake.SmallShake();
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (isInvulnerable) return;

        // Les collisions ne font des degats qu'au-dela de la vitesse limite
        if (collision.relativeVelocity.magnitude > speedLimit)
        {
            Debug.Log("COLLISION ! speed : " + collision.relativeVelocity.magnitude);

            // Un choc pendant le boost fait double degats
            TakeDamage(boostState == BoostState.Boosting ? 2 : 1);
        }
    }

    /// <summary>
    /// Inflige des degats au vaisseau (collision, explosion...). Respecte l'invulnerabilite.
    /// </summary>
    public void TakeDamage(int amount = 1)
    {
        if (isInvulnerable || isDead || amount <= 0) return;

        HitStop.Freeze(damageFreezeDuration);

        durability = Mathf.Max(0, durability - amount);
        if (durability == 1)
        {
            CameraShake.MediumShake();
        }

        Instantiate(takeDamageParticlesPrefabs, transform.position, Quaternion.identity);
        Animator animator = GetComponent<Animator>();
        animator.SetTrigger("TakeDamage");
        animator.SetBool("isDamaged", true);
        Debug.Log("DEGATS : -" + amount + " ,new durability : " + durability);

        // Sprite du palier atteint : le plus bas palier encore >= a la durabilite actuelle
        // (fonctionne aussi quand plusieurs points de vie sont perdus d'un coup)
        Sprite newSprite = null;
        if (thresholds != null)
        {
            int best = int.MaxValue;
            foreach (DamageThresholds t in thresholds)
            {
                if (t.durabilityThreshold >= durability && t.durabilityThreshold < best)
                {
                    best = t.durabilityThreshold;
                    newSprite = t.spriteToSet;
                }
            }
        }
        if (newSprite != null)
            GetComponent<SpriteRenderer>().sprite = newSprite;

        if (durability <= 0)
        {
            isDead = true;
            Sfx.Play(Sfx.Sound.Explosion);
            Sfx.Play(Sfx.Sound.Crash);
            StartCoroutine(Death_CR());
        }
        else
            Sfx.Play(Sfx.Sound.Damaged);
    }

    /// <summary>
    /// Remet le vaisseau dans son état de départ (retry sans recharger la scène).
    /// La position est gérée par RaceManager.RestartRace().
    /// </summary>
    public void ResetState()
    {
        isDead = false;
        durability = initialDurability;
        canShoot = initialCanShoot;
        canBoost = initialCanBoost;
        controlsEnabled = true;

        boostState = BoostState.None;
        boostTimer = 0f;
        nextBoostTime = 0f;
        nextFireTime = 0f;
        moveInput = Vector2.zero;

        // Le sprite est désactivé à la mort, et changé à chaque palier de dégâts
        if (spriteRenderer != null) spriteRenderer.gameObject.SetActive(true);
        if (initialSprite != null && TryGetComponent(out SpriteRenderer ownRenderer)) ownRenderer.sprite = initialSprite;
        if (deathMessage != null) deathMessage.SetActive(false);

        if (TryGetComponent(out Animator animator))
        {
            animator.Rebind();
            animator.Update(0f);
        }

        if (engineLoop != null) { engineLoop.Stop(0.1f); engineLoop = null; }
        engineVolume = 0f;

        // Pas de traînée qui reste à l'ancienne position
        if (reactorParticles != null) reactorParticles.Clear();
        if (reactorDashParticles != null) reactorDashParticles.Clear();
        foreach (TrailRenderer trail in GetComponentsInChildren<TrailRenderer>(true)) trail.Clear();

        rb.linearVelocity = Vector2.zero;
        rb.angularVelocity = 0f;
    }

    private IEnumerator Death_CR()
    {
        Instantiate(deathParticlesPrefab, transform.position, Quaternion.identity);
        SetControlsEnabled(false);
        SetCanShoot(false);
        SetCanBoost(false);
        spriteRenderer.gameObject.SetActive(false);
        if (engineLoop != null) { engineLoop.Stop(0.1f); engineLoop = null; }
        engineVolume = 0f;
        CameraShake.BigShake();
        rb.linearVelocity = Vector3.zero;
        deathMessage.SetActive(true);
        yield return null;
    }
}
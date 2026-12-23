using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public class RaceManager : MonoBehaviour
{
    public enum Medal { Gold, Silver, Bronze, None }

    [Header("Player")]
    [SerializeField] private Spaceship player;
    [SerializeField] private Transform startingPoint;

    [Header("Track")]
    [Tooltip("Colliders des checkpoints (en Is Trigger). Chacun doit �tre travers� avant la ligne d'arriv�e.")]
    [SerializeField] private List<Collider2D> checkpoints = new List<Collider2D>();
    [Tooltip("Collider de la ligne d'arriv�e (en Is Trigger). Ne compte qu'une fois tous les checkpoints travers�s.")]
    [SerializeField] private Collider2D finishLine;
    [Tooltip("true = les checkpoints doivent �tre travers�s dans l'ordre de la liste")]
    [SerializeField] private bool requireCheckpointOrder = false;

    [Header("Medal Times (secondes depuis le d�part)")]
    [Tooltip("Temps total � ne pas d�passer pour la m�daille d'or")]
    [SerializeField] private float goldTime = 60f;
    [Tooltip("Temps total � ne pas d�passer pour la m�daille d'argent")]
    [SerializeField] private float silverTime = 80f;
    [Tooltip("Temps total � ne pas d�passer pour la m�daille de bronze")]
    [SerializeField] private float bronzeTime = 100f;

    public float GoldTime => goldTime;
    public float SilverTime => silverTime;
    public float BronzeTime => bronzeTime;

    public event System.Action<float> RaceFinished;

    /// <summary>True une fois la ligne d'arrivée franchie, jusqu'au prochain StartRace().</summary>
    public bool HasFinished { get; private set; }

    [Header("Medal Visuals")]
    [SerializeField] private Image medalImage;
    [SerializeField] private Sprite goldSprite;
    [SerializeField] private Sprite silverSprite;
    [SerializeField] private Sprite bronzeSprite;
    [Tooltip("M�daille vide, affich�e quand plus aucune m�daille n'est possible")]
    [SerializeField] private Sprite emptySprite;

    [Header("Timer Colors (couleur de la m�daille encore possible)")]
    [SerializeField] private Color goldColor = new Color(1f, 0.84f, 0f, 1f);
    [SerializeField] private Color silverColor = new Color(0.78f, 0.78f, 0.82f, 1f);
    [SerializeField] private Color bronzeColor = new Color(0.8f, 0.5f, 0.2f, 1f);
    [SerializeField] private Color noMedalColor = Color.white;

    [Header("Feedback")]
    [Tooltip("Couleur de la ligne d'arriv�e une fois franchie (jaune dor�)")]
    [SerializeField] private Color finishColor = new Color(1f, 0.84f, 0f, 1f);
    [Tooltip("Hausse du pitch du son de checkpoint � chaque checkpoint travers� (en demi-tons)")]
    [SerializeField] private float checkpointPitchStep = 1f;
    [Tooltip("Hausse maximale du pitch (12 = une octave)")]
    [SerializeField] private float checkpointPitchMax = 12f;
    private int checkpointsHit;

    [Header("Finish")]
    [Tooltip("D�c�l�ration du vaisseau apr�s l'arriv�e (unit�s par seconde�). Plus c'est haut, plus il s'arr�te vite.")]
    [SerializeField] private float brakeDeceleration = 20f;
    [Tooltip("Demi-tons ajout�s au pitch du dernier checkpoint pour le son d'arriv�e " +
         "(0 = m�me pitch, = Checkpoint Pitch Step : continue la mont�e comme un checkpoint de plus)")]
    [SerializeField] private float finishPitchBonus = 1f;

    [Header("UI")]
    [SerializeField] private TMP_Text timerText;

    [Header("Timer")]
    [Tooltip("Vitesse � partir de laquelle le vaisseau est consid�r� comme ayant commenc� � bouger")]
    [SerializeField] private float moveStartSpeed = 0.1f;

    private bool timerStarted;

    private Rigidbody2D playerBody;
    private Collider2D[] playerColliders;

    private SpriteRenderer[] checkpointRenderers;
    private Color[] originalColors;
    private bool[] crossed;
    private int crossedCount;

    private SpriteRenderer finishRenderer;
    private Color finishOriginalColor;

    private float elapsedTime;
    private bool isRunning;
    private bool isBraking;

    private Medal displayedMedal;
    private bool medalVisualsInitialized;

    /// <summary>Meilleure m�daille du niveau AVANT la course qui vient de se terminer.</summary>
    public Medal PreviousBestMedal { get; private set; } = Medal.None;

    public float ElapsedTime => elapsedTime;
    public bool IsRunning => isRunning;

    /// <summary>M�daille obtenue � l'arriv�e (None tant que la course n'est pas termin�e ou si aucune m�daille).</summary>
    public Medal FinalMedal { get; private set; } = Medal.None;

    // Garde des temps coh�rents : or <= argent <= bronze
    private void OnValidate()
    {
        goldTime = Mathf.Max(0f, goldTime);
        silverTime = Mathf.Max(goldTime, silverTime);
        bronzeTime = Mathf.Max(silverTime, bronzeTime);
    }

    private void Awake()
    {
        playerBody = player.GetComponent<Rigidbody2D>();
        playerColliders = player.GetComponentsInChildren<Collider2D>();

        // On m�morise le rendu de chaque checkpoint pour pouvoir le colorer, puis le restaurer au red�marrage
        checkpointRenderers = new SpriteRenderer[checkpoints.Count];
        originalColors = new Color[checkpoints.Count];

        for (int i = 0; i < checkpoints.Count; i++)
        {
            if (checkpoints[i] == null) continue;

            checkpointRenderers[i] = checkpoints[i].GetComponentInChildren<SpriteRenderer>();
            if (checkpointRenderers[i] != null)
                originalColors[i] = checkpointRenderers[i].color;
        }

        if (finishLine != null)
        {
            finishRenderer = finishLine.GetComponentInChildren<SpriteRenderer>();
            if (finishRenderer != null)
                finishOriginalColor = finishRenderer.color;
        }

        // Fait dans Awake pour que le joueur soit d�j� plac� quand les autres scripts
        // (CameraFollow notamment) lisent sa position dans leur Start.
        StartRace();
    }

    /// <summary>
    /// Place le joueur au point de d�part, remet les checkpoints � z�ro et lance le chrono.
    /// Peut aussi servir � recommencer la course.
    /// </summary>
    public void StartRace()
    {
        PlacePlayerAtStart();
        

        crossed = new bool[checkpoints.Count];
        crossedCount = 0;
        checkpointsHit = 0;

        for (int i = 0; i < checkpoints.Count; i++)
        {
            // Une entr�e vide dans la liste est ignor�e plut�t que de bloquer la course
            if (checkpoints[i] == null)
            {
                crossed[i] = true;
                crossedCount++;
                continue;
            }

            if (checkpointRenderers[i] != null)
                checkpointRenderers[i].color = originalColors[i];
        }

        if (finishRenderer != null)
            finishRenderer.color = finishOriginalColor;

        // Reprise du contr�le du vaisseau (au cas d'un red�marrage apr�s une arriv�e)
        isBraking = false;
        player.SetControlsEnabled(true);
        player.SetInvulnerable(false);

        elapsedTime = 0f;
        FinalMedal = Medal.None;
        HasFinished = false;
        isRunning = true;

        timerStarted = false;
        medalVisualsInitialized = false; // force la mise � jour de la m�daille et de la couleur
        UpdateTimerDisplay();
    }

    /// <summary>
    /// Recommence la course sans recharger la sc�ne : comme StartRace(), mais remet aussi
    /// les animations des checkpoints et de la ligne d'arriv�e � z�ro.
    /// </summary>
    public void RestartRace()
    {
        for (int i = 0; i < checkpointRenderers.Length; i++)
            ResetAnimator(checkpointRenderers[i]);
        ResetAnimator(finishRenderer);

        StartRace();
    }

    private static void ResetAnimator(SpriteRenderer sr)
    {
        if (sr != null && sr.TryGetComponent(out Animator animator))
        {
            animator.Rebind();
            animator.Update(0f);
        }
    }

    private void PlacePlayerAtStart()
    {
        Vector3 position = startingPoint.position;
        float angle = startingPoint.eulerAngles.z;

        player.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, 0f, angle));

        playerBody.position = position;
        playerBody.rotation = angle;
        playerBody.linearVelocity = Vector2.zero;
        playerBody.angularVelocity = 0f;

        Physics2D.SyncTransforms();
    }

    private void Update()
    {
        if (!isRunning || !timerStarted) return;

        elapsedTime += Time.deltaTime;
        UpdateTimerDisplay();
    }

    // Les contacts sont v�rifi�s � chaque pas de physique pour ne rater aucun passage
    private void FixedUpdate()
    {
        // Apr�s l'arriv�e, le freinage reste actif jusqu'au red�marrage :
        // le vaisseau reste immobile m�me s'il est pouss� par autre chose.
        if (isBraking)
            BrakePlayer();

        if (!isRunning) return;

        if (!timerStarted && playerBody.linearVelocity.sqrMagnitude > moveStartSpeed * moveStartSpeed)
            timerStarted = true;

        CheckCheckpoints();
        CheckFinishLine();
    }

    private void CheckCheckpoints()
    {
        int nextIndex = requireCheckpointOrder ? FirstUncrossedIndex() : -1;

        for (int i = 0; i < checkpoints.Count; i++)
        {
            if (crossed[i]) continue;
            if (requireCheckpointOrder && i != nextIndex) continue;
            if (!IsPlayerTouching(checkpoints[i])) continue;

            crossed[i] = true;
            crossedCount++;
            float semitones = Mathf.Min(checkpointsHit * checkpointPitchStep, checkpointPitchMax);
            Sfx.Play(Sfx.Sound.Checkpoint, 1f, Sfx.SemitonesToPitch(semitones));
            checkpointsHit++;

            if (checkpointRenderers[i] != null)
                checkpointRenderers[i].GetComponent<Animator>().SetTrigger("Taken");
        }
    }

    private void CheckFinishLine()
    {
        if (finishLine == null) return;
        if (crossedCount < checkpoints.Count) return; // il reste des checkpoints � traverser

        if (IsPlayerTouching(finishLine))
            FinishRace();
    }

    private void FinishRace()
    {
        isRunning = false;
        HasFinished = true;
        // Pitch du dernier checkpoint pris (0 si aucun), plus le bonus d'arriv�e
        float lastCheckpointSemitones = checkpointsHit > 0
            ? Mathf.Min((checkpointsHit - 1) * checkpointPitchStep, checkpointPitchMax)
            : 0f;
        Sfx.Play(Sfx.Sound.FinishLine, 1f, Sfx.SemitonesToPitch(lastCheckpointSemitones + finishPitchBonus));

        // Le timer reste fig� sur sa derni�re valeur ; la m�daille affich�e est celle obtenue
        FinalMedal = GetCurrentMedal();
        PreviousBestMedal = PlayerData.Instance.GetBestMedal(PlayerData.CurrentLevelId);
        PlayerData.Instance.SubmitResult(PlayerData.CurrentLevelId, elapsedTime, FinalMedal);
        UpdateTimerDisplay();

        if (finishRenderer != null)
            finishRenderer.GetComponent<Animator>().SetTrigger("Taken");

        // Le joueur perd le contr�le et le vaisseau ralentit jusqu'� l'arr�t
        player.SetControlsEnabled(false);
        player.SetInvulnerable(true);
        isBraking = true;
        RaceFinished?.Invoke(elapsedTime);
    }

    private void BrakePlayer()
    {
        // D�c�l�ration constante vers z�ro : arr�t garanti, quelle que soit la vitesse d'arriv�e.
        // (On agit directement sur la vitesse car Spaceship r��crit le linearDamping � chaque pas de physique.)
        playerBody.linearVelocity = Vector2.MoveTowards(
            playerBody.linearVelocity, Vector2.zero, brakeDeceleration * Time.fixedDeltaTime);
    }

    private int FirstUncrossedIndex()
    {
        for (int i = 0; i < crossed.Length; i++)
        {
            if (!crossed[i]) return i;
        }
        return -1;
    }

    private bool IsPlayerTouching(Collider2D target)
    {
        foreach (Collider2D playerCollider in playerColliders)
        {
            if (target.IsTouching(playerCollider))
                return true;
        }
        return false;
    }

    /// <summary>M�daille encore atteignable � l'instant actuel de la course.</summary>
    private Medal GetCurrentMedal()
    {
        if (elapsedTime < goldTime) return Medal.Gold;
        if (elapsedTime < silverTime) return Medal.Silver;
        if (elapsedTime < bronzeTime) return Medal.Bronze;
        return Medal.None;
    }

    private void UpdateTimerDisplay()
    {
        Medal medal = GetCurrentMedal();

        // Sprite et couleur ne sont mis � jour que lorsque la m�daille change
        if (!medalVisualsInitialized || medal != displayedMedal)
        {
            ApplyMedalVisuals(medal);
            displayedMedal = medal;
            medalVisualsInitialized = true;
        }

        if (timerText == null) return;

        timerText.text = FormatTime(elapsedTime);
    }

    private void ApplyMedalVisuals(Medal medal)
    {
        Sprite sprite;
        Color color;

        switch (medal)
        {
            case Medal.Gold:
                sprite = goldSprite;
                color = goldColor;
                break;
            case Medal.Silver:
                sprite = silverSprite;
                color = silverColor;
                break;
            case Medal.Bronze:
                sprite = bronzeSprite;
                color = bronzeColor;
                break;
            default:
                sprite = emptySprite;
                color = noMedalColor;
                break;
        }

        if (medalImage != null)
        {
            medalImage.sprite = sprite;
            medalImage.enabled = sprite != null; // �vite d'afficher un carr� blanc si le sprite n'est pas renseign�
        }

        if (timerText != null)
            timerText.color = color;
    }

    /// <summary>Format mm:ss.ff, les minutes ne s'affichent qu'� partir d'une minute (ss.ff en dessous).</summary>
    public static string FormatTime(float seconds)
    {
        // Centi�mes de seconde, tronqu�s (jamais arrondis vers le haut)
        int totalCentiseconds = Mathf.Max(0, (int)(seconds * 100f));

        int minutes = totalCentiseconds / 6000;
        int wholeSeconds = (totalCentiseconds / 100) % 60;
        int centiseconds = totalCentiseconds % 100;

        if (minutes > 0)
            return $"{minutes:00}:{wholeSeconds:00}.{centiseconds:00}";

        return $"{wholeSeconds:00}.{centiseconds:00}s";
    }
}
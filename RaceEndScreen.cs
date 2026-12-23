using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Écran de fin de course. À mettre sur un objet TOUJOURS ACTIF (par exemple l'objet RaceManager) :
/// si le script était sur Canvas_RaceEnd, il serait désactivé avec lui et ne pourrait pas lancer sa séquence.
///
/// Aucune référence à renseigner : tout est retrouvé automatiquement par nom dans Canvas_RaceEnd
/// (voir les constantes ci-dessous). Les champs de l'inspecteur ne servent qu'à forcer une référence
/// si tu as renommé un objet.
///
/// La séquence se lance toute seule à l'arrivée (abonnement à RaceManager.RaceFinished).
/// </summary>
public class RaceEndScreen : MonoBehaviour
{
    // Noms utilisés pour retrouver les objets de la hiérarchie
    private const string CanvasName = "Canvas_RaceEnd";
    private const string PanelName = "Panel_bg";
    private const string TimeTitleName = "Time_Title";
    private const string TimeName = "Time";
    private const string PersonalBestName = "PB_Time";
    private const string ButtonsName = "Buttons";                  // objet parent de Next Level / Retry / Menu
    private const string LockedImageName = "Medal_Image_Locked";   // identique dans chaque médaille
    // Pour chaque médaille, le préfixe est "Bronze", "Silver" ou "Gold" :
    // <préfixe>_Parent, <préfixe>_Image_Unlocked, <préfixe>_Time

    [System.Serializable]
    public class MedalSlot
    {
        [Tooltip("Ex : Bronze_Parent")]
        public GameObject parent;
        [Tooltip("Ex : Bronze_Time. Reçoit le temps à battre pour la médaille.")]
        public TMP_Text timeText;
        [Tooltip("Ex : Medal_Image_Locked (visible tant que la médaille n'est pas gagnée)")]
        public GameObject lockedImage;
        [Tooltip("Ex : Bronze_Image_Unlocked (affichée quand le temps est battu)")]
        public GameObject unlockedImage;
        [Tooltip("Optionnel. Prefab UI (avec RectTransform) joué sur cette médaille quand elle se débloque. Vide = utilise le prefab par défaut.")]
        public GameObject unlockVfxPrefab;
    }

    [Header("Références (optionnel : retrouvées automatiquement par nom)")]
    [SerializeField] private RaceManager raceManager;
    [SerializeField] private GameObject canvasObject;
    [SerializeField] private GameObject panelObject;
    [SerializeField] private GameObject timeTitle;
    [SerializeField] private TMP_Text timeText;
    [Tooltip("Optionnel. Affiche le meilleur temps du niveau, lu dans PlayerData.")]
    [SerializeField] private TMP_Text personalBestText;
    [SerializeField] private MedalSlot bronze = new MedalSlot();
    [SerializeField] private MedalSlot silver = new MedalSlot();
    [SerializeField] private MedalSlot gold = new MedalSlot();
    [Tooltip("Parent des boutons (Next Level, Retry, Menu). Cachés au départ, rendus cliquables à la fin de la séquence.")]
    [SerializeField] private GameObject buttonsObject;
    [Tooltip("Bouton sélectionné par défaut à la fin de la séquence (navigation manette/clavier). " +
             "Retrouvé automatiquement : premier bouton dont le nom contient \"next\".")]
    [SerializeField] private Selectable firstSelected;

    [Header("Texte")]
    [SerializeField] private string personalBestPrefix = "PERSONAL BEST : ";

    [Header("Couleur du temps du joueur (selon la médaille déverrouillée)")]
    [SerializeField] private Color bronzeColor = new Color(0.8f, 0.5f, 0.2f, 1f);
    [SerializeField] private Color silverColor = new Color(0.78f, 0.78f, 0.82f, 1f);
    [SerializeField] private Color goldColor = new Color(1f, 0.84f, 0f, 1f);

    [Header("Sequence Timing (secondes, indépendant du Time.timeScale)")]
    [Tooltip("Délai entre l'arrivée et l'apparition de l'écran de fin")]
    [SerializeField] private float panelDelay = 1.5f;
    [Tooltip("Délai entre chaque étape d'apparition")]
    [SerializeField] private float revealDelay = 0.5f;
    [Tooltip("Délai entre le déverrouillage de deux médailles")]
    [SerializeField] private float unlockDelay = 0.6f;
    [Tooltip("Hausse du pitch du son de médaille pour chaque médaille débloquée à la suite (en demi-tons)")]
    [SerializeField] private float medalPitchStep = 2f;

    private Coroutine sequence;
    private CanvasGroup buttonsGroup;
    private Color timeOriginalColor = Color.white; // couleur du texte du temps telle que réglée dans la scène

    private void Awake()
    {
        AutoFillReferences();

        if (timeText != null)
            timeOriginalColor = timeText.color;

        // Les boutons sont masqués via un CanvasGroup (et non SetActive) pour ne pas déplacer les éléments du Layout Group
        if (buttonsObject != null)
        {
            buttonsGroup = buttonsObject.GetComponent<CanvasGroup>();
            if (buttonsGroup == null)
                buttonsGroup = buttonsObject.AddComponent<CanvasGroup>();
        }

        // L'écran de fin reste caché jusqu'à l'arrivée
        SetActive(canvasObject, false);
    }

    private void OnEnable()
    {
        if (raceManager != null)
            raceManager.RaceFinished += Show;
    }

    private void OnDisable()
    {
        if (raceManager != null)
            raceManager.RaceFinished -= Show;
    }

    // ------------------------------------------------------------------
    // Références automatiques
    // ------------------------------------------------------------------

    /// <summary>Remplit uniquement les références encore vides.</summary>
    private void AutoFillReferences()
    {
        if (raceManager == null)
        {
            raceManager = GetComponent<RaceManager>();
            if (raceManager == null)
                raceManager = FindFirstObjectByType<RaceManager>();
        }

        if (canvasObject == null)
        {
            // Includes inactive : le canvas peut être désactivé dans la scène
            foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (canvas.name == CanvasName)
                {
                    canvasObject = canvas.gameObject;
                    break;
                }
            }
        }

        if (canvasObject == null)
        {
            Debug.LogError($"RaceEndScreen : impossible de trouver \"{CanvasName}\". Renseigne le champ Canvas Object.", this);
            return;
        }

        Transform root = canvasObject.transform;

        if (panelObject == null) panelObject = FindObject(root, PanelName);
        if (timeTitle == null) timeTitle = FindObject(root, TimeTitleName);
        if (timeText == null) timeText = FindComponent<TMP_Text>(root, TimeName);
        if (personalBestText == null) personalBestText = FindComponent<TMP_Text>(root, PersonalBestName);

        FillMedal(bronze, root, "Bronze");
        FillMedal(silver, root, "Silver");
        FillMedal(gold, root, "Gold");

        if (buttonsObject == null)
            buttonsObject = FindObject(root, ButtonsName);

        if (firstSelected == null)
            firstSelected = FindNextLevelButton(root);
    }

    private static void FillMedal(MedalSlot slot, Transform root, string prefix)
    {
        if (slot.parent == null)
            slot.parent = FindObject(root, prefix + "_Parent");

        if (slot.parent == null) return;

        // Recherche limitée à la médaille : "Medal_Image_Locked" existe une fois par médaille
        Transform medalRoot = slot.parent.transform;

        if (slot.lockedImage == null) slot.lockedImage = FindObject(medalRoot, LockedImageName);
        if (slot.unlockedImage == null) slot.unlockedImage = FindObject(medalRoot, prefix + "_Image_Unlocked");
        if (slot.timeText == null) slot.timeText = FindComponent<TMP_Text>(medalRoot, prefix + "_Time");
    }

    private static Selectable FindNextLevelButton(Transform root)
    {
        foreach (Button button in root.GetComponentsInChildren<Button>(true))
        {
            if (button.name.IndexOf("next", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return button;
        }

        Debug.LogWarning("RaceEndScreen : aucun bouton dont le nom contient \"next\". Renseigne le champ First Selected.");
        return null;
    }

    private static GameObject FindObject(Transform root, string objectName)
    {
        // true = inclut les objets inactifs
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == objectName)
                return t.gameObject;
        }

        Debug.LogWarning($"RaceEndScreen : objet \"{objectName}\" introuvable sous \"{root.name}\".");
        return null;
    }

    private static T FindComponent<T>(Transform root, string objectName) where T : Component
    {
        GameObject found = FindObject(root, objectName);
        return found != null ? found.GetComponent<T>() : null;
    }

    // ------------------------------------------------------------------
    // Affichage
    // ------------------------------------------------------------------

    /// <summary>Affiche l'écran de fin et lance la séquence. Appelé automatiquement par RaceManager.</summary>
    public void Show(float finishTime)
    {
        if (sequence != null)
            StopCoroutine(sequence);

        sequence = StartCoroutine(ShowRoutine(finishTime));
    }

    private IEnumerator ShowRoutine(float finishTime)
    {
        // Laisse le joueur voir son vaisseau freiner avant l'apparition de l'écran
        if (panelDelay > 0f)
            yield return new WaitForSecondsRealtime(panelDelay);

        PrepareScreen();

        SetActive(canvasObject, true);
        SetActive(panelObject, true);

        yield return RevealSequence(finishTime);
    }

    /// <summary>Cache l'écran (à appeler en cas de redémarrage de la course sans recharger la scène).</summary>
    public void Hide()
    {
        if (sequence != null)
        {
            StopCoroutine(sequence);
            sequence = null;
        }

        SetActive(canvasObject, false);
    }

    /// <summary>Met tout dans l'état de départ : éléments cachés, médailles verrouillées, temps de médailles renseignés.</summary>
    private void PrepareScreen()
    {
        Debug.Log($"[RaceEnd] scène = {PlayerData.CurrentLevelId} | PreviousBestMedal = {raceManager.PreviousBestMedal} | alreadyUnlocked = {PreviouslyUnlockedCount()}");
        SetActive(timeTitle, false);
        if (timeText != null)
        {
            timeText.gameObject.SetActive(false);
            timeText.color = timeOriginalColor; // repart de la couleur d'origine à chaque affichage
        }
        if (personalBestText != null) personalBestText.gameObject.SetActive(false);

        SetButtonsVisible(false);

        // Les médailles déjà obtenues sur ce niveau (avant cette course) sont affichées débloquées d'emblée
        int alreadyUnlocked = PreviouslyUnlockedCount();

        PrepareMedal(bronze, raceManager.BronzeTime, alreadyUnlocked > 0);
        PrepareMedal(silver, raceManager.SilverTime, alreadyUnlocked > 1);
        PrepareMedal(gold, raceManager.GoldTime, alreadyUnlocked > 2);
    }

    /// <summary>Nombre de médailles déjà débloquées avant cette course, en partant du bronze (0 à 3).</summary>
    private int PreviouslyUnlockedCount()
    {
        switch (raceManager.PreviousBestMedal)
        {
            case RaceManager.Medal.Bronze: return 1;
            case RaceManager.Medal.Silver: return 2;
            case RaceManager.Medal.Gold: return 3;
            default: return 0;
        }
    }

    private void PrepareMedal(MedalSlot slot, float medalTime, bool unlocked)
    {
        SetActive(slot.parent, false);
        SetActive(slot.lockedImage, !unlocked);
        SetActive(slot.unlockedImage, unlocked);

        if (slot.timeText != null)
            slot.timeText.text = RaceManager.FormatTime(medalTime);
    }

    private IEnumerator RevealSequence(float finishTime)
    {
        // 1. Temps du joueur (et meilleur temps)
        yield return new WaitForSecondsRealtime(revealDelay);

        SetActive(timeTitle, true);
        if (timeText != null)
        {
            timeText.text = RaceManager.FormatTime(finishTime);
            timeText.gameObject.SetActive(true);
        }

        if (personalBestText != null)
        {
            // Meilleur temps stocké dans PlayerData (le résultat y est déjà enregistré par RaceManager)
            float best = finishTime;
            if (PlayerData.Instance.TryGetBestTime(PlayerData.CurrentLevelId, out float storedBest))
                best = Mathf.Min(storedBest, finishTime);
            personalBestText.text = personalBestPrefix + RaceManager.FormatTime(best);
            personalBestText.gameObject.SetActive(true);
        }

        // 2. Temps des médailles + médailles verrouillées, toutes en même temps
        // (activer les parents un par un ferait bouger le Layout Group à chaque apparition)
        yield return new WaitForSecondsRealtime(revealDelay);

        MedalSlot[] slots = { bronze, silver, gold };
        float[] medalTimes = { raceManager.BronzeTime, raceManager.SilverTime, raceManager.GoldTime };
        Color[] medalColors = { bronzeColor, silverColor, goldColor };

        foreach (MedalSlot slot in slots)
            SetActive(slot.parent, true);

        // 3. Déverrouillage, en partant du bronze, des médailles dont le temps a été battu
        yield return new WaitForSecondsRealtime(revealDelay);

        int alreadyUnlocked = PreviouslyUnlockedCount();

        int newMedalsInARow = 0;

        for (int i = 0; i < slots.Length; i++)
        {
            // Même règle que RaceManager : il faut être strictement sous le temps de la médaille.
            // Les temps étant or <= argent <= bronze, plus aucune médaille suivante ne peut être gagnée.
            if (finishTime >= medalTimes[i]) break;

            // Une médaille déjà obtenue lors d'une course précédente est déjà affichée débloquée :
            // pas d'animation ni de délai, mais le temps prend quand même sa couleur.
            bool newlyUnlocked = i >= alreadyUnlocked;

            if (newlyUnlocked)
            {
                SetActive(slots[i].lockedImage, false);
                SetActive(slots[i].unlockedImage, true);
                Sfx.Play(Sfx.Sound.Medals, 1f, Sfx.SemitonesToPitch(newMedalsInARow * medalPitchStep));
                newMedalsInARow++;
            }

            // Le temps prend la couleur de la médaille déverrouillée
            if (timeText != null)
                timeText.color = medalColors[i];

            if (newlyUnlocked)
                yield return new WaitForSecondsRealtime(unlockDelay);
        }

        // 4. Les boutons apparaissent une fois la séquence terminée, puis on sélectionne le premier
        SetButtonsVisible(true);
        SelectFirstButton();

        sequence = null;
    }

    /// <summary>Affiche ou masque les boutons. Masqués = invisibles, non cliquables et non sélectionnables.</summary>
    private void SetButtonsVisible(bool visible)
    {
        if (buttonsGroup == null) return;

        buttonsGroup.alpha = visible ? 1f : 0f;
        buttonsGroup.interactable = visible;
        buttonsGroup.blocksRaycasts = visible;
    }

    /// <summary>Sélectionne le bouton par défaut pour la navigation manette/clavier.</summary>
    private void SelectFirstButton()
    {
        if (firstSelected == null || EventSystem.current == null) return;

        // On passe par null pour forcer la sélection même si le bouton était déjà sélectionné
        EventSystem.current.SetSelectedGameObject(null);
        EventSystem.current.SetSelectedGameObject(firstSelected.gameObject);
    }

    private static void SetActive(GameObject target, bool value)
    {
        if (target != null)
            target.SetActive(value);
    }
}
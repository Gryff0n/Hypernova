using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Écran de sélection des niveaux. À mettre sur LevelsSelection_Canvas (ou tout objet actif de la scène).
///
/// - Niveaux = scènes des Build Settings dont le chemin contient "/Levels/", dans l'ordre des Build Settings.
/// - Boutons = boutons sous "Level_BG", dans l'ordre de la hiérarchie (le 1er bouton = le 1er niveau).
/// - Seul le niveau 0 est débloqué au départ ; terminer un niveau débloque le suivant.
/// - Couleur du bouton : grisé (verrouillé), jaune (débloqué), blanc (réussi sans médaille),
///   couleur de la médaille (réussi avec médaille).
/// </summary>
public class LevelsSelectionMenu : MonoBehaviour
{
    private const string ButtonsRootName = "Level_BG";

    [Header("Levels")]
    [Tooltip("Les niveaux sont les scènes des Build Settings dont le chemin contient ce texte")]
    [SerializeField] private string levelsFolder = "/Levels/";

    [Header("Buttons (optionnel : retrouvés automatiquement sous \"Level_BG\")")]
    [SerializeField] private Transform buttonsRoot;

    [Header("Colors")]
    [SerializeField] private Color lockedColor = new Color(0.35f, 0.35f, 0.35f, 1f);
    [SerializeField] private Color unlockedColor = new Color(1f, 0.93f, 0f, 1f);
    [Tooltip("Niveau réussi sans médaille")]
    [SerializeField] private Color completedColor = Color.white;
    [SerializeField] private Color bronzeColor = new Color(0.8f, 0.5f, 0.2f, 1f);
    [SerializeField] private Color silverColor = new Color(0.78f, 0.78f, 0.82f, 1f);
    [SerializeField] private Color goldColor = new Color(1f, 0.84f, 0f, 1f);

    // Un niveau par scène trouvée, dans l'ordre des Build Settings
    private readonly List<int> levelBuildIndices = new List<int>();
    private readonly List<string> levelIds = new List<string>();

    private void Start()
    {
        FindLevelScenes();

        List<Button> buttons = FindButtons();
        if (buttons.Count == 0) return;

        if (buttons.Count != levelIds.Count)
        {
            Debug.LogWarning($"LevelsSelectionMenu : {buttons.Count} boutons pour {levelIds.Count} niveaux " +
                             "dans les Build Settings. Les boutons sans niveau restent verrouillés.");
        }

        Button highestUnlocked = null;

        for (int i = 0; i < buttons.Count; i++)
        {
            Button button = buttons[i];
            bool hasScene = i < levelIds.Count;
            bool unlocked = hasScene && IsUnlocked(i);

            // Un bouton verrouillé n'est ni cliquable ni sélectionnable à la manette
            button.interactable = unlocked;
            SetButtonColor(button, hasScene ? GetColor(levelIds[i], unlocked) : lockedColor);

            if (!hasScene) continue;

            int buildIndex = levelBuildIndices[i];
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() => SceneLoader.Load(buildIndex));

            if (unlocked)
                highestUnlocked = button;
        }

        // Pour la manette on sélectionne le niveau le plus avancé débloqué
        if (highestUnlocked != null && EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(null);
            EventSystem.current.SetSelectedGameObject(highestUnlocked.gameObject);
        }
    }


    private void FindLevelScenes()
    {
        levelBuildIndices.Clear();
        levelIds.Clear();

        int sceneCount = SceneManager.sceneCountInBuildSettings;
        for (int i = 0; i < sceneCount; i++)
        {
            string path = SceneUtility.GetScenePathByBuildIndex(i);
            if (!path.Contains(levelsFolder)) continue;

            levelBuildIndices.Add(i);
            levelIds.Add(Path.GetFileNameWithoutExtension(path));
        }

        if (levelIds.Count == 0)
        {
            Debug.LogWarning($"LevelsSelectionMenu : aucune scène contenant \"{levelsFolder}\" dans les Build Settings.");
        }
    }

    /// <summary>Le niveau 0 est toujours débloqué ; les autres le sont quand le précédent a été terminé.</summary>
    private bool IsUnlocked(int levelIndex)
    {
        if (levelIndex == 0) return true;
        return IsCompleted(levelIds[levelIndex - 1]);
    }

    /// <summary>Un niveau est terminé s'il a été fini au moins une fois, même sans médaille.</summary>
    private static bool IsCompleted(string levelId)
    {
        return PlayerData.Instance.TryGetBestTime(levelId, out _);
    }

    private List<Button> FindButtons()
    {
        if (buttonsRoot == null)
            buttonsRoot = FindDeep(transform, ButtonsRootName);

        if (buttonsRoot == null)
        {
            Debug.LogError($"LevelsSelectionMenu : \"{ButtonsRootName}\" introuvable. " +
                           "Mets le script sur LevelsSelection_Canvas ou renseigne Buttons Root.", this);
            return new List<Button>();
        }

        // Ordre de la hiérarchie : le premier bouton est le niveau 0
        return new List<Button>(buttonsRoot.GetComponentsInChildren<Button>(true));
    }

    private Color GetColor(string levelId, bool unlocked)
    {
        if (!unlocked) return lockedColor;
        if (!IsCompleted(levelId)) return unlockedColor;

        switch (PlayerData.Instance.GetBestMedal(levelId))
        {
            case RaceManager.Medal.Gold: return goldColor;
            case RaceManager.Medal.Silver: return silverColor;
            case RaceManager.Medal.Bronze: return bronzeColor;
            default: return completedColor; // réussi sans médaille
        }
    }

    private static void SetButtonColor(Button button, Color color)
    {
        // On colore le fond du bouton (target graphic), pas l'icône du numéro à l'intérieur
        Graphic graphic = button.targetGraphic != null ? button.targetGraphic : button.GetComponent<Graphic>();
        if (graphic != null)
            graphic.color = color;
    }

    private static Transform FindDeep(Transform root, string objectName)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == objectName)
                return t;
        }
        return null;
    }
}
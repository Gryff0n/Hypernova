using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// Point d'entrée unique pour changer de scène + retry rapide d'un niveau.
///
/// - Quand le joueur est dans un niveau (= une scène qui contient un RaceManager),
///   la scène est préchargée en arrière-plan juste après son démarrage.
/// - R (clavier) ou Y (manette) recharge alors le niveau instantanément en activant la scène préchargée.
/// - Créé automatiquement au lancement du jeu : rien à placer dans les scènes.
///
/// IMPORTANT : tous les changements de scène doivent passer par SceneLoader.Load / SceneLoader.Reload
/// (et non SceneManager.LoadScene), car une scène préchargée en attente bloque les autres chargements.
/// </summary>
public static class SceneLoader
{
    private static SceneLoaderRunner runner;
    private static AsyncOperation preloadOp;
    private static string preloadedSceneName;
    private static Action afterActivation;
    private static bool transitioning;
    private static int lastHandledScene = -1;
    private static bool fading;
    private static float activationRequestedAt = -1f;
    private static ThreadPriority previousLoadingPriority = ThreadPriority.BelowNormal;

    /// <summary>true si la scène active est un niveau (contient un RaceManager).</summary>
    public static bool IsInLevel { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        runner = null;
        preloadOp = null;
        preloadedSceneName = null;
        afterActivation = null;
        transitioning = false;
        IsInLevel = false;
        lastHandledScene = -1;
        fading = false;
        activationRequestedAt = -1f;
    }

    // Par défaut (BelowNormal), Unity n'intègre qu'environ 4 ms de scène par frame : sur un gros niveau,
    // l'activation d'une scène préchargée peut donc durer plusieurs secondes pendant lesquelles
    // l'ancienne scène continue de s'afficher. On passe en High (~50 ms/frame) le temps de l'activation.
    private static void BeginActivation()
    {
        activationRequestedAt = Time.realtimeSinceStartup;
        previousLoadingPriority = Application.backgroundLoadingPriority;
        Application.backgroundLoadingPriority = ThreadPriority.High;
        Debug.Log($"[SceneLoader] Activation demandée (progress = {preloadOp.progress:0.00})");
    }

    private static void EndActivation()
    {
        if (activationRequestedAt < 0f) return;

        float ms = (Time.realtimeSinceStartup - activationRequestedAt) * 1000f;
        Debug.Log($"[SceneLoader] Scène activée en {ms:0} ms");
        activationRequestedAt = -1f;
        Application.backgroundLoadingPriority = previousLoadingPriority;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        GameObject holder = new GameObject("SceneLoader");
        runner = holder.AddComponent<SceneLoaderRunner>();
        UnityEngine.Object.DontDestroyOnLoad(holder);
        Debug.Log("[SceneLoader] Initialisé");

        SceneManager.sceneLoaded -= OnSceneLoaded; // évite les doublons si le Domain Reload est désactivé
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    // ------------------------------------------------------------------
    // API publique
    // ------------------------------------------------------------------

    public static void Load(int buildIndex) => RequestWithFade(() => SceneManager.LoadScene(buildIndex), false);

    public static void Load(string sceneName) => RequestWithFade(() => SceneManager.LoadScene(sceneName), false);

    /// <summary>Recharge la scène active. Instantané si elle a été préchargée.</summary>
    /// <summary>Recharge la scène active. Instantané par défaut (retry R / Y), avec fondu si fade = true.</summary>
    public static void Reload(bool fade = false)
    {
        // Niveau avec LevelResetter : retry sur place, aucune scène n'est rechargée
        if (LevelResetter.Instance != null)
        {
            LevelResetter.Instance.RequestReset();
            return;
        }

        string sceneName = SceneManager.GetActiveScene().name;
        Debug.Log($"[SceneLoader] Reload demandé (transitioning = {transitioning}, préchargée = {preloadOp != null})");
        bool preloaded = preloadOp != null && preloadedSceneName == sceneName;
        Action load = () => SceneManager.LoadScene(sceneName);

        if (fade)
        {
            RequestWithFade(load, preloaded);
        }
        else
        {
            if (fading) return; // un fondu est déjà en cours, on ignore
            Request(load, preloaded);
        }
    }

    // ------------------------------------------------------------------
    // Interne
    // ------------------------------------------------------------------

    // Fondu au noir, puis la logique existante (Request), puis fondu retour dans OnSceneLoaded
    private static void RequestWithFade(Action loadNow, bool usePreloaded)
    {
        if (transitioning || fading) return;

        // Pas de fader (ex : test d'une scène directement dans l'éditeur) : comportement d'origine
        if (SceneFader.Instance == null)
        {
            Request(loadNow, usePreloaded);
            return;
        }

        fading = true;
        SceneFader.Instance.FadeOut(() => Request(loadNow, usePreloaded));
    }

    private static void Request(Action loadNow, bool usePreloaded)
    {
        if (transitioning) return;

        // Rien en attente : chargement classique
        if (preloadOp == null)
        {
            loadNow();
            return;
        }

        transitioning = true;

        if (usePreloaded)
        {
            // Retry : on active simplement la scène déjà chargée
            BeginActivation();
            preloadOp.allowSceneActivation = true;
            return;
        }

        // Autre scène demandée : la scène préchargée en attente bloquerait le chargement.
        // On la laisse s'activer, puis on enchaîne sur la scène voulue (voir OnSceneLoaded).
        afterActivation = loadNow;
        BeginActivation();
        preloadOp.allowSceneActivation = true;
    }

    /// <summary>
    /// Filet de sécurité : l'événement sceneLoaded n'est pas toujours émis pour la scène sur laquelle
    /// on lance le Play. Appelé par SceneLoaderRunner.Start pour traiter cette première scène.
    /// </summary>
    public static void EnsureSceneHandled()
    {
        Scene active = SceneManager.GetActiveScene();
        if (active.handle != lastHandledScene)
            OnSceneLoaded(active, LoadSceneMode.Single);
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;
        lastHandledScene = scene.handle;

        EndActivation();
        preloadOp = null;
        preloadedSceneName = null;

        // On était en train de quitter le niveau : on enchaîne sur la scène demandée
        if (afterActivation != null)
        {
            Action next = afterActivation;
            afterActivation = null;
            runner.StartCoroutine(RunNextFrame(next));
            return;
        }

        transitioning = false;

        if (fading)
        {
            fading = false;
            if (SceneFader.Instance != null) SceneFader.Instance.FadeIn();
        }

        IsInLevel = UnityEngine.Object.FindFirstObjectByType<RaceManager>(FindObjectsInactive.Include) != null;
        Debug.Log($"[SceneLoader] Scène chargée : {scene.name} | IsInLevel = {IsInLevel}");

        if (!IsInLevel) return;

        // Le retry se fait sur place (LevelResetter) : on n'a plus besoin de précharger la scène,
        // et quitter le niveau n'a plus à activer d'abord une scène préchargée.
        if (LevelResetter.Instance == null)
            new GameObject("LevelResetter").AddComponent<LevelResetter>();

        // Filet de sécurité : sans LevelResetter, on garde l'ancien retry par rechargement préchargé
        if (LevelResetter.Instance == null)
            runner.StartCoroutine(PreloadNextFrame(scene.name));
    }

    private static IEnumerator RunNextFrame(Action action)
    {
        yield return null;
        action();
        transitioning = false;
    }

    // Petit délai pour ne pas ajouter le chargement en arrière-plan sur la frame de démarrage du niveau
    private static IEnumerator PreloadNextFrame(string sceneName)
    {
        yield return null;

        if (transitioning || preloadOp != null) yield break;
        if (SceneManager.GetActiveScene().name != sceneName) yield break;

        AsyncOperation op = SceneManager.LoadSceneAsync(sceneName);
        if (op == null) yield break; // scène absente des Build Settings

        op.allowSceneActivation = false;
        Debug.Log($"[SceneLoader] Préchargement lancé : {sceneName}");
        preloadOp = op;
        preloadedSceneName = sceneName;
    }
}
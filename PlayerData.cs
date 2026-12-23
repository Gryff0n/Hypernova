using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Données du joueur : meilleur temps et meilleure médaille de chaque niveau.
///
/// - Objet unique, jamais détruit au changement de scène (DontDestroyOnLoad).
/// - Créé automatiquement au lancement du jeu : il n'y a rien à placer dans les scènes.
/// - Sauvegardé dans un fichier JSON à chaque nouveau résultat, et rechargé au démarrage.
///
/// Utilisation :
///     PlayerData.Instance.SubmitResult(PlayerData.CurrentLevelId, time, medal);
///     PlayerData.Instance.TryGetBestTime(levelId, out float best);
///     PlayerData.Instance.GetBestMedal(levelId);
/// </summary>
public class PlayerData : MonoBehaviour
{
    private const string FileName = "playerdata.json";

    [Serializable]
    public class LevelRecord
    {
        public string levelId;
        public float bestTime;
        public RaceManager.Medal bestMedal;
    }

    // Wrapper nécessaire : JsonUtility ne sait pas sérialiser directement une liste à la racine
    [Serializable]
    private class SaveFile
    {
        public List<LevelRecord> levels = new List<LevelRecord>();
    }

    private static PlayerData instance;

    private readonly List<LevelRecord> records = new List<LevelRecord>();
    private readonly Dictionary<string, LevelRecord> recordsById = new Dictionary<string, LevelRecord>();

    private static string SavePath => Path.Combine(Application.persistentDataPath, FileName);

    /// <summary>Identifiant du niveau actuel (nom de la scène).</summary>
    public static string CurrentLevelId => SceneManager.GetActiveScene().name;

    public static PlayerData Instance
    {
        get
        {
            if (instance == null)
                CreateInstance();
            return instance;
        }
    }

    // Réinitialise la référence statique (utile quand le rechargement du domaine est désactivé dans l'éditeur)
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
    }

    // Création au lancement du jeu, avant la première scène
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        _ = Instance;
    }

    private static void CreateInstance()
    {
        GameObject holder = new GameObject("PlayerData");
        holder.AddComponent<PlayerData>(); // Awake renseigne "instance"
    }

    private void Awake()
    {
        // Sécurité si un doublon a été placé à la main dans une scène
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
        Load();
    }


    /// <summary>Retourne false si le niveau n'a encore jamais été terminé.</summary>
    public bool TryGetBestTime(string levelId, out float bestTime)
    {
        if (recordsById.TryGetValue(levelId, out LevelRecord record))
        {
            bestTime = record.bestTime;
            return true;
        }

        bestTime = 0f;
        return false;
    }

    /// <summary>Meilleure médaille obtenue sur ce niveau (Medal.None si aucune ou niveau jamais terminé).</summary>
    public RaceManager.Medal GetBestMedal(string levelId)
    {
        return recordsById.TryGetValue(levelId, out LevelRecord record)
            ? record.bestMedal
            : RaceManager.Medal.None;
    }

    /// <summary>
    /// Enregistre le résultat d'une course et sauvegarde.
    /// Retourne true s'il s'agit d'un nouveau meilleur temps (ou d'un premier temps).
    /// </summary>
    public bool SubmitResult(string levelId, float time, RaceManager.Medal medal)
    {
        bool isNewBestTime = false;

        if (!recordsById.TryGetValue(levelId, out LevelRecord record))
        {
            record = new LevelRecord { levelId = levelId, bestTime = time, bestMedal = medal };
            records.Add(record);
            recordsById[levelId] = record;
            isNewBestTime = true;
        }
        else
        {
            if (time < record.bestTime)
            {
                record.bestTime = time;
                isNewBestTime = true;
            }

            if (IsBetterMedal(medal, record.bestMedal))
                record.bestMedal = medal;
        }

        Save();
        return isNewBestTime;
    }

    public void ResetAll()
    {
        records.Clear();
        recordsById.Clear();
        Save();
    }

    // Repose sur l'ordre de l'enum RaceManager.Medal : Gold (0) < Silver < Bronze < None (la plus mauvaise)
    private static bool IsBetterMedal(RaceManager.Medal candidate, RaceManager.Medal current)
    {
        return (int)candidate < (int)current;
    }

    private void Save()
    {
        try
        {
            SaveFile file = new SaveFile { levels = records };
            File.WriteAllText(SavePath, JsonUtility.ToJson(file, true));
        }
        catch (Exception e)
        {
            Debug.LogWarning($"PlayerData : sauvegarde impossible ({e.Message})");
        }
    }

    private void Load()
    {
        records.Clear();
        recordsById.Clear();

        if (!File.Exists(SavePath)) return;

        try
        {
            SaveFile file = JsonUtility.FromJson<SaveFile>(File.ReadAllText(SavePath));
            if (file?.levels == null) return;

            foreach (LevelRecord record in file.levels)
            {
                if (record == null || string.IsNullOrEmpty(record.levelId)) continue;

                records.Add(record);
                recordsById[record.levelId] = record;
            }
        }
        catch (Exception e)
        {
            // Fichier corrompu : on repart de zéro plutôt que de bloquer le jeu
            Debug.LogWarning($"PlayerData : chargement impossible ({e.Message})");
            records.Clear();
            recordsById.Clear();
        }
    }
}
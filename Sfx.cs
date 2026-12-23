using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// Point d'entrée unique pour jouer un SFX. C'est un singleton (un GameObject), mais tout reste
/// accessible par des appels statiques, depuis n'importe quel script :
///
///     Sfx.Play(Sfx.Sound.UiClick);
///     SfxLoop loop = Sfx.PlayLoop(Sfx.Sound.ShipThruster, transform, 0f);
///     loop.Volume = moveInput.sqrMagnitude;
///     Sfx.Volume = slider.value;     // volume général des SFX, 0..1, sauvegardé
///
/// MISE EN PLACE
///  1. Crée un GameObject vide "Sfx" (à la racine de la scène), ajoute-lui ce composant.
///  2. Dans l'inspector, la liste contient une ligne par valeur de l'enum Sound :
///     glisse-y un ou plusieurs clips (un est choisi au hasard à chaque lecture).
///  3. Fais-en un prefab nommé "Sfx" dans un dossier Resources (Assets/Resources/Sfx.prefab) :
///     il est alors créé automatiquement au lancement, quelle que soit la scène démarrée.
///     (Sinon, laisse-le simplement dans la première scène.)
///
/// Pour ajouter un son : ajoute une valeur À LA FIN de l'enum, puis sélectionne l'objet Sfx :
/// la ligne correspondante apparaît toute seule dans la liste.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class Sfx : MonoBehaviour
{
    // Liste de tous les sons du jeu. Ajoute toujours à la FIN (les valeurs sont sérialisées par numéro).
    public enum Sound
    {
        None,
        Engine,
        Shoot,
        Boost,
        Damaged,
        Crash,
        Explosion,
        Checkpoint,
        FinishLine,
        Medals,
        UIClick,
        UIHover
    }

    [System.Serializable]
    public class Entry
    {
        public Sound sound;

        [Tooltip("Un clip au hasard est joué à chaque appel")]
        public AudioClip[] clips;

        [Range(0f, 2f)] public float volume = 1f;
    }

    private const string ResourcesPrefabName = "Sfx";
    private const string VolumeKey = "SfxVolume";

    public static Sfx Instance { get; private set; }

    [SerializeField] private Entry[] sounds;

    private readonly Dictionary<Sound, Entry> map = new Dictionary<Sound, Entry>();
    private readonly HashSet<Sound> warned = new HashSet<Sound>();
    private AudioSource source;

    private static float volume = -1f; // -1 = pas encore lu depuis PlayerPrefs

    private const string MixerParam = "SFXVolume";

    /// <summary>Volume général des SFX (0..1), sauvegardé. À relier au slider.</summary>
    public static float Volume
    {
        get
        {
            if (volume < 0f) volume = PlayerPrefs.GetFloat(VolumeKey, 1f);
            return volume;
        }
        set
        {
            volume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(VolumeKey, volume);
            ApplyToMixer();
        }
    }

    private static AudioMixer mixer;

    private static void ApplyToMixer()
    {
        if (mixer == null) return;
        mixer.SetFloat(MixerParam, Mathf.Log10(Mathf.Max(Volume, 0.0001f)) * 20f);
    }

    /// <summary>Joue un son une fois. pitch : 1 = normal, 2 = une octave plus haut.</summary>
    public static void Play(Sound sound, float volumeScale = 1f, float pitch = 1f)
    {
        if (Instance != null) Instance.PlayOneShot(sound, volumeScale, pitch);
        else WarnNoInstance();
    }

    /// <summary>Convertit des demi-tons en pitch (+12 = une octave plus haut).</summary>
    public static float SemitonesToPitch(float semitones) => Mathf.Pow(2f, semitones / 12f);

    /// <summary>Joue un clip précis via le groupe SFX (pour les clips assignés dans d'autres scripts).</summary>
    public static void PlayClip(AudioClip clip, float volumeScale = 1f)
    {
        if (clip == null) return;
        if (Instance != null) Instance.source.PlayOneShot(clip, volumeScale);
        else WarnNoInstance();
    }

    /// <summary>
    /// Joue un son en boucle. Si "follow" est renseigné, la boucle disparaît avec cet objet.
    /// Ne retourne jamais null.
    /// </summary>
    public static SfxLoop PlayLoop(Sound sound, Transform follow = null, float startVolume = 1f)
    {
        if (Instance != null) return Instance.StartLoop(sound, follow, startVolume);

        WarnNoInstance();
        return new SfxLoop(null, 1f);
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject); // l'objet doit être à la racine de la scène

        source = GetComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = false;

        // Branche automatiquement les SFX sur le groupe "SFX" du mixer
        mixer = Resources.Load<AudioMixer>("MainMixer");
        if (mixer != null)
        {
            AudioMixerGroup[] groups = mixer.FindMatchingGroups("Master/SFX");
            if (groups.Length > 0) source.outputAudioMixerGroup = groups[0];
            else Debug.LogWarning("Sfx : groupe 'SFX' introuvable dans MainMixer.", this);
        }
        else Debug.LogWarning("Sfx : 'MainMixer' introuvable dans un dossier Resources.", this);


        BuildMap();
    }

    private void Start()
    {
        ApplyToMixer();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void BuildMap()
    {
        map.Clear();
        if (sounds == null) return;

        foreach (Entry entry in sounds)
        {
            if (entry == null || entry.sound == Sound.None) continue;

            if (map.ContainsKey(entry.sound))
                Debug.LogWarning($"Sfx : '{entry.sound}' est présent plusieurs fois dans la liste (le premier est gardé).", this);
            else
                map.Add(entry.sound, entry);
        }
    }

    // Création automatique depuis Resources/Sfx.prefab, avant la première scène
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null) return;

        GameObject prefab = Resources.Load<GameObject>(ResourcesPrefabName);
        if (prefab != null) Instantiate(prefab); // son Awake renseigne Instance
    }

    // Réinitialise les statiques (utile quand le rechargement du domaine est désactivé dans l'éditeur)
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
        mixer = null;
        volume = -1f;
        warnedNoInstance = false;
    }

    private static bool warnedNoInstance;

    private static void WarnNoInstance()
    {
        if (warnedNoInstance) return;
        warnedNoInstance = true;
        Debug.LogWarning("Sfx : aucun objet Sfx dans la scène ni de prefab 'Sfx' dans un dossier Resources. Les sons sont ignorés.");
    }


    private void PlayOneShot(Sound sound, float volumeScale, float pitch)
    {
        if (!TryGetClip(sound, out Entry entry, out AudioClip clip)) return;

        float vol = entry.volume * volumeScale;

        if (Mathf.Approximately(pitch, 1f))
        {
            source.PlayOneShot(clip, vol);
            return;
        }

        // Le pitch est propre à chaque AudioSource : source temporaire pour ne pas
        // modifier les autres sons en cours.
        GameObject go = new GameObject("Sfx_" + sound);
        go.transform.SetParent(transform, false);

        AudioSource s = go.AddComponent<AudioSource>();
        s.outputAudioMixerGroup = source.outputAudioMixerGroup;   // même groupe SFX
        s.playOnAwake = false;
        s.clip = clip;
        s.volume = vol;
        s.pitch = pitch;
        s.Play();

        Destroy(go, clip.length / Mathf.Abs(pitch) + 0.1f);
    }

    private SfxLoop StartLoop(Sound sound, Transform follow, float startVolume)
    {
        if (!TryGetClip(sound, out Entry entry, out AudioClip clip))
            return new SfxLoop(null, 1f);

        GameObject go = new GameObject("SfxLoop " + sound);
        go.transform.SetParent(follow != null ? follow : transform, false);

        AudioSource loopSource = go.AddComponent<AudioSource>();
        loopSource.outputAudioMixerGroup = source.outputAudioMixerGroup; // même routage que le reste des SFX
        loopSource.clip = clip;
        loopSource.loop = true;
        loopSource.playOnAwake = false;

        SfxLoop loop = new SfxLoop(loopSource, entry.volume);
        loop.Volume = startVolume;
        loopSource.Play();
        return loop;
    }

    private bool TryGetClip(Sound sound, out Entry entry, out AudioClip clip)
    {
        clip = null;

        if (sound == Sound.None || !map.TryGetValue(sound, out entry))
        {
            entry = null;
            if (sound != Sound.None && warned.Add(sound))
                Debug.LogWarning($"Sfx : '{sound}' n'est pas dans la liste de l'objet Sfx (sélectionne-le pour la mettre à jour).", this);
            return false;
        }

        if (entry.clips == null || entry.clips.Length == 0)
        {
            if (warned.Add(sound))
                Debug.LogWarning($"Sfx : aucun clip assigné pour '{sound}'.", this);
            return false;
        }

        clip = entry.clips[Random.Range(0, entry.clips.Length)];
        return clip != null;
    }

#if UNITY_EDITOR
    // Garde la liste synchronisée avec l'enum : une ligne par valeur, ajoutée automatiquement
    private void OnValidate()
    {
        List<Entry> list = sounds != null ? new List<Entry>(sounds) : new List<Entry>();
        HashSet<Sound> existing = new HashSet<Sound>();
        foreach (Entry e in list)
            if (e != null) existing.Add(e.sound);

        bool changed = false;
        foreach (Sound s in System.Enum.GetValues(typeof(Sound)))
        {
            if (s == Sound.None || existing.Contains(s)) continue;
            list.Add(new Entry { sound = s });
            changed = true;
        }

        if (changed)
        {
            sounds = list.ToArray();
            UnityEditor.EditorUtility.SetDirty(this);
        }
    }
#endif
}

/// <summary>Poignée sur un son en boucle (voir Sfx.PlayLoop). Sans danger si le son est introuvable.</summary>
public sealed class SfxLoop
{
    private readonly AudioSource source;
    private readonly float baseVolume;

    internal SfxLoop(AudioSource source, float baseVolume)
    {
        this.source = source;
        this.baseVolume = baseVolume;
    }

    /// <summary>Volume de la boucle, 0..1 (multiplié par le volume du son et par Sfx.Volume).</summary>
    public float Volume
    {
        set
        {
            if (source != null) source.volume = baseVolume * Mathf.Clamp01(value);
        }
    }

    public void Stop(float fadeDuration = 0f)
    {
        if (source == null) return;

        if (fadeDuration <= 0f || Sfx.Instance == null)
        {
            Object.Destroy(source.gameObject);
            return;
        }

        Sfx.Instance.StartCoroutine(FadeAndDestroy(fadeDuration));
    }

    private IEnumerator FadeAndDestroy(float duration)
    {
        // Détaché du vaisseau pour finir son fondu même si celui-ci est désactivé
        source.transform.SetParent(Sfx.Instance.transform, false);

        float start = source.volume;
        float t = 0f;
        while (t < duration && source != null)
        {
            t += Time.unscaledDeltaTime;
            source.volume = Mathf.Lerp(start, 0f, t / duration);
            yield return null;
        }

        if (source != null) Object.Destroy(source.gameObject);
    }
}
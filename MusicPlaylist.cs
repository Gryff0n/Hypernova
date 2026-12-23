using UnityEngine;

/// <summary>
/// Enchaîne des morceaux à l'infini (A, B, A, B...) sans coupure.
/// À poser sur Music_AudioSource, à côté de DontDestroy.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class MusicPlaylist : MonoBehaviour
{
    [Tooltip("Morceaux joués dans l'ordre, en boucle")]
    [SerializeField] private AudioClip[] tracks;
    [Tooltip("Avance de programmation du morceau suivant (secondes avant la fin du courant)")]
    [SerializeField] private double scheduleAhead = 1.0;

    private static MusicPlaylist instance;

    private readonly AudioSource[] sources = new AudioSource[2];
    private int currentSource;
    private int nextTrack;
    private double nextStartTime;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => instance = null;

    private void Awake()
    {
        // Doublon (retour dans le menu, DontDestroy détruit la copie) : on ne fait rien
        if (instance != null && instance != this)
        {
            enabled = false;
            return;
        }
        instance = this;

        AudioSource a = GetComponent<AudioSource>();
        AudioSource b = gameObject.AddComponent<AudioSource>();

        // Le 2e AudioSource reprend les réglages du 1er (notamment le groupe Music du mixer)
        b.outputAudioMixerGroup = a.outputAudioMixerGroup;
        b.volume = a.volume;
        b.pitch = a.pitch;
        b.priority = a.priority;
        b.spatialBlend = a.spatialBlend;

        a.playOnAwake = b.playOnAwake = false;
        a.loop = b.loop = false;
        a.Stop();

        sources[0] = a;
        sources[1] = b;
    }

    private void Start()
    {
        if (tracks == null || tracks.Length == 0) return;

        nextStartTime = AudioSettings.dspTime + 0.1;
        ScheduleNext();
    }

    private void Update()
    {
        // Programme le morceau suivant un peu avant la fin du courant : enchaînement sans trou
        if (AudioSettings.dspTime > nextStartTime - scheduleAhead)
            ScheduleNext();
    }

    private void ScheduleNext()
    {
        AudioClip clip = tracks[nextTrack];
        if (clip == null) { nextTrack = (nextTrack + 1) % tracks.Length; return; }

        AudioSource s = sources[currentSource];
        s.clip = clip;
        s.PlayScheduled(nextStartTime);

        nextStartTime += (double)clip.samples / clip.frequency;
        nextTrack = (nextTrack + 1) % tracks.Length;
        currentSource = 1 - currentSource;
    }
}
using UnityEngine;
using UnityEngine.Audio;

public static class MusicVolume
{
    private const string PrefsKey = "MusicVolumePref";
    private const string MixerParam = "MusicVolume";

    private static AudioMixer mixer;
    private static float volume = -1f;

    public static float Value
    {
        get
        {
            if (volume < 0f) volume = PlayerPrefs.GetFloat(PrefsKey, 1f);
            return volume;
        }
        set
        {
            volume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(PrefsKey, volume);
            Apply();
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        mixer = null;
        volume = -1f;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Apply()
    {
        if (mixer == null) mixer = Resources.Load<AudioMixer>("MainMixer");
        if (mixer == null)
        {
            Debug.LogWarning("MusicVolume : 'MainMixer' introuvable dans un dossier Resources.");
            return;
        }

        mixer.SetFloat(MixerParam, Mathf.Log10(Mathf.Max(Value, 0.0001f)) * 20f);
    }
}
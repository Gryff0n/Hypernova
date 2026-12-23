using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.UI;

public class PauseVolumeSliders : MonoBehaviour
{
    [SerializeField] private Slider musicSlider;
    [SerializeField] private Slider sfxSlider;

    private AudioMixer mixer;

    private void OnEnable()
    {
        if (mixer == null) mixer = Resources.Load<AudioMixer>("MainMixer");

        // Position actuelle réelle des groupes du mixer
        musicSlider.SetValueWithoutNotify(ReadMixer("MusicVolume", MusicVolume.Value));
        sfxSlider.SetValueWithoutNotify(ReadMixer("SFXVolume", Sfx.Volume));

        musicSlider.onValueChanged.AddListener(OnMusicChanged);
        sfxSlider.onValueChanged.AddListener(OnSfxChanged);
    }

    private void OnDisable()
    {
        musicSlider.onValueChanged.RemoveListener(OnMusicChanged);
        sfxSlider.onValueChanged.RemoveListener(OnSfxChanged);
    }

    // Lit le volume du mixer (en dB) et le convertit en valeur 0..1 pour le slider
    private float ReadMixer(string param, float fallback)
    {
        if (mixer != null && mixer.GetFloat(param, out float db))
            return Mathf.Clamp01(Mathf.Pow(10f, db / 20f));
        return fallback;
    }

    private void OnMusicChanged(float v) => MusicVolume.Value = v;
    private void OnSfxChanged(float v) => Sfx.Volume = v;
}
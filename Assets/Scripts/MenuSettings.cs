using UnityEngine;
using UnityEngine.UI;

public class MenuSettings : MonoBehaviour
{
    [SerializeField] private Slider volumeSlider;
    [SerializeField] private Slider sensitivitySlider;

    private const string VolumeKey = "MasterVolume";
    private const string SensitivityKey = "MouseSensitivity";

    public static float MouseSensitivity =>
        PlayerPrefs.GetFloat(SensitivityKey, 1f);

    private void Awake()
    {
        float volume = PlayerPrefs.GetFloat(VolumeKey, volumeSlider.value);

        volumeSlider.SetValueWithoutNotify(volume);
        sensitivitySlider.SetValueWithoutNotify(MouseSensitivity);
        AudioListener.volume = volumeSlider.value / 100f;

        volumeSlider.onValueChanged.AddListener(ChangeVolume);
        sensitivitySlider.onValueChanged.AddListener(ChangeSensitivity);
    }

    private void ChangeVolume(float value)
    {
        AudioListener.volume = value / 100f;
        PlayerPrefs.SetFloat(VolumeKey, value);
    }

    private void ChangeSensitivity(float value)
    {
        PlayerPrefs.SetFloat(SensitivityKey, value);
    }

    public void SaveSettings()
    {
        PlayerPrefs.Save();
    }
}
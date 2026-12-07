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

    public static float MasterVolume => PlayerPrefs.GetFloat(VolumeKey, 50f);

    public static void SetMasterVolume(float value)
    {
        value = Mathf.Clamp(value, 0f, 100f);
        PlayerPrefs.SetFloat(VolumeKey, value);
        AudioListener.volume = value / 100f;
    }

    public static void SetMouseSensitivity(float value)
    {
        value = Mathf.Clamp(value, 0.25f, 3f);
        PlayerPrefs.SetFloat(SensitivityKey, value);
    }

    public static void Save()
    {
        PlayerPrefs.Save();
    }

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
        SetMasterVolume(value);
    }

    private void ChangeSensitivity(float value)
    {
        SetMouseSensitivity(value);
    }

    public void SaveSettings()
    {
        Save();
    }
}

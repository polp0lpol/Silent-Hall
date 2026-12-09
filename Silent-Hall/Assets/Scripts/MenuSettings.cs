using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class MenuSettings : MonoBehaviour
{
    [SerializeField] private Slider volumeSlider;
    [SerializeField] private Slider sensitivitySlider;
    [SerializeField] private TMP_Text volumeValue;
    [SerializeField] private TMP_Text sensitivityValue;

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
        ShowValues();

        volumeSlider.onValueChanged.AddListener(ChangeVolume);
        sensitivitySlider.onValueChanged.AddListener(ChangeSensitivity);
    }

    private void ChangeVolume(float value)
    {
        SetMasterVolume(value);
        ShowValues();
    }

    private void ChangeSensitivity(float value)
    {
        SetMouseSensitivity(value);
        ShowValues();
    }

    private void ShowValues()
    {
        if (volumeValue != null)
            volumeValue.text = Mathf.RoundToInt(volumeSlider.value).ToString();
        if (sensitivityValue != null)
            sensitivityValue.text = sensitivitySlider.value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
    }

    public void SaveSettings()
    {
        Save();
    }
}

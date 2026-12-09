using UnityEngine;

namespace SilentHall.Gameplay
{
    /// <summary>
    /// Caps the frame rate at <see cref="MaxFps"/> from the first scene on, so the GPU does not draw frames the player
    /// cannot see: without a cap the main menu ran at over 2000 FPS and the game followed any high-refresh monitor.
    /// On a display up to 144 Hz the cap is vSync (no tearing; a 60 Hz screen gets 60 FPS), on a faster one it is
    /// Application.targetFrameRate with vSync off.
    /// </summary>
    public static class FrameRateCap
    {
        public const int MaxFps = 144;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Apply()
        {
            double hz = Screen.currentResolution.refreshRateRatio.value;
            if (hz > 0 && hz <= MaxFps + 0.5)
            {
                QualitySettings.vSyncCount = 1;
                Application.targetFrameRate = -1;
            }
            else
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = MaxFps;
            }
        }
    }
}

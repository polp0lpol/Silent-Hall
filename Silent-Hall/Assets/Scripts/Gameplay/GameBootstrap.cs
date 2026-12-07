using UnityEngine;

namespace SilentHall.Gameplay
{
    /// <summary>
    /// Scene entry point: applies the menu's audio volume (also when the scene is started directly),
    /// locks the cursor and places the player at the spawn point on the forest path.
    /// </summary>
    public class GameBootstrap : MonoBehaviour
    {
        public FirstPersonController player;
        public Transform spawnPoint;

        void Awake()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            AudioListener.volume = Mathf.Clamp01(PlayerPrefs.GetFloat("MasterVolume", 50f) / 100f);
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        void Start()
        {
            if (player != null && spawnPoint != null)
                player.Teleport(spawnPoint.position, spawnPoint.eulerAngles.y);
        }
    }
}

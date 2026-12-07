using UnityEngine;

namespace SilentHall.Gameplay
{
    public enum SurfaceKind { Earth, Gravel, Wood, Carpet, Stone }

    /// <summary>Marks a collider with the surface used for footstep sounds.</summary>
    public class SurfaceTag : MonoBehaviour
    {
        public SurfaceKind kind = SurfaceKind.Wood;
    }
}

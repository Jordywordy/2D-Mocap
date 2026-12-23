using UnityEngine;

namespace Mocap2D
{
    /// <summary>A movement in the project: the mocap as it came in, and the settings that make it fit. The mocap itself is never changed.</summary>
    public class Movement : ScriptableObject
    {
        public Recording recording = new Recording();
        public MotionSettings settings = new MotionSettings();
    }
}

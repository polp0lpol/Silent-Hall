using SilentHall.Gameplay;
using UnityEditor;

namespace SilentHall.EditorTools
{
    [CustomEditor(typeof(Evidence))]
    sealed class EvidenceInspector : Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            if (EditorApplication.isPlaying)
            {
                using (new EditorGUI.DisabledScope(true))
                    EditorGUILayout.Toggle("Discovered", ((Evidence)target).IsDiscovered);
            }
        }
    }
}

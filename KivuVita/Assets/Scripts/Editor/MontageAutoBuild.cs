using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace KivuVita.EditorTools
{
    /// <summary>Pressing Play in Sake without the opening montage sets builds them first (no need to run menu 10).</summary>
    [InitializeOnLoad]
    public static class MontageAutoBuild
    {
        static MontageAutoBuild()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.ExitingEditMode) return;
                if (GameObject.Find("Player_Lwano") == null) return;
                Debug.Log("[NSG] " + LookSetup.AddAmbientOcclusion());
                foreach (GameObject g in EditorSceneManager.GetActiveScene().GetRootGameObjects())
                    if (g.name == "Opening_Montage") return;
                Debug.Log("[NSG] " + MontageSetup.Build());
                EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
                EditorSceneManager.SaveOpenScenes();
            };
        }
    }
}

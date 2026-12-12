using UnityEngine;

namespace KivuVita.Story
{
    /// <summary>
    /// Swaps the sky for a photo sky (HDRI) while a cinematic plays, then puts the day/night sky back.
    /// The sky materials are made by KivuVita > 14 (Graphics Upgrade) in Resources/Sky.
    /// </summary>
    public static class SkyOverride
    {
        private static Material previous;
        private static bool active;

        /// <summary>Uses Resources/Sky/&lt;name&gt; as the sky. Does nothing if the material is missing.</summary>
        public static void Push(string name, float exposure)
        {
            var source = Resources.Load<Material>("Sky/" + name);
            if (source == null) return;
            if (!active) previous = RenderSettings.skybox;
            var sky = new Material(source);
            if (sky.HasProperty("_Exposure")) sky.SetFloat("_Exposure", exposure);
            RenderSettings.skybox = sky;
            if (Camera.main != null) Camera.main.clearFlags = CameraClearFlags.Skybox;
            active = true;
        }

        public static void Pop()
        {
            if (!active) return;
            RenderSettings.skybox = previous;
            active = false;
        }
    }
}

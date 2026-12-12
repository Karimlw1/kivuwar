using System;
using UnityEngine;

namespace KivuVita.NPC
{
    /// <summary>
    /// Raise a panic: every NPC within the radius runs away from the spot (story scripts, gunfire, the rebels).
    /// TownAlarm.Raise(position, 60f). TownAlarm.CalmDown() lets them go back to normal.
    /// </summary>
    public static class TownAlarm
    {
        // Static state lives on when the scene reloads (death, failed mission, loading a save): start clean.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void HookStaticReset()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= ResetOnLoad;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += ResetOnLoad;
        }
        private static void ResetOnLoad(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m) => ResetForReload();
        private static void ResetForReload() { Active = false; }

        public static event Action<Vector3, float> Raised;
        public static event Action Calmed;
        public static bool Active { get; private set; }

        public static void Raise(Vector3 origin, float radius = 60f)
        {
            Active = true;
            Raised?.Invoke(origin, radius);
        }

        public static void CalmDown()
        {
            Active = false;
            Calmed?.Invoke();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Raised = null; Calmed = null; Active = false;
        }
    }
}

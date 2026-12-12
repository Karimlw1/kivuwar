using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using KivuVita.Player;

namespace KivuVita.Settings
{
    /// <summary>Applies saved settings when a level starts, keeps sound volumes right, and adds the pause menu.</summary>
    public class SettingsRuntime : MonoBehaviour
    {
        private static SettingsRuntime instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (instance != null) return;
            var go = new GameObject("Settings_Runtime");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<SettingsRuntime>();
        }

        private void Awake() => UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, m) => StartCoroutine(SetUpScene());

        private IEnumerator SetUpScene()
        {
            yield return null;   // let the scene's own scripts start first
            Time.timeScale = 1f;
            GameSettings.ApplyAll();
            if (FindFirstObjectByType<PlayerInputReader>() != null && FindFirstObjectByType<PauseMenu>() == null)
                new GameObject("Pause_Menu").AddComponent<PauseMenu>();
            if (FindFirstObjectByType<PlayerInputReader>() != null && FindFirstObjectByType<KivuVita.UI.ClockHud>() == null)
                new GameObject("Clock").AddComponent<KivuVita.UI.ClockHud>();
            if (FindFirstObjectByType<PlayerInputReader>() != null && FindFirstObjectByType<KivuVita.UI.ThreatHud>() == null)
                new GameObject("Threat_Sensors").AddComponent<KivuVita.UI.ThreatHud>();
            if (FindFirstObjectByType<PlayerInputReader>() != null && FindFirstObjectByType<KivuVita.UI.MiniMap>() == null)
                new GameObject("MiniMap").AddComponent<KivuVita.UI.MiniMap>();
        }

        private IEnumerator Start()
        {
            yield return SetUpScene();
            while (true)
            {
                GameSettings.ApplyVolumes();
                yield return new WaitForSecondsRealtime(1.5f);
            }
        }

        public static void StopRumbleAfter(float seconds)
        {
            if (instance != null) instance.StartCoroutine(instance.StopRumble(seconds));
        }

        private IEnumerator StopRumble(float s)
        {
            yield return new WaitForSecondsRealtime(s);
            if (Gamepad.current != null) Gamepad.current.SetMotorSpeeds(0f, 0f);
        }

        private void OnApplicationQuit()
        {
            if (Gamepad.current != null) Gamepad.current.ResetHaptics();
        }
    }
}

using UnityEngine;
using UnityEngine.InputSystem;
using KivuVita.Localization;

namespace KivuVita.Settings
{
    /// <summary>
    /// Development helper: press F2 to switch between English and French while testing.
    /// The real language option will live in the Settings menu (Phase 7).
    /// </summary>
    public class DevLanguageToggle : MonoBehaviour
    {
        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f2Key.wasPressedThisFrame)
            {
                Loc.CycleLanguage();
                Debug.Log($"[KivuVita] Language: {Loc.Language}");
            }
        }
    }
}

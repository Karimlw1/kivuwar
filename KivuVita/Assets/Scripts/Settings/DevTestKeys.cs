using UnityEngine;
using UnityEngine.InputSystem;
using KivuVita.Survival;

namespace KivuVita.Settings
{
    /// <summary>
    /// Development-only test keys. Remove from the scene (or untick) before sharing a build.
    ///   F6 = lose 20 health      F7 = lose 30 food and 30 water
    /// </summary>
    public class DevTestKeys : MonoBehaviour
    {
        [SerializeField] private Health health;
        [SerializeField] private SurvivalNeeds needs;

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;

            if (keyboard.f6Key.wasPressedThisFrame && health != null)
            {
                health.Damage(20f);
            }

            if (keyboard.f7Key.wasPressedThisFrame && needs != null)
            {
                needs.SetValues(needs.Food - 30f, needs.Water - 30f);
            }
        }
    }
}

using UnityEngine;
using KivuVita.Player;
using KivuVita.Survival;
using KivuVita.UI;

namespace KivuVita.Items
{
    /// <summary>
    /// Applies what an item does when the player uses it from the inventory.
    /// Returns whether the item should be removed.
    /// </summary>
    public class PlayerItemEffects : MonoBehaviour
    {
        [SerializeField] private Health health;
        [SerializeField] private SurvivalNeeds needs;
        [SerializeField] private Stamina stamina;
        [SerializeField] private Flashlight flashlight;

        /// <summary>Uses the item. Returns true if it was used up and must be removed.</summary>
        public bool Use(ItemDefinition item, out bool used)
        {
            used = false;
            if (item == null) return false;

            switch (item.useType)
            {
                case ItemUseType.Consume:
                    if (health != null && item.restoreHealth > 0f) health.Heal(item.restoreHealth);
                    if (needs != null && item.restoreFood > 0f) needs.Eat(item.restoreFood);
                    if (needs != null && item.restoreWater > 0f) needs.Drink(item.restoreWater);
                    if (stamina != null && item.restoreStamina > 0f) stamina.Restore(item.restoreStamina);
                    used = true;
                    return true;

                case ItemUseType.ToggleFlashlight:
                    if (flashlight != null) flashlight.Toggle();
                    used = true;
                    return false;

                default:
                    HudMessages.Show("msg.cannot_use");
                    return false;
            }
        }
    }
}

using UnityEngine;
using KivuVita.Localization;
using KivuVita.Player;
using KivuVita.Saving;
using KivuVita.UI;

namespace KivuVita.Items
{
    /// <summary>
    /// An item lying in the world. Look at it and press Interact to take it.
    /// Placed pickups need a unique id so a loaded save knows they were already taken.
    /// Items dropped from the inventory get no id and are not kept in saves.
    /// </summary>
    public class ItemPickup : MonoBehaviour, IInteractable, IPromptText
    {
        [Tooltip("Unique in the scene, for example sake_house_water_01. Leave empty only for dropped items.")]
        [SerializeField] private string uniqueId;
        [SerializeField] private ItemDefinition item;
        [Min(1)]
        [SerializeField] private int amount = 1;

        public string UniqueId => uniqueId;
        public ItemDefinition Item => item;

        /// <summary>Used when an item is dropped at runtime.</summary>
        public void Setup(ItemDefinition newItem, int newAmount, string newId)
        {
            item = newItem;
            amount = Mathf.Max(1, newAmount);
            uniqueId = newId;
        }

        public string GetPromptKey() => "interact.pickup";

        public string GetPromptText()
        {
            string itemName = item != null ? Loc.Get(item.nameKey) : "?";
            string text = string.Format(Loc.Get("interact.pickup"), itemName);
            return amount > 1 ? $"{text} ({amount})" : text;
        }

        public bool CanInteract(Interactor interactor) => item != null;

        public void Interact(Interactor interactor)
        {
            Inventory inventory = interactor != null ? interactor.GetComponent<Inventory>() : null;
            if (inventory == null || item == null) return;

            int left = inventory.TryAdd(item, amount);
            if (left == amount)
            {
                HudMessages.Show("msg.inventory_full");
                return;
            }

            if (left > 0)
            {
                // Part of the stack fit; the rest stays here.
                amount = left;
                HudMessages.Show("msg.inventory_full");
                return;
            }

            if (!string.IsNullOrEmpty(uniqueId) && SaveManager.Instance != null)
            {
                SaveManager.Instance.MarkCollected(uniqueId);
            }
            Destroy(gameObject);
        }
    }
}

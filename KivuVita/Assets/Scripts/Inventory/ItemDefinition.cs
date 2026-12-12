using UnityEngine;

namespace KivuVita.Items
{
    public enum ItemUseType
    {
        /// <summary>Kept for the story or for later systems (documents, photo, radio, tools).</summary>
        None,
        /// <summary>Eaten, drunk or applied, then removed.</summary>
        Consume,
        /// <summary>Turns the flashlight on or off. Not removed.</summary>
        ToggleFlashlight
    }

    /// <summary>
    /// Data for one kind of item. Create with Assets > Create > KivuVita > Item.
    /// Item assets must live in Assets/Resources/Items so the save system can find them by id.
    /// </summary>
    [CreateAssetMenu(menuName = "KivuVita/Item", fileName = "Item_New")]
    public class ItemDefinition : ScriptableObject
    {
        [Tooltip("Unique, never changes. Used by saves. Example: water_bottle")]
        public string id;
        [Tooltip("Localization key for the name. Example: item.water_bottle.name")]
        public string nameKey;
        [Tooltip("Localization key for the description.")]
        public string descriptionKey;
        [Tooltip("Optional icon for the inventory. If empty, the slot shows the item's colour.")]
        public Sprite icon;
        [Min(1)] public int maxStack = 1;

        [Header("Use")]
        public ItemUseType useType = ItemUseType.None;
        public float restoreHealth;
        public float restoreFood;
        public float restoreWater;
        public float restoreStamina;

        [Header("Placeholder look (until a real model exists)")]
        public Color placeholderColor = Color.gray;
        public Vector3 placeholderSize = new Vector3(0.2f, 0.2f, 0.2f);
    }
}

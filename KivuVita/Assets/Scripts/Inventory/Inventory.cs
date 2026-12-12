using System;
using UnityEngine;

namespace KivuVita.Items
{
    [Serializable]
    public class ItemStack
    {
        public ItemDefinition item;
        public int count;

        public bool IsEmpty => item == null || count <= 0;
    }

    /// <summary>
    /// A small, fixed number of slots. Lwano cannot carry everything, so the player has to choose.
    /// Items of the same kind stack up to their maxStack.
    /// </summary>
    public class Inventory : MonoBehaviour
    {
        [SerializeField] private int slotCount = 6;

        private ItemStack[] slots;

        public int SlotCount => slotCount;

        /// <summary>Raised whenever the contents change.</summary>
        public event Action Changed;

        private void Awake()
        {
            slots = new ItemStack[slotCount];
            for (int i = 0; i < slotCount; i++) slots[i] = new ItemStack();
        }

        public ItemStack GetSlot(int index)
        {
            return index >= 0 && index < slotCount ? slots[index] : null;
        }

        /// <summary>Adds items. Returns how many did NOT fit (0 means everything was added).</summary>
        public int TryAdd(ItemDefinition item, int amount)
        {
            if (item == null || amount <= 0) return amount;
            int remaining = amount;

            // Top up existing stacks first.
            for (int i = 0; i < slotCount && remaining > 0; i++)
            {
                ItemStack s = slots[i];
                if (s.IsEmpty || s.item != item) continue;
                int space = item.maxStack - s.count;
                int moved = Mathf.Min(space, remaining);
                s.count += moved;
                remaining -= moved;
            }

            // Then use empty slots.
            for (int i = 0; i < slotCount && remaining > 0; i++)
            {
                ItemStack s = slots[i];
                if (!s.IsEmpty) continue;
                int moved = Mathf.Min(item.maxStack, remaining);
                s.item = item;
                s.count = moved;
                remaining -= moved;
            }

            if (remaining != amount) Changed?.Invoke();
            return remaining;
        }

        public void RemoveAt(int index, int amount)
        {
            ItemStack s = GetSlot(index);
            if (s == null || s.IsEmpty) return;

            s.count -= amount;
            if (s.count <= 0)
            {
                s.item = null;
                s.count = 0;
            }
            Changed?.Invoke();
        }

        /// <summary>How many of this item Lwano carries in total (all stacks).</summary>
        public int CountOf(string itemId)
        {
            int n = 0;
            foreach (ItemStack s in slots)
                if (!s.IsEmpty && s.item.id == itemId) n += s.count;
            return n;
        }

        /// <summary>Takes up to amount of this item out of the inventory. Returns how many were taken.</summary>
        public int RemoveById(string itemId, int amount)
        {
            int taken = 0;
            for (int i = slots.Length - 1; i >= 0 && taken < amount; i--)
            {
                ItemStack s = slots[i];
                if (s.IsEmpty || s.item.id != itemId) continue;
                int t = Mathf.Min(s.count, amount - taken);
                s.count -= t;
                taken += t;
                if (s.count <= 0) { s.item = null; s.count = 0; }
            }
            if (taken > 0) Changed?.Invoke();
            return taken;
        }

        public bool Contains(string itemId)
        {
            foreach (ItemStack s in slots)
            {
                if (!s.IsEmpty && s.item.id == itemId) return true;
            }
            return false;
        }

        public int FreeSlots()
        {
            int free = 0;
            foreach (ItemStack s in slots)
            {
                if (s.IsEmpty) free++;
            }
            return free;
        }

        /// <summary>Empties every slot (used when loading a save).</summary>
        public void Clear()
        {
            foreach (ItemStack s in slots)
            {
                s.item = null;
                s.count = 0;
            }
            Changed?.Invoke();
        }

        /// <summary>Puts items directly into a slot (used when loading a save).</summary>
        public void SetSlot(int index, ItemDefinition item, int count)
        {
            ItemStack s = GetSlot(index);
            if (s == null) return;
            s.item = count > 0 ? item : null;
            s.count = item != null ? Mathf.Clamp(count, 0, item.maxStack) : 0;
            Changed?.Invoke();
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace KivuVita.Story
{
    /// <summary>
    /// What has happened so far in the story ("met_papa", "has_bracelet", "seen:evening_omari"...). Saved with the game.
    /// </summary>
    public static class StoryFlags
    {
        private static readonly HashSet<string> flags = new HashSet<string>();
        public static event Action<string> Changed;

        public static bool Has(string flag) => !string.IsNullOrEmpty(flag) && flags.Contains(flag);

        public static void Set(string flag, bool value = true)
        {
            if (string.IsNullOrEmpty(flag)) return;
            bool changed = value ? flags.Add(flag) : flags.Remove(flag);
            if (changed) Changed?.Invoke(flag);
        }

        public static List<string> All() => new List<string>(flags);

        public static void Load(IEnumerable<string> saved)
        {
            flags.Clear();
            if (saved != null) foreach (string f in saved) flags.Add(f);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            flags.Clear(); Changed = null;
        }
    }
}

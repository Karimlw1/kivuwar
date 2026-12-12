using System;
using System.Collections.Generic;
using UnityEngine;

namespace KivuVita.Localization
{
    /// <summary>
    /// Small localization system. All player-facing text goes through Loc.Get("some.key").
    /// Tables live in Assets/Resources/Localization/{code}.json, for example en.json and fr.json.
    /// To add Swahili later: create sw.json with the same keys and add "sw" to SupportedLanguages.
    /// Missing keys fall back to English, then to the key itself, so gaps are easy to spot.
    /// </summary>
    public static class Loc
    {
        public static readonly string[] SupportedLanguages = { "en", "fr" };

        private const string PreferenceKey = "kivuvita.language";
        private const string ResourceFolder = "Localization/";
        private const string FallbackLanguage = "en";

        private static Dictionary<string, string> table;
        private static Dictionary<string, string> fallback;
        private static readonly HashSet<string> reportedMissing = new HashSet<string>();

        public static string Language { get; private set; }

        /// <summary>Raised after the language changes, so UI can refresh its text.</summary>
        public static event Action LanguageChanged;

        [Serializable]
        private class Entry
        {
            public string key;
            public string value;
        }

        [Serializable]
        private class Table
        {
            public Entry[] entries;
        }

        // Clears static state when entering Play Mode with domain reload disabled.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            table = null;
            fallback = null;
            reportedMissing.Clear();
            LanguageChanged = null;
            Language = null;
        }

        /// <summary>True if the key has a text (no warning when it does not).</summary>
        public static bool Has(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            EnsureLoaded();
            return table.ContainsKey(key) || (fallback != null && fallback.ContainsKey(key));
        }

        public static string Get(string key)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;
            EnsureLoaded();

            if (table.TryGetValue(key, out string value)) return value;
            if (fallback != null && fallback.TryGetValue(key, out value)) return value;

            if (reportedMissing.Add(key))
            {
                Debug.LogWarning($"[Loc] Missing key '{key}' for language '{Language}'.");
            }
            return key;
        }

        public static void SetLanguage(string code)
        {
            Dictionary<string, string> loaded = LoadTable(code);
            if (loaded == null)
            {
                Debug.LogWarning($"[Loc] No table found at Resources/{ResourceFolder}{code}.json");
                return;
            }

            if (fallback == null) fallback = LoadTable(FallbackLanguage);
            table = loaded;
            Language = code;
            reportedMissing.Clear();
            PlayerPrefs.SetString(PreferenceKey, code);
            LanguageChanged?.Invoke();
        }

        /// <summary>Switches to the next supported language. Useful for testing.</summary>
        public static void CycleLanguage()
        {
            EnsureLoaded();
            int index = Array.IndexOf(SupportedLanguages, Language);
            string next = SupportedLanguages[(index + 1) % SupportedLanguages.Length];
            SetLanguage(next);
        }

        private static void EnsureLoaded()
        {
            if (table != null) return;

            fallback = LoadTable(FallbackLanguage);
            string code = PlayerPrefs.GetString(PreferenceKey, DefaultLanguage());
            table = LoadTable(code);
            Language = code;

            if (table == null)
            {
                table = fallback ?? new Dictionary<string, string>();
                Language = FallbackLanguage;
            }
        }

        private static string DefaultLanguage()
        {
            return Application.systemLanguage == SystemLanguage.French ? "fr" : FallbackLanguage;
        }

        private static Dictionary<string, string> LoadTable(string code)
        {
            TextAsset asset = Resources.Load<TextAsset>(ResourceFolder + code);
            if (asset == null) return null;

            Table parsed = JsonUtility.FromJson<Table>(asset.text);
            var result = new Dictionary<string, string>();
            if (parsed != null && parsed.entries != null)
            {
                foreach (Entry e in parsed.entries)
                {
                    if (!string.IsNullOrEmpty(e.key)) result[e.key] = e.value;
                }
            }
            return result;
        }
    }
}

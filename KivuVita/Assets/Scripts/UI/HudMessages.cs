using System;
using UnityEngine;

namespace KivuVita.UI
{
    /// <summary>
    /// Any script can show a short on-screen message with HudMessages.Show("msg.some_key").
    /// HudMessageUI displays it. Keys are localized.
    /// </summary>
    public static class HudMessages
    {
        public static event Action<string> Requested;

        public static void Show(string localizationKey)
        {
            Requested?.Invoke(localizationKey);
        }

        /// <summary>Show text that is already localized (numbers, names).</summary>
        public static void ShowText(string text)
        {
            Requested?.Invoke("#" + text);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Requested = null;
        }
    }
}

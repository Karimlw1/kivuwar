using System;
using UnityEngine;
using KivuVita.Items;
using KivuVita.NPC;
using KivuVita.World;

namespace KivuVita.Story
{
    /// <summary>
    /// Small text commands that dialogue lines, trigger zones and story scripts use, separated by ';':
    ///   objective:go_home@House_Lwano   new objective (with an optional target object for the marker)
    ///   complete:go_home                finish the current objective (if it is that one)
    ///   flag:has_bracelet  /  unflag:x  story flags
    ///   item:omari_bracelet             give an item (Resources/Items/Item_omari_bracelet)
    ///   time:21.5  weather:Rain  alarm  calm
    ///   cash:50 / cash:-20              give or take NSG Cash (mission rewards)
    ///   event:radio_on                  anything else: StoryCommands.Fired listeners (story scripts) handle it
    /// </summary>
    public static class StoryCommands
    {
        public static event Action<string> Fired;

        public static void Run(string commands)
        {
            if (string.IsNullOrWhiteSpace(commands)) return;
            foreach (string raw in commands.Split(';'))
            {
                string c = raw.Trim();
                if (c.Length == 0) continue;
                int colon = c.IndexOf(':');
                string verb = colon < 0 ? c : c.Substring(0, colon);
                string arg = colon < 0 ? "" : c.Substring(colon + 1).Trim();
                try { RunOne(verb.ToLowerInvariant(), arg); }
                catch (Exception e) { Debug.LogWarning($"[Story] '{c}' failed: {e.Message}"); }
            }
        }

        private static void RunOne(string verb, string arg)
        {
            switch (verb)
            {
                case "objective":
                {
                    string id = arg, target = null;
                    int at = arg.IndexOf('@');
                    if (at >= 0) { id = arg.Substring(0, at); target = arg.Substring(at + 1); }
                    ObjectiveManager.Instance.Set(id, target);
                    break;
                }
                case "complete": ObjectiveManager.Instance.Complete(arg); break;
                case "flag": StoryFlags.Set(arg); break;
                case "unflag": StoryFlags.Set(arg, false); break;
                case "item": GiveItem(arg); break;
                case "time": if (TimeOfDay.Instance != null) TimeOfDay.Instance.SetTime(float.Parse(arg, System.Globalization.CultureInfo.InvariantCulture)); break;
                case "weather":
                    if (WeatherController.Instance != null && Enum.TryParse(arg, true, out WeatherType w)) WeatherController.Instance.SetWeather(w);
                    break;
                case "alarm":
                {
                    GameObject p = GameObject.FindWithTag("Player");
                    TownAlarm.Raise(p != null ? p.transform.position : Vector3.zero, 90f);
                    break;
                }
                case "calm": TownAlarm.CalmDown(); break;
                case "event": Fired?.Invoke(arg); break;
                case "cash":
                    if (KivuVita.Economy.Wallet.Instance != null && int.TryParse(arg.TrimStart('+'), out int amount))
                    {
                        if (amount >= 0) KivuVita.Economy.Wallet.Instance.Add(amount, "job.mission");
                        else KivuVita.Economy.Wallet.Instance.Take(-amount);
                    }
                    break;
                default: Fired?.Invoke(verb + (arg.Length > 0 ? ":" + arg : "")); break;
            }
        }

        private static void GiveItem(string id)
        {
            var def = Resources.Load<ItemDefinition>("Items/Item_" + id);
            var inv = UnityEngine.Object.FindFirstObjectByType<KivuVita.Items.Inventory>();
            if (def == null || inv == null) { Debug.LogWarning($"[Story] item '{id}' or inventory not found"); return; }
            inv.TryAdd(def, 1);
            UI.HudMessages.Show("msg.received." + id);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Fired = null;
    }
}

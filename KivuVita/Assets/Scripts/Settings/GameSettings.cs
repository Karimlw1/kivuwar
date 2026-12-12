using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using KivuVita.Cameras;
using KivuVita.Combat;
using KivuVita.Life;
using KivuVita.Localization;
using KivuVita.NPC;
using KivuVita.Player;

namespace KivuVita.Settings
{
    /// <summary>
    /// Every player setting: one list of entries (tab, name, choices, default, what it changes).
    /// Values are saved in PlayerPrefs and applied at start and whenever they change.
    /// The pause menu (Esc / Start) draws them.
    /// </summary>
    public static class GameSettings
    {
        public enum Tab { Graphics, Audio, Controls, Game }

        public class Entry
        {
            public Tab tab;
            public string key;              // PlayerPrefs key and localization "set.<key>"
            public Func<string[]> choices;  // shown values
            public int defaultIndex;
            public Action<int> apply;
            public int Value
            {
                get => Mathf.Clamp(PlayerPrefs.GetInt("set_" + key, defaultIndex), 0, choices().Length - 1);
                set { PlayerPrefs.SetInt("set_" + key, value); apply?.Invoke(value); }
            }
        }

        public static readonly List<Entry> All = new List<Entry>();
        private static readonly Dictionary<AudioSource, float> baseVolume = new Dictionary<AudioSource, float>();
        public static float Effects = 1f, Voices = 1f;
        public enum DeviceMode { Auto, KeyboardMouse, Controller }
        public static DeviceMode Device { get; private set; }

        private static string[] Percent(int from, int to, int step) =>
            Enumerable.Range(0, (to - from) / step + 1).Select(i => (from + i * step) + "%").ToArray();
        private static string[] OnOff() => new[] { Loc.Get("set.off"), Loc.Get("set.on") };
        private static float Pct(string[] c, int i) => float.Parse(c[i].TrimEnd('%')) / 100f;

        static GameSettings()
        {
            // ---------------- graphics (defaults tuned for an integrated GPU)
            Add(Tab.Graphics, "quality", () => QualitySettings.names, Mathf.Min(1, QualitySettings.names.Length - 1), i => QualitySettings.SetQualityLevel(i, true));
            Add(Tab.Graphics, "resolution", () => Resolutions().Select(r => r.width + " x " + r.height).ToArray(), -1, i =>
            {
                var r = Resolutions(); if (r.Length == 0) return;
                i = Mathf.Clamp(i, 0, r.Length - 1);
                Screen.SetResolution(r[i].width, r[i].height, Screen.fullScreenMode);
            });
            Add(Tab.Graphics, "fullscreen_mode", () => new[] { Loc.Get("set.windowed"), Loc.Get("set.borderless"), Loc.Get("set.fullscreen") }, 1, i =>
                Screen.fullScreenMode = i == 0 ? FullScreenMode.Windowed : i == 1 ? FullScreenMode.FullScreenWindow : FullScreenMode.ExclusiveFullScreen);
            Add(Tab.Graphics, "vsync", OnOff, 1, i => QualitySettings.vSyncCount = i);
            Add(Tab.Graphics, "fps", () => new[] { "30", "45", "60", Loc.Get("set.unlimited") }, 2, i => Application.targetFrameRate = i == 3 ? -1 : new[] { 30, 45, 60 }[i]);
            Add(Tab.Graphics, "render_scale", () => Percent(50, 100, 10), 4, i => { var a = Urp(); if (a != null) a.renderScale = 0.5f + i * 0.1f; });
            Add(Tab.Graphics, "shadows", () => new[] { Loc.Get("set.off"), Loc.Get("set.low"), Loc.Get("set.medium"), Loc.Get("set.high") }, 1, i =>
            { var a = Urp(); if (a != null) a.shadowDistance = new[] { 0f, 25f, 45f, 80f }[i]; });
            Add(Tab.Graphics, "antialiasing", () => new[] { Loc.Get("set.off"), "2x", "4x" }, 0, i => { var a = Urp(); if (a != null) a.msaaSampleCount = new[] { 1, 2, 4 }[i]; });
            Add(Tab.Graphics, "postfx", OnOff, 1, i => { foreach (var cam in Camera.allCameras) { var d = cam.GetComponent<UniversalAdditionalCameraData>(); if (d != null) d.renderPostProcessing = i == 1; } GameLook.Apply(i == 1, PlayerPrefs.GetInt("set_ao", 1) == 1); });
            Add(Tab.Graphics, "ao", OnOff, 1, i => GameLook.Apply(PlayerPrefs.GetInt("set_postfx", 1) == 1, i == 1));
            Add(Tab.Graphics, "view_distance", () => new[] { "150 m", "250 m", "400 m", "600 m" }, 1, i => { if (Camera.main != null) Camera.main.farClipPlane = new[] { 150f, 250f, 400f, 600f }[i]; });
            Add(Tab.Graphics, "grass", () => new[] { Loc.Get("set.off"), Loc.Get("set.low"), Loc.Get("set.medium"), Loc.Get("set.high") }, 1, i =>
            { foreach (Terrain t in Terrain.activeTerrains) { t.detailObjectDensity = new[] { 0f, 0.3f, 0.6f, 1f }[i]; t.detailObjectDistance = new[] { 0f, 40f, 60f, 90f }[i]; } });
            Add(Tab.Graphics, "people", () => new[] { Loc.Get("set.few"), Loc.Get("set.normal"), Loc.Get("set.many") }, 1, i => NpcPopulation.DistanceOverride = new[] { 35f, 55f, 80f }[i]);
            Add(Tab.Graphics, "fov", () => new[] { "-10", "-5", "0", "+5", "+10", "+15" }, 2, i => CameraModeController.FovOffset = (i - 2) * 5f);

            // ---------------- audio
            Add(Tab.Audio, "master", () => Percent(0, 100, 10), 10, i => AudioListener.volume = i / 10f);
            Add(Tab.Audio, "effects", () => Percent(0, 100, 10), 10, i => { Effects = i / 10f; ApplyVolumes(); });
            Add(Tab.Audio, "voices", () => Percent(0, 100, 10), 10, i => { Voices = i / 10f; ApplyVolumes(); });
            Add(Tab.Audio, "ambience", () => Percent(0, 100, 10), 10, i => Audio.AmbienceController.Volume = i / 10f);

            // ---------------- controls
            Add(Tab.Controls, "device", () => new[] { Loc.Get("set.auto"), Loc.Get("set.keyboard"), Loc.Get("set.controller") }, 0, i => SetDevice((DeviceMode)i));
            Add(Tab.Controls, "mouse_sens", () => Enumerable.Range(1, 20).Select(v => v.ToString()).ToArray(), 9, i => { var r = Reader(); if (r != null) r.MouseSensitivity = 0.01f * (i + 1); });
            Add(Tab.Controls, "pad_sens", () => Enumerable.Range(1, 20).Select(v => v.ToString()).ToArray(), 9, i => { var r = Reader(); if (r != null) r.GamepadLookSpeed = 14f * (i + 1); });
            Add(Tab.Controls, "invert_y", OnOff, 0, i => { var r = Reader(); if (r != null) r.InvertY = i == 1; });
            Add(Tab.Controls, "vibration", OnOff, 1, i => Vibration = i == 1);
            Add(Tab.Controls, "camera", () => new[] { Loc.Get("set.first_person"), Loc.Get("set.third_person") }, 1, i =>
            { var c = UnityEngine.Object.FindFirstObjectByType<CameraModeController>(); if (c != null) c.SetMode(i == 0 ? CameraMode.FirstPerson : CameraMode.ThirdPerson); });

            // ---------------- game
            Add(Tab.Game, "language", () => new[] { "English", "Français" }, 0, i => Loc.SetLanguage(i == 0 ? "en" : "fr"));
            Add(Tab.Game, "difficulty", () => new[] { Loc.Get("set.easy"), Loc.Get("set.normal"), Loc.Get("set.hard") }, 1, i => PlayerDamageable.DamageTaken = new[] { 0.6f, 1f, 1.4f }[i]);
            Add(Tab.Game, "bandits", () => new[] { Loc.Get("set.never"), Loc.Get("set.rare"), Loc.Get("set.normal"), Loc.Get("set.often") }, 2, i => BanditGangs.Frequency = new[] { 0f, 0.5f, 1f, 2f }[i]);
            Add(Tab.Game, "quarrels", OnOff, 1, i => LifeDirector.QuarrelsEnabled = i == 1);
            Add(Tab.Game, "detection_bar", OnOff, 1, i => KatanyamaPatrols.ShowDetection = i == 1);
            Add(Tab.Game, "hud", OnOff, 1, i => { var h = GameObject.Find("HUD"); if (h != null) h.GetComponent<Canvas>().enabled = i == 1; });
        }

        public static bool Vibration = true;

        private static void Add(Tab tab, string key, Func<string[]> choices, int def, Action<int> apply)
        {
            if (def < 0) def = Mathf.Max(0, choices().Length - 1);
            All.Add(new Entry { tab = tab, key = key, choices = choices, defaultIndex = def, apply = apply });
        }

        /// <summary>Apply everything saved (called when a scene starts).</summary>
        public static void ApplyAll()
        {
            foreach (Entry e in All)
            {
                if (e.key == "resolution" && !PlayerPrefs.HasKey("set_resolution")) continue;   // keep the desktop resolution until chosen
                if (e.key == "language" && !PlayerPrefs.HasKey("set_language")) continue;
                try { e.apply(e.Value); } catch (Exception ex) { Debug.LogWarning("[Settings] " + e.key + ": " + ex.Message); }
            }
        }

        public static void ResetAll()
        {
            foreach (Entry e in All) PlayerPrefs.DeleteKey("set_" + e.key);
            var r = Reader(); if (r != null) r.ResetBindings();
            ApplyAll();
        }

        private static Resolution[] Resolutions() =>
            Screen.resolutions.GroupBy(r => (r.width, r.height)).Select(g => g.First()).Where(r => r.width >= 1024).ToArray();

        private static UniversalRenderPipelineAsset Urp() => GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        private static PlayerInputReader Reader() => UnityEngine.Object.FindFirstObjectByType<PlayerInputReader>();

        /// <summary>Use only the keyboard and mouse, only a controller, or whichever is touched (Auto).</summary>
        private static void SetDevice(DeviceMode mode)
        {
            Device = mode;
            bool pads = mode != DeviceMode.KeyboardMouse;
            bool kbm = mode != DeviceMode.Controller || Gamepad.all.Count == 0;   // never lock out the only device
            foreach (Gamepad g in Gamepad.all) { if (pads) InputSystem.EnableDevice(g); else InputSystem.DisableDevice(g); }
            if (Keyboard.current != null) { if (kbm) InputSystem.EnableDevice(Keyboard.current); else InputSystem.DisableDevice(Keyboard.current); }
            if (Mouse.current != null) { if (kbm) InputSystem.EnableDevice(Mouse.current); else InputSystem.DisableDevice(Mouse.current); }
        }

        /// <summary>Effects and voice volume for every sound source in the scene (their own volume times the setting).</summary>
        public static void ApplyVolumes()
        {
            foreach (AudioSource s in UnityEngine.Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
            {
                if (s == null) continue;
                if (s.GetComponent<Audio.AmbienceController>() != null || s.GetComponentInParent<World.WeatherController>() != null) continue;   // ambience has its own
                if (!baseVolume.TryGetValue(s, out float v)) { v = s.volume; baseVolume[s] = v; }
                bool voice = s.GetComponent<Dialogue.DialogueRunner>() != null;
                s.volume = v * (voice ? Voices : Effects);
            }
        }

        public static void Rumble(float low, float high, float seconds)
        {
            if (!Vibration || Gamepad.current == null) return;
            Gamepad.current.SetMotorSpeeds(low, high);
            Settings.SettingsRuntime.StopRumbleAfter(seconds);
        }
    }
}

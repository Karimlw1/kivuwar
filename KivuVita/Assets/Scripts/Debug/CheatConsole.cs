using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using KivuVita.Combat;
using KivuVita.Economy;
using KivuVita.Player;
using KivuVita.Story;
using KivuVita.Survival;
using KivuVita.Vehicles;
using KivuVita.Weapons;
using KivuVita.World;

namespace KivuVita.DebugTools
{
    /// <summary>
    /// Cheat console. Keyboard: ` (key under Esc) or F2 opens it; type a code, Enter runs it, Tab completes, Up/Down = history.
    /// Controller: press both sticks (L3 + R3) to open a list of ready-made cheats; D-pad picks, A runs, B closes.
    /// Codes: help, car, car golf, drive golf, cars, clearcars, cash 500, heal, god, stamina, weapons, time 21,
    /// weather storm, bandits, katanyama, katanyama off, allies, alarm, calm, slowmo 0.3, tp 10 -20, montage, coldopen.
    /// </summary>
    public class CheatConsole : MonoBehaviour
    {
        // Static state lives on when the scene reloads (death, failed mission, loading a save): start clean.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void HookStaticReset()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= ResetOnLoad;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += ResetOnLoad;
        }
        private static void ResetOnLoad(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m) => ResetForReload();
        private static void ResetForReload() { IsOpen = false; }

        [Tooltip("Car prefabs the 'car' and 'drive' codes can spawn (filled by KivuVita > 14).")]
        [SerializeField] private GameObject[] cars = new GameObject[0];

        private static readonly string[] Codes =
        {
            "help", "car", "drive", "cars", "clearcars", "cash", "heal", "god", "stamina", "weapons", "time", "weather",
            "bandits", "katanyama", "allies", "alarm", "calm", "slowmo", "tp", "montage", "coldopen", "where",
        };
        private static readonly string[] PadPresets =
        {
            "drive", "cars", "clearcars", "cash 1000", "heal", "god", "stamina", "weapons", "time 12", "time 21",
            "weather clear", "weather storm", "bandits", "katanyama", "katanyama off", "allies", "slowmo 1", "montage", "coldopen",
        };

        public static bool IsOpen { get; private set; }
        private static int closedFrame = -1;
        /// <summary>True while open and on the frame it closed (so Esc does not also open the pause menu).</summary>
        public static bool Busy => IsOpen || closedFrame == Time.frameCount;
        private bool god, endless;
        private string line = "";
        private readonly List<string> history = new List<string>();
        private int historyAt = -1, padIndex;
        private bool padMode;
        private readonly List<string> output = new List<string>();
        private readonly List<GameObject> spawned = new List<GameObject>();

        private Canvas canvas;
        private TextMeshProUGUI text;
        private PlayerInputReader input;

        private void Start()
        {
            BuildUi();
            Print("Cheats: type 'help'.");
            if (Keyboard.current != null) Keyboard.current.onTextInput += OnChar;
        }

        private void OnDestroy()
        {
            if (Keyboard.current != null) Keyboard.current.onTextInput -= OnChar;
            IsOpen = false;
        }

        // ------------------------------------------------------------------ open / close and typing

        private void Update()
        {
            var kb = Keyboard.current; var pad = Gamepad.current;
            bool toggleKey = kb != null && (kb.backquoteKey.wasPressedThisFrame || kb.f2Key.wasPressedThisFrame);
            bool togglePad = pad != null && ((pad.leftStickButton.wasPressedThisFrame && pad.rightStickButton.isPressed) || (pad.rightStickButton.wasPressedThisFrame && pad.leftStickButton.isPressed));
            if (toggleKey) SetOpen(!IsOpen, false);
            else if (togglePad) SetOpen(!IsOpen, true);

            if (IsOpen)
            {
                if (kb != null)
                {
                    if (kb.escapeKey.wasPressedThisFrame) SetOpen(false, false);
                    if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) { Run(line); line = ""; historyAt = -1; }
                    if (kb.backspaceKey.wasPressedThisFrame && line.Length > 0) line = line.Substring(0, line.Length - 1);
                    if (kb.tabKey.wasPressedThisFrame) Complete();
                    if (kb.upArrowKey.wasPressedThisFrame && history.Count > 0) { historyAt = Mathf.Clamp(historyAt + 1, 0, history.Count - 1); line = history[history.Count - 1 - historyAt]; }
                    if (kb.downArrowKey.wasPressedThisFrame) { historyAt = Mathf.Max(-1, historyAt - 1); line = historyAt < 0 ? "" : history[history.Count - 1 - historyAt]; }
                }
                if (pad != null && padMode)
                {
                    if (pad.dpad.down.wasPressedThisFrame) padIndex = (padIndex + 1) % PadPresets.Length;
                    if (pad.dpad.up.wasPressedThisFrame) padIndex = (padIndex + PadPresets.Length - 1) % PadPresets.Length;
                    if (pad.buttonSouth.wasPressedThisFrame) Run(PadPresets[padIndex]);
                    if (pad.buttonEast.wasPressedThisFrame) SetOpen(false, false);
                }
                Redraw();
            }

            // Cheats that keep working while active.
            if (god || endless)
            {
                GameObject p = GameObject.FindWithTag("Player");
                if (p != null)
                {
                    if (god) { var h = p.GetComponentInChildren<Health>(); if (h != null && h.Current < h.Max) h.SetCurrent(h.Max); }
                    if (endless) { var st = p.GetComponentInChildren<Stamina>(); if (st != null && st.Current < st.Max) st.SetCurrent(st.Max); }
                }
            }
        }

        private void OnChar(char c)
        {
            if (!IsOpen || padMode || char.IsControl(c) || c == '`' || c == '~') return;
            if (line.Length < 60) line += c;
        }

        private void SetOpen(bool open, bool pad)
        {
            if (open && KivuVita.Settings.PauseMenu.IsOpen) return;
            if (IsOpen && !open) closedFrame = Time.frameCount;
            IsOpen = open; padMode = pad;
            canvas.enabled = open;
            if (input == null) input = FindFirstObjectByType<PlayerInputReader>();
            if (input != null && CarController.Driving == null) input.SetGameplayInputEnabled(!open);
            line = "";
            Redraw();
        }

        private void Complete()
        {
            string[] parts = line.Split(' ');
            if (parts.Length == 1)
            {
                var m = Codes.Where(c => c.StartsWith(parts[0].ToLowerInvariant())).ToArray();
                if (m.Length == 1) line = m[0] + " ";
                else if (m.Length > 1) Print(string.Join("  ", m));
            }
            else if ((parts[0] == "car" || parts[0] == "drive") && parts.Length == 2)
            {
                var m = cars.Where(c => c != null && Short(c).StartsWith(parts[1].ToLowerInvariant())).Select(Short).ToArray();
                if (m.Length == 1) line = parts[0] + " " + m[0];
                else if (m.Length > 1) Print(string.Join("  ", m));
            }
        }

        // ------------------------------------------------------------------ codes

        private void Run(string raw)
        {
            string cmd = raw.Trim();
            if (cmd.Length == 0) return;
            history.Add(cmd);
            Print("> " + cmd);
            string[] a = cmd.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
            string verb = a[0].ToLowerInvariant(), arg = a.Length > 1 ? string.Join(" ", a.Skip(1)) : "";
            GameObject player = GameObject.FindWithTag("Player");
            try
            {
                switch (verb)
                {
                    case "help":
                        Print("car [name]  drive [name]  cars  clearcars  cash 500  heal  god  stamina  weapons");
                        Print("time 21  weather clear|cloudy|drizzle|rain|storm  bandits  katanyama [off]  allies");
                        Print("alarm  calm  slowmo 0.3  tp x z  where  montage  coldopen");
                        break;
                    case "car":
                        if (arg == "") { Print("Cars: " + string.Join(", ", cars.Where(c => c != null).Select(Short))); break; }
                        SpawnCar(arg, player, false);
                        break;
                    case "drive": SpawnCar(arg, player, true); break;
                    case "cars":
                    {
                        int i = 0;
                        foreach (var prefab in cars.Where(x => x != null)) { Spawn(prefab, player, 8f, (i - cars.Length / 2f) * 5.6f); i++; }
                        Print($"{i} cars parked in a row in front of you. Look at one and press E.");
                        break;
                    }
                    case "clearcars":
                        foreach (var g in spawned) if (g != null && (CarController.Driving == null || g != CarController.Driving.gameObject)) Destroy(g);
                        spawned.RemoveAll(g => g == null);
                        Print("Spawned cars removed.");
                        break;
                    case "cash":
                        if (Wallet.Instance != null) { int n = arg == "" ? 1000 : int.Parse(arg); if (n >= 0) Wallet.Instance.Add(n, "job.mission"); else Wallet.Instance.Take(-n); Print("NSG Cash " + (n >= 0 ? "+" : "") + n); }
                        break;
                    case "heal":
                        if (player != null)
                        {
                            var h = player.GetComponentInChildren<Health>(); if (h != null) h.SetCurrent(h.Max);
                            var needs = player.GetComponentInChildren<SurvivalNeeds>(); if (needs != null) needs.SetValues(100f, 100f);
                            Print("Health, food and water full.");
                        }
                        break;
                    case "god": god = !god; Print("God mode " + (god ? "ON" : "OFF")); break;
                    case "stamina": endless = !endless; Print("Endless stamina " + (endless ? "ON" : "OFF")); break;
                    case "weapons":
                    {
                        var w = player != null ? player.GetComponentInChildren<WeaponLoadout>() : FindFirstObjectByType<WeaponLoadout>();
                        if (w != null) { w.GiveEverything(); Print("All weapons and ammo."); }
                        break;
                    }
                    case "time":
                        if (TimeOfDay.Instance != null) { TimeOfDay.Instance.SetTime(float.Parse(arg, System.Globalization.CultureInfo.InvariantCulture)); Print("Time " + arg + ":00"); }
                        break;
                    case "weather":
                        if (WeatherController.Instance != null && System.Enum.TryParse(arg, true, out WeatherType wt)) { WeatherController.Instance.SetWeather(wt); Print("Weather " + wt); }
                        else Print("weather clear|cloudy|drizzle|rain|storm");
                        break;
                    case "bandits":
                        if (BanditGangs.Instance != null) { BanditGangs.Instance.Spawn(); Print("Bandits are coming."); } else Print("No bandits in this scene.");
                        break;
                    case "katanyama":
                        if (KatanyamaPatrols.Instance != null) { bool on = arg != "off"; KatanyamaPatrols.Instance.Deploy(on); Print("Katanyama " + (on ? "deployed" : "withdrawn")); }
                        break;
                    case "allies":
                    {
                        var c = FindFirstObjectByType<CallAllies>(); if (c != null) { c.Call(); Print("Calling Omari and Jeanbeck."); }
                        break;
                    }
                    case "alarm": StoryCommands.Run("alarm"); Print("Town alarm raised."); break;
                    case "calm": StoryCommands.Run("calm"); Print("Town calmed."); break;
                    case "slowmo":
                    {
                        float t = arg == "" ? (Time.timeScale < 1f ? 1f : 0.3f) : float.Parse(arg, System.Globalization.CultureInfo.InvariantCulture);
                        Time.timeScale = Mathf.Clamp(t, 0.05f, 4f); Time.fixedDeltaTime = 0.02f * Time.timeScale; Print("Game speed x" + Time.timeScale);
                        break;
                    }
                    case "tp":
                        if (player != null && a.Length >= 3)
                        {
                            float x = float.Parse(a[1], System.Globalization.CultureInfo.InvariantCulture), z = float.Parse(a[2], System.Globalization.CultureInfo.InvariantCulture);
                            float y = Physics.Raycast(new Vector3(x, 200f, z), Vector3.down, out RaycastHit hit, 400f, ~0, QueryTriggerInteraction.Ignore) ? hit.point.y + 0.1f : player.transform.position.y;
                            var cc = player.GetComponent<CharacterController>(); if (cc != null) cc.enabled = false;
                            player.transform.position = new Vector3(x, y, z);
                            if (cc != null) cc.enabled = true;
                            Print($"Teleported to {x} {z}");
                        }
                        break;
                    case "where":
                        if (player != null) Print($"You are at {player.transform.position.x:0} {player.transform.position.z:0}");
                        break;
                    case "montage": SetOpen(false, false); StartCoroutine(OpeningMontage.PlayMontage()); break;
                    case "coldopen": SetOpen(false, false); StartCoroutine(ColdOpen.Play()); break;
                    default: Print("Unknown code. Type 'help'."); break;
                }
            }
            catch (System.Exception e) { Print("Error: " + e.Message); }
        }

        private void SpawnCar(string name, GameObject player, bool enter)
        {
            var list = cars.Where(c => c != null).ToList();
            if (list.Count == 0) { Print("No cars set up. Run KivuVita > 14 in the editor."); return; }
            GameObject prefab = name == "" ? list[0] : list.FirstOrDefault(c => Short(c) == name.ToLowerInvariant()) ?? list.FirstOrDefault(c => Short(c).Contains(name.ToLowerInvariant()));
            if (prefab == null) { Print("No car called '" + name + "'. Type 'car' for the list."); return; }
            var car = Spawn(prefab, player, 6f, 0f);
            if (car == null) return;
            if (enter)
            {
                var ctrl = car.GetComponent<CarController>();
                var motor = player != null ? player.GetComponent<PlayerMotor>() : null;
                if (ctrl != null && motor != null) { SetOpen(false, false); ctrl.DriveNow(motor); }
            }
            Print(Short(prefab) + (enter ? ": drive!" : " parked in front of you. Look at it and press E."));
        }

        private GameObject Spawn(GameObject prefab, GameObject player, float ahead, float side)
        {
            if (player == null) return null;
            Transform p = player.transform;
            Vector3 fwd = Vector3.ProjectOnPlane(Camera.main != null ? Camera.main.transform.forward : p.forward, Vector3.up).normalized;
            if (fwd.sqrMagnitude < 0.01f) fwd = p.forward;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Quaternion rot = Quaternion.LookRotation(Vector3.Cross(fwd, Vector3.up));   // side-on, easy to look at
            // Find a free spot on the ground: never on a roof or on top of another car; step further out if blocked.
            Vector3 at = Vector3.zero; bool found = false;
            for (int i = 0; i < 12 && !found; i++)
            {
                Vector3 c = p.position + fwd * (ahead + i * 2.5f) + right * side;
                if (!Physics.Raycast(c + Vector3.up * 2.5f, Vector3.down, out RaycastHit hit, 8f, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (hit.point.y > p.position.y + 1.2f || hit.collider.attachedRigidbody != null) continue;     // roof or another car
                if (Physics.CheckBox(hit.point + Vector3.up * 1.1f, new Vector3(1.1f, 0.8f, 2.5f), rot, ~0, QueryTriggerInteraction.Ignore)) continue;
                at = hit.point; found = true;
            }
            if (!found) { Print("No free space here for a car. Try a more open spot."); return null; }
            var go = Instantiate(prefab, at + Vector3.up * 0.3f, rot);
            spawned.Add(go);
            return go;
        }

        private static string Short(GameObject car)
        {
            string n = car.name.Replace("Car_", "").ToLowerInvariant();
            return n == "drivable" ? "desoto" : n == "sports" ? "carrera" : n;
        }

        private void Print(string s)
        {
            output.Add(s);
            while (output.Count > 9) output.RemoveAt(0);
            Redraw();
        }

        // ------------------------------------------------------------------ UI

        private void BuildUi()
        {
            var go = new GameObject("CheatConsole_UI");
            go.transform.SetParent(transform, false);
            canvas = go.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 900;
            var scaler = go.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 1f;
            var bg = new GameObject("Panel").AddComponent<Image>();
            bg.transform.SetParent(go.transform, false);
            bg.color = new Color(0f, 0f, 0f, 0.78f);
            var r = bg.rectTransform; r.anchorMin = new Vector2(0f, 1f); r.anchorMax = new Vector2(0.62f, 1f); r.pivot = new Vector2(0f, 1f);
            r.anchoredPosition = new Vector2(20f, -20f); r.sizeDelta = new Vector2(0f, 420f);
            text = new GameObject("Text").AddComponent<TextMeshProUGUI>();
            text.transform.SetParent(bg.transform, false);
            text.fontSize = 24; text.color = new Color(0.96f, 0.96f, 0.96f); text.richText = true;
            text.textWrappingMode = TextWrappingModes.Normal;
            var tr = text.rectTransform; tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = new Vector2(16f, 12f); tr.offsetMax = new Vector2(-16f, -12f);
            canvas.enabled = false;
        }

        private void Redraw()
        {
            if (text == null || !IsOpen) return;
            var sb = new System.Text.StringBuilder();
            sb.Append("<color=#D11218><b>CHEATS</b></color>\n");
            foreach (string o in output) sb.Append(o).Append('\n');
            if (padMode)
            {
                sb.Append("\n<color=#999>D-pad choose, A run, B close</color>\n");
                for (int i = -2; i <= 2; i++)
                {
                    string p = PadPresets[(padIndex + i + PadPresets.Length) % PadPresets.Length];
                    sb.Append(i == 0 ? "<color=#D11218>> " + p + "</color>\n" : "   " + p + "\n");
                }
            }
            else sb.Append("\n<color=#D11218>> </color>").Append(line).Append(Time.unscaledTime % 1f < 0.5f ? "_" : " ");
            text.text = sb.ToString();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => IsOpen = false;
    }
}

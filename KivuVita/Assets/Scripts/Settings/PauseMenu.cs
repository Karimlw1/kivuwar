using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using KivuVita.Localization;
using KivuVita.Player;

namespace KivuVita.Settings
{
    /// <summary>
    /// Esc (controller: Start) = pause. Resume, save, load, settings, quit.
    /// Settings has four tabs (graphics, sound, controls, game); every value is changed with the arrows
    /// (mouse, keyboard or d-pad). Controls also lets you change the keys and controller buttons.
    /// </summary>
    public class PauseMenu : MonoBehaviour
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

        private PlayerInputReader input;
        private GameObject root, mainPage, settingsPage;
        private RectTransform list;
        private TextMeshProUGUI hint;
        private GameSettings.Tab tab = GameSettings.Tab.Graphics;
        private readonly List<Button> tabButtons = new List<Button>();
        private bool open, uiBefore, rebinding;
        private float timeScaleBefore = 1f;
        private InputActionRebindingExtensions.RebindingOperation rebind;
        private static readonly Color Panel = new Color(0.05f, 0.06f, 0.07f, 0.92f), Btn = new Color(1f, 1f, 1f, 0.08f), Accent = new Color(0.82f, 0.07f, 0.09f);

        public static bool IsOpen { get; private set; }

        private void Awake()
        {
            input = FindFirstObjectByType<PlayerInputReader>();
            PlayerInputReader.PauseMenuOwnsEscape = true;
            if (FindFirstObjectByType<EventSystem>() == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
            Build();
            root.SetActive(false);
        }

        private void OnDestroy() { PlayerInputReader.PauseMenuOwnsEscape = false; IsOpen = false; }

        private void Update()
        {
            bool esc = (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) ||
                       (Gamepad.current != null && (Gamepad.current.startButton.wasPressedThisFrame || (open && Gamepad.current.buttonEast.wasPressedThisFrame)));
            bool otherMenu = uiBefore || Economy.VendorShop.IsOpen || KivuVita.DebugTools.CheatConsole.Busy;
            uiBefore = input != null && input.UiMode && !open;
            if (open && EventSystem.current != null && EventSystem.current.currentSelectedGameObject == null && Gamepad.current != null &&
                Gamepad.current.dpad.ReadValue().sqrMagnitude + Gamepad.current.leftStick.ReadValue().sqrMagnitude > 0.2f)
                Select((settingsPage.activeSelf ? settingsPage : mainPage).GetComponentInChildren<Button>());
            if (!esc || rebinding) return;
            if (!open) { if (!otherMenu) Open(); return; }
            if (settingsPage.activeSelf) ShowMain(); else Close();
        }

        private void Open()
        {
            open = IsOpen = true;
            timeScaleBefore = Time.timeScale;
            Time.timeScale = 0f;
            AudioListener.pause = true;
            if (input != null) input.SetUiMode(true);
            root.SetActive(true);
            ShowMain();
        }

        public void Close()
        {
            open = IsOpen = false;
            Time.timeScale = timeScaleBefore <= 0f ? 1f : timeScaleBefore;
            AudioListener.pause = false;
            root.SetActive(false);
            if (input != null) input.SetUiMode(false);
            PlayerPrefs.Save();
        }

        // ------------------------------------------------------------------ pages

        private void ShowMain()
        {
            mainPage.SetActive(true); settingsPage.SetActive(false);
            Select(mainPage.GetComponentInChildren<Button>());
        }

        private void ShowSettings(GameSettings.Tab t)
        {
            tab = t;
            mainPage.SetActive(false); settingsPage.SetActive(true);
            for (int i = 0; i < tabButtons.Count; i++)
                tabButtons[i].GetComponentInChildren<TextMeshProUGUI>().color = i == (int)t ? Accent : Color.white;
            foreach (Transform c in list) Destroy(c.gameObject);
            Button first = null;
            foreach (GameSettings.Entry e in GameSettings.All)
            {
                if (e.tab != t) continue;
                Button b = ValueRow(e);
                if (first == null) first = b;
            }
            if (t == GameSettings.Tab.Controls && input != null)
            {
                Header(Loc.Get("set.keys") + "        " + Loc.Get("set.keyboard") + "        " + Loc.Get("set.controller"));
                foreach (var (key, action) in input.Rebindable) BindRow(key, action);
                Header(Loc.Get("set.fixed_keys"));
            }
            var reset = Row(); MakeButton(reset, Loc.Get("set.reset"), 0f, 1f, () => { GameSettings.ResetAll(); ShowSettings(tab); });
            hint.text = Loc.Get("set.hint");
            Select(first != null ? first : tabButtons[(int)t]);
        }

        private static void Select(Selectable s) { if (s != null && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(s.gameObject); }

        // ------------------------------------------------------------------ rows

        private Button ValueRow(GameSettings.Entry e)
        {
            RectTransform r = Row();
            Label(r, Loc.Get("set." + e.key), 0f, 0.45f, TextAlignmentOptions.Left);
            TextMeshProUGUI value = Label(r, "", 0.55f, 0.88f, TextAlignmentOptions.Center);
            value.color = Accent;
            void Show() { string[] c = e.choices(); value.text = c.Length > 0 ? c[Mathf.Clamp(e.Value, 0, c.Length - 1)] : "-"; }
            Show();
            Button left = MakeButton(r, "<", 0.47f, 0.55f, () => { int n = e.choices().Length; if (n > 0) { e.Value = (e.Value - 1 + n) % n; Show(); } });
            MakeButton(r, ">", 0.88f, 0.96f, () => { int n = e.choices().Length; if (n > 0) { e.Value = (e.Value + 1) % n; Show(); } });
            return left;
        }

        private void BindRow(string key, InputAction action)
        {
            RectTransform r = Row();
            Label(r, Loc.Get(key), 0f, 0.4f, TextAlignmentOptions.Left);
            BindButton(r, action, false, 0.42f, 0.68f);
            BindButton(r, action, true, 0.70f, 0.96f);
        }

        private void BindButton(RectTransform r, InputAction action, bool pad, float x0, float x1)
        {
            int index = -1;
            for (int i = 0; i < action.bindings.Count; i++)
            {
                string path = action.bindings[i].effectivePath ?? "";
                bool isPad = path.StartsWith("<Gamepad>");
                if (!action.bindings[i].isComposite && !action.bindings[i].isPartOfComposite && isPad == pad) { index = i; break; }
            }
            if (index < 0) { Label(r, "-", x0, x1, TextAlignmentOptions.Center); return; }
            Button b = null;
            b = MakeButton(r, Human(action, index), x0, x1, () =>
            {
                if (rebinding) return;
                rebinding = true;
                b.GetComponentInChildren<TextMeshProUGUI>().text = Loc.Get("set.press_key");
                action.Disable();
                rebind = action.PerformInteractiveRebinding(index)
                    .WithControlsExcluding("<Mouse>/position").WithControlsExcluding("<Mouse>/delta")
                    .WithControlsExcluding(pad ? "<Keyboard>" : "<Gamepad>")
                    .WithCancelingThrough("<Keyboard>/escape")
                    .OnMatchWaitForAnother(0.1f)
                    .OnComplete(op => Finish()).OnCancel(op => Finish())
                    .Start();
                void Finish()
                {
                    rebind?.Dispose(); rebind = null;
                    action.Enable();
                    input.SaveBindings();
                    b.GetComponentInChildren<TextMeshProUGUI>().text = Human(action, index);
                    rebinding = false;
                }
            });
        }

        private static string Human(InputAction a, int i) =>
            InputControlPath.ToHumanReadableString(a.bindings[i].effectivePath, InputControlPath.HumanReadableStringOptions.OmitDevice);

        private void Header(string text)
        {
            RectTransform r = Row();
            var t = Label(r, text, 0f, 1f, TextAlignmentOptions.Left);
            t.fontSize = 20f; t.color = new Color(1f, 1f, 1f, 0.55f);
        }

        private RectTransform Row()
        {
            var go = new GameObject("Row", typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(list, false);
            go.GetComponent<LayoutElement>().preferredHeight = 42f;
            return (RectTransform)go.transform;
        }

        // ------------------------------------------------------------------ building

        private void Build()
        {
            root = new GameObject("Pause_UI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 150;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            Image dim = Box(root.transform, "Dim", new Color(0f, 0f, 0f, 0.55f));
            Stretch(dim.rectTransform, 0f, 0f, 1f, 1f);

            // Main page.
            mainPage = Box(root.transform, "Main", Panel).gameObject;
            Stretch((RectTransform)mainPage.transform, 0.06f, 0.2f, 0.3f, 0.8f);
            var title = Label((RectTransform)mainPage.transform, "NSG 1: KIVU", 0.08f, 0.92f, TextAlignmentOptions.Left);
            Place(title.rectTransform, 0.84f, 0.96f); title.fontSize = 40f; title.fontStyle = FontStyles.Bold;
            string[] keys = { "pause.resume", "pause.save", "pause.load", "pause.settings", "pause.quit" };
            System.Action[] acts =
            {
                Close,
                () => { if (Saving.SaveManager.Instance != null) Saving.SaveManager.Instance.Save(true); Close(); },
                () => { Close(); if (Saving.SaveManager.Instance != null && Saving.SaveManager.HasSave) Saving.SaveManager.Instance.LoadGame(); },
                () => ShowSettings(tab),
                () => { PlayerPrefs.Save();
#if UNITY_EDITOR
                    UnityEditor.EditorApplication.isPlaying = false;
#else
                    Application.Quit();
#endif
                },
            };
            for (int i = 0; i < keys.Length; i++)
            {
                Button b = MakeButton((RectTransform)mainPage.transform, Loc.Get(keys[i]), 0.08f, 0.92f, acts[i]);
                Place((RectTransform)b.transform, 0.66f - i * 0.13f, 0.77f - i * 0.13f);
            }

            // Settings page: tabs on top, the list below, a hint at the bottom.
            settingsPage = Box(root.transform, "Settings", Panel).gameObject;
            Stretch((RectTransform)settingsPage.transform, 0.18f, 0.06f, 0.82f, 0.94f);
            var sp = (RectTransform)settingsPage.transform;
            string[] tabs = { "set.tab.graphics", "set.tab.audio", "set.tab.controls", "set.tab.game" };
            for (int i = 0; i < tabs.Length; i++)
            {
                int t = i;
                Button b = MakeButton(sp, Loc.Get(tabs[i]), 0.03f + i * 0.2f, 0.21f + i * 0.2f, () => ShowSettings((GameSettings.Tab)t));
                Place((RectTransform)b.transform, 0.91f, 0.97f);
                tabButtons.Add(b);
            }
            Button back = MakeButton(sp, Loc.Get("set.back"), 0.83f, 0.97f, ShowMain);
            Place((RectTransform)back.transform, 0.91f, 0.97f);

            // Scrolling list.
            var view = new GameObject("View", typeof(RectTransform), typeof(RectMask2D), typeof(ScrollRect));
            view.transform.SetParent(sp, false);
            Stretch((RectTransform)view.transform, 0.03f, 0.08f, 0.97f, 0.88f);
            var content = new GameObject("List", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            content.transform.SetParent(view.transform, false);
            list = (RectTransform)content.transform;
            list.anchorMin = new Vector2(0f, 1f); list.anchorMax = new Vector2(1f, 1f); list.pivot = new Vector2(0.5f, 1f);
            list.offsetMin = list.offsetMax = Vector2.zero;
            var vl = content.GetComponent<VerticalLayoutGroup>();
            vl.spacing = 4f; vl.childForceExpandHeight = false; vl.childControlHeight = true; vl.childControlWidth = true;
            content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = view.GetComponent<ScrollRect>();
            scroll.content = list; scroll.horizontal = false; scroll.scrollSensitivity = 30f;
            scroll.movementType = ScrollRect.MovementType.Clamped;

            hint = Label(sp, "", 0.03f, 0.97f, TextAlignmentOptions.Left);
            Place(hint.rectTransform, 0.01f, 0.07f); hint.fontSize = 18f; hint.color = new Color(1f, 1f, 1f, 0.6f);
            settingsPage.SetActive(false);
        }

        private static Image Box(Transform parent, string name, Color c)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>(); img.color = c;
            return img;
        }

        private static void Stretch(RectTransform r, float x0, float y0, float x1, float y1)
        {
            r.anchorMin = new Vector2(x0, y0); r.anchorMax = new Vector2(x1, y1); r.offsetMin = r.offsetMax = Vector2.zero;
        }

        private static void Place(RectTransform r, float y0, float y1)
        {
            r.anchorMin = new Vector2(r.anchorMin.x, y0); r.anchorMax = new Vector2(r.anchorMax.x, y1); r.offsetMin = r.offsetMax = Vector2.zero;
        }

        private static TextMeshProUGUI Label(RectTransform parent, string text, float x0, float x1, TextAlignmentOptions align)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            Stretch((RectTransform)go.transform, x0, 0f, x1, 1f);
            var t = go.GetComponent<TextMeshProUGUI>();
            t.text = text; t.fontSize = 24f; t.alignment = align; t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            return t;
        }

        private static Button MakeButton(RectTransform parent, string text, float x0, float x1, System.Action onClick)
        {
            Image img = Box(parent, "Button", Btn);
            Stretch(img.rectTransform, x0, 0.08f, x1, 0.92f);
            img.color = Color.white;
            var b = img.gameObject.AddComponent<Button>();
            var colors = b.colors;
            // Clear which one is selected: the controller and keyboard move an orange highlight.
            colors.normalColor = new Color(1f, 1f, 1f, 0.08f);
            colors.highlightedColor = new Color(0.82f, 0.07f, 0.09f, 0.45f);
            colors.selectedColor = new Color(0.82f, 0.07f, 0.09f, 0.9f);
            colors.pressedColor = new Color(1f, 1f, 1f, 0.5f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.05f;
            b.colors = colors;
            b.onClick.AddListener(() => onClick());
            Label(img.rectTransform, text, 0f, 1f, TextAlignmentOptions.Center);
            return b;
        }
    }
}

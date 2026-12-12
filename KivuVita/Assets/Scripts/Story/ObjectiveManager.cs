using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using KivuVita.Localization;

namespace KivuVita.Story
{
    /// <summary>
    /// The current goal ("Go back home"), shown top-left. When it has a target, a small marker with the distance
    /// shows where it is for a few seconds after it appears, and again while J (gamepad: d-pad down) is held.
    /// The map shows it too. Text comes from the localization key "obj.&lt;id&gt;".
    /// </summary>
    public class ObjectiveManager : MonoBehaviour
    {
        private static ObjectiveManager instance;
        public static ObjectiveManager Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = FindFirstObjectByType<ObjectiveManager>();
                    if (instance == null) instance = new GameObject("Objectives").AddComponent<ObjectiveManager>();
                }
                return instance;
            }
        }

        public string CurrentId { get; private set; }
        public string TargetName { get; private set; }
        public bool HasTarget => target != null || hasFixedTarget;
        public Vector3 TargetPosition => target != null ? target.position : fixedTarget;

        private Transform target;
        private Vector3 fixedTarget;
        private bool hasFixedTarget;
        private float shownAt = -99f, markerUntil = -99f, completedAt = -99f;
        private string completedText;

        private CanvasGroup panel;
        private TMP_Text header, body;
        private RectTransform marker;
        private TMP_Text markerText;
        private Camera cam;
        private Transform player;

        private void Awake()
        {
            if (instance != null && instance != this) { Destroy(gameObject); return; }
            instance = this;
            Build();
            Loc.LanguageChanged += Refresh;
        }

        private void OnDestroy()
        {
            Loc.LanguageChanged -= Refresh;
            if (instance == this) instance = null;
        }

        // ------------------------------------------------------------------ API

        /// <summary>New objective. targetName: a scene object the marker points at (optional).</summary>
        public void Set(string id, string targetName = null)
        {
            CurrentId = id;
            TargetName = targetName;
            target = null; hasFixedTarget = false;
            if (!string.IsNullOrEmpty(targetName))
            {
                GameObject g = GameObject.Find(targetName);
                if (g != null) target = g.transform;
            }
            completedText = null;
            shownAt = Time.unscaledTime;
            markerUntil = Time.unscaledTime + 7f;
            KivuVita.Audio.GameSounds.Paper();
            Refresh();
        }

        public void SetTarget(Vector3 position)
        {
            target = null; fixedTarget = position; hasFixedTarget = true;
            markerUntil = Time.unscaledTime + 7f;
        }

        /// <summary>Finish the objective (only if it is the current one; empty id = whatever is current).</summary>
        public void Complete(string id = null)
        {
            if (string.IsNullOrEmpty(CurrentId) || (!string.IsNullOrEmpty(id) && id != CurrentId)) return;
            StoryFlags.Set("done:" + CurrentId);
            completedText = Loc.Get("obj." + CurrentId);
            completedAt = Time.unscaledTime;
            CurrentId = null; target = null; hasFixedTarget = false;
            Refresh();
        }

        public bool IsCurrent(string id) => !string.IsNullOrEmpty(CurrentId) && CurrentId == id;

        // ------------------------------------------------------------------ UI

        private void Update()
        {
            float now = Time.unscaledTime;
            float a;
            if (completedText != null)
            {
                float age = now - completedAt;
                a = Mathf.Clamp01(1f - (age - 2f) / 0.8f);
                if (age > 2.8f) { completedText = null; Refresh(); }
            }
            else a = string.IsNullOrEmpty(CurrentId) ? 0f : 1f;
            if (KivuVita.Dialogue.DialogueRunner.InCinematic) a = 0f;
            panel.alpha = Mathf.MoveTowards(panel.alpha, a, Time.unscaledDeltaTime * 3f);
            float pulse = now - shownAt < 1.2f ? 1f + 0.08f * Mathf.Sin((now - shownAt) * 12f) * (1f - (now - shownAt) / 1.2f) : 1f;
            panel.transform.localScale = Vector3.one * pulse;
            UpdateMarker(now);
        }

        private void UpdateMarker(float now)
        {
            bool hold = (Keyboard.current != null && Keyboard.current.jKey.isPressed) ||
                        (Gamepad.current != null && Gamepad.current.dpad.down.isPressed);
            bool show = HasTarget && (hold || now < markerUntil) && !string.IsNullOrEmpty(CurrentId) && !KivuVita.Dialogue.DialogueRunner.InCinematic;
            if (cam == null) cam = Camera.main;
            if (player == null) { GameObject p = GameObject.FindWithTag("Player"); if (p != null) player = p.transform; }
            if (!show || cam == null) { marker.gameObject.SetActive(false); return; }
            marker.gameObject.SetActive(true);

            Vector3 world = TargetPosition + Vector3.up * 1.6f;
            Vector3 sp = cam.WorldToScreenPoint(world);
            var canvasRect = (RectTransform)marker.parent;
            float scale = canvasRect.rect.width / Screen.width;
            Vector2 centre = new Vector2(Screen.width, Screen.height) / 2f;
            Vector2 p2 = new Vector2(sp.x, sp.y);
            if (sp.z < 0f) p2 = centre - (p2 - centre) * 1000f;          // behind: push to the edge, opposite side
            Vector2 margin = new Vector2(70f, 70f) / scale;
            p2.x = Mathf.Clamp(p2.x, margin.x, Screen.width - margin.x);
            p2.y = Mathf.Clamp(p2.y, margin.y, Screen.height - margin.y);
            marker.anchoredPosition = (p2 - centre) * scale;
            float d = player != null ? Vector3.Distance(player.position, TargetPosition) : 0f;
            markerText.text = Mathf.RoundToInt(d) + " m";
        }

        private void Refresh()
        {
            if (body == null) return;
            header.text = Loc.Get("obj.header");
            if (completedText != null) body.text = "<s>" + completedText + "</s>";
            else body.text = string.IsNullOrEmpty(CurrentId) ? "" : Loc.Get("obj." + CurrentId);
        }

        private void Build()
        {
            var canvasGo = new GameObject("Objective_Canvas", typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var p = new GameObject("Objective", typeof(RectTransform), typeof(CanvasGroup));
            p.transform.SetParent(canvasGo.transform, false);
            var pr = (RectTransform)p.transform;
            pr.anchorMin = pr.anchorMax = pr.pivot = new Vector2(0f, 1f);
            pr.anchoredPosition = new Vector2(48f, -40f);
            pr.sizeDelta = new Vector2(620f, 90f);
            panel = p.GetComponent<CanvasGroup>();
            panel.alpha = 0f;
            header = Text(p.transform, "Header", 20f, new Color(0.82f, 0.07f, 0.09f), FontStyles.Bold | FontStyles.UpperCase, new Vector2(0f, 0f));
            body = Text(p.transform, "Body", 30f, Color.white, FontStyles.Normal, new Vector2(0f, -28f));

            var m = new GameObject("Objective_Marker", typeof(RectTransform));
            m.transform.SetParent(canvasGo.transform, false);
            marker = (RectTransform)m.transform;
            marker.sizeDelta = new Vector2(80f, 60f);
            var diamond = new GameObject("Diamond", typeof(RectTransform), typeof(Image));
            diamond.transform.SetParent(marker, false);
            var dr = (RectTransform)diamond.transform;
            dr.sizeDelta = new Vector2(16f, 16f);
            dr.anchoredPosition = new Vector2(0f, 10f);
            dr.localEulerAngles = new Vector3(0f, 0f, 45f);
            diamond.GetComponent<Image>().color = new Color(0.82f, 0.07f, 0.09f, 0.9f);
            markerText = Text(marker, "Distance", 20f, new Color(1f, 1f, 1f, 0.85f), FontStyles.Bold, new Vector2(-40f, -8f));
            markerText.alignment = TextAlignmentOptions.Center;
            ((RectTransform)markerText.transform).sizeDelta = new Vector2(80f, 26f);
            ((RectTransform)markerText.transform).anchorMin = ((RectTransform)markerText.transform).anchorMax = new Vector2(0.5f, 0.5f);
            m.SetActive(false);
            Refresh();
        }

        private static TMP_Text Text(Transform parent, string name, float size, Color c, FontStyles style, Vector2 pos)
        {
            var g = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            g.transform.SetParent(parent, false);
            var r = (RectTransform)g.transform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 1f);
            r.anchoredPosition = pos;
            r.sizeDelta = new Vector2(620f, 40f);
            var t = g.GetComponent<TextMeshProUGUI>();
            t.fontSize = size; t.color = c; t.fontStyle = style;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.outlineWidth = 0.18f; t.outlineColor = new Color32(0, 0, 0, 200);
            t.raycastTarget = false;
            return t;
        }
    }
}

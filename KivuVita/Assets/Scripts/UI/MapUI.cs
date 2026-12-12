using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using KivuVita.Localization;
using KivuVita.Player;

namespace KivuVita.UI
{
    /// <summary>
    /// Lwano's paper map of the area (M key, or right on the gamepad d-pad). The map picture is made in the
    /// editor from a top-down view of the level (KivuVita > 6). The game keeps running while it is open,
    /// like holding a real map. An arrow shows where Lwano is and which way he faces.
    /// </summary>
    public class MapUI : MonoBehaviour
    {
        [Serializable]
        public struct Label
        {
            public string key;
            public Vector2 world;   // x, z
        }

        [SerializeField] private PlayerInputReader input;
        [SerializeField] private Transform player;
        [SerializeField] private Texture2D mapTexture;
        [Tooltip("World area shown on the map: x = min X, y = min Z, z = size (square).")]
        [SerializeField] private Vector3 worldArea = new Vector3(-95f, -103f, 190f);
        [SerializeField] private bool showPlayerArrow = true;
        [SerializeField] private Label[] labels = new Label[0];

        private GameObject root;
        private RectTransform mapRect;
        private RectTransform arrow;
        private RectTransform objectiveDot;
        private TMP_Text title;
        private TMP_Text hint;
        private TMP_Text[] labelTexts;
        private bool isOpen;

        public bool IsOpen => isOpen;

        private void Awake()
        {
            Build();
            root.SetActive(false);
        }

        private void OnEnable() => Loc.LanguageChanged += RefreshText;
        private void OnDisable() => Loc.LanguageChanged -= RefreshText;

        private void Update()
        {
            if (input == null) return;
            if (isOpen && (input.MapTogglePressed || input.BackPressed)) SetOpen(false);
            else if (!isOpen && input.MapTogglePressed && input.GameplayEnabled) SetOpen(true);
            if (isOpen) UpdateArrow();
        }

        public void SetOpen(bool open)
        {
            isOpen = open;
            root.SetActive(open);
            KivuVita.Audio.GameSounds.Paper();
            if (open) { RefreshText(); UpdateArrow(); }
        }

        private Vector2 MapPoint(Vector2 world)
        {
            Vector2 n = new Vector2((world.x - worldArea.x) / worldArea.z, (world.y - worldArea.y) / worldArea.z);
            Vector2 size = mapRect.rect.size;
            return new Vector2((n.x - 0.5f) * size.x, (n.y - 0.5f) * size.y);
        }

        private void UpdateArrow()
        {
            if (arrow == null || player == null) return;
            arrow.gameObject.SetActive(showPlayerArrow);
            arrow.anchoredPosition = MapPoint(new Vector2(player.position.x, player.position.z));
            arrow.localEulerAngles = new Vector3(0f, 0f, -player.eulerAngles.y);
            if (objectiveDot != null)
            {
                var obj = KivuVita.Story.ObjectiveManager.Instance;
                bool has = obj.HasTarget && !string.IsNullOrEmpty(obj.CurrentId);
                objectiveDot.gameObject.SetActive(has);
                if (has)
                {
                    objectiveDot.anchoredPosition = MapPoint(new Vector2(obj.TargetPosition.x, obj.TargetPosition.z));
                    objectiveDot.localScale = Vector3.one * (1f + 0.15f * Mathf.Sin(Time.unscaledTime * 5f));
                }
            }
        }

        private void RefreshText()
        {
            if (title != null) title.text = Loc.Get("map.title");
            if (hint != null) hint.text = Loc.Get("map.hint");
            for (int i = 0; labelTexts != null && i < labelTexts.Length; i++) labelTexts[i].text = Loc.Get(labels[i].key);
        }

        // ------------------------------------------------------------------ layout (built in code, no prefab)

        private void Build()
        {
            root = new GameObject("Map_Canvas");
            root.transform.SetParent(transform, false);
            Canvas canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40;
            CanvasScaler scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;

            Image dim = NewImage("Dim", root.transform, new Color(0f, 0f, 0f, 0.55f));
            Stretch(dim.rectTransform);

            Image paper = NewImage("Paper", root.transform, new Color(0.93f, 0.93f, 0.93f, 1f));
            paper.rectTransform.sizeDelta = new Vector2(940f, 1000f);
            paper.rectTransform.anchoredPosition = Vector2.zero;

            var mapGo = new GameObject("Map", typeof(RectTransform), typeof(RawImage));
            mapGo.transform.SetParent(paper.transform, false);
            mapRect = (RectTransform)mapGo.transform;
            mapRect.sizeDelta = new Vector2(880f, 880f);
            mapRect.anchoredPosition = new Vector2(0f, -30f);
            RawImage raw = mapGo.GetComponent<RawImage>();
            raw.texture = mapTexture;
            raw.color = mapTexture != null ? Color.white : new Color(0.6f, 0.6f, 0.6f);

            title = NewText("Title", paper.transform, 40, FontStyles.Bold, new Color(0.05f, 0.05f, 0.05f));
            title.rectTransform.anchoredPosition = new Vector2(0f, 465f);
            title.rectTransform.sizeDelta = new Vector2(880f, 50f);

            hint = NewText("Hint", root.transform, 22, FontStyles.Normal, new Color(0.96f, 0.96f, 0.96f));
            hint.rectTransform.anchoredPosition = new Vector2(0f, -525f);
            hint.rectTransform.sizeDelta = new Vector2(900f, 40f);

            labelTexts = new TMP_Text[labels.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                TMP_Text t = NewText("Label_" + labels[i].key, mapRect, 22, FontStyles.Bold | FontStyles.Italic, new Color(0.05f, 0.05f, 0.05f));
                t.rectTransform.sizeDelta = new Vector2(220f, 30f);
                t.rectTransform.anchoredPosition = MapPointUnscaled(labels[i].world);
                labelTexts[i] = t;
            }

            // The current objective: a red circle drawn in pencil.
            var dotGo = new GameObject("Objective", typeof(RectTransform), typeof(Image));
            dotGo.transform.SetParent(mapRect, false);
            objectiveDot = (RectTransform)dotGo.transform;
            objectiveDot.sizeDelta = new Vector2(34f, 34f);
            Image dotImage = dotGo.GetComponent<Image>();
            dotImage.sprite = null;   // plain square dot (the built-in Knob sprite is not available in Unity 6 player builds)
            dotImage.color = new Color(0.8f, 0.1f, 0.05f, 0.55f);
            dotGo.SetActive(false);

            var arrowGo = new GameObject("You_Are_Here", typeof(RectTransform), typeof(Image));
            arrowGo.transform.SetParent(mapRect, false);
            arrow = (RectTransform)arrowGo.transform;
            arrow.sizeDelta = new Vector2(30f, 30f);
            Image arrowImage = arrowGo.GetComponent<Image>();
            arrowImage.sprite = ArrowSprite();
            arrowImage.color = new Color(0.75f, 0.08f, 0.05f);
        }

        /// <summary>Label positions before layout (uses the fixed map size).</summary>
        private Vector2 MapPointUnscaled(Vector2 world)
        {
            Vector2 n = new Vector2((world.x - worldArea.x) / worldArea.z, (world.y - worldArea.y) / worldArea.z);
            return new Vector2((n.x - 0.5f) * 880f, (n.y - 0.5f) * 880f);
        }

        private static Image NewImage(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            Image img = go.GetComponent<Image>();
            img.color = color;
            return img;
        }

        private static TMP_Text NewText(string name, Transform parent, float size, FontStyles style, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<TextMeshProUGUI>();
            t.fontSize = size;
            t.fontStyle = style;
            t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
            return t;
        }

        private static void Stretch(RectTransform r)
        {
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = Vector2.zero;
            r.offsetMax = Vector2.zero;
        }

        /// <summary>A small arrow pointing up (north on the map), drawn in code.</summary>
        private static Sprite ArrowSprite()
        {
            const int s = 64;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            var px = new Color32[s * s];
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float u = (x + 0.5f) / s - 0.5f, v = (y + 0.5f) / s;
                    float half = (1f - v) * 0.42f;                       // wide at the bottom, point at the top
                    bool inside = v > 0.05f && Mathf.Abs(u) < half && !(v < 0.32f && Mathf.Abs(u) < (0.32f - v) * 1.1f);
                    px[y * s + x] = inside ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
                }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f));
        }
    }
}

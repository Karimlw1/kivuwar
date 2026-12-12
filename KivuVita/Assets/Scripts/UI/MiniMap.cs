using System.Linq;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using KivuVita.Combat;
using KivuVita.Dialogue;
using KivuVita.Story;
using KivuVita.World;

namespace KivuVita.UI
{
    /// <summary>
    /// Round map in the top-right corner (above the NSG Cash): a top-down view that turns with the camera,
    /// Lwano's arrow in the middle. During a mission it shows the Katanyama and what they can see (cones),
    /// coloured by how close they are to spotting him.
    /// </summary>
    public class MiniMap : MonoBehaviour
    {
        private const float Size = 210f, WorldRadius = 38f;
        private Camera mapCam;
        private RenderTexture rt;
        private RectTransform frame, icons;
        private Image[] cones = new Image[0], dots = new Image[0];
        private Sprite coneSprite, dotSprite, arrowSprite, circleSprite;
        private NpcCombat[] soldiers = new NpcCombat[0];
        private float scanAt;
        private CanvasGroup group;
        private RectTransform meArrow;
        private UnityEngine.UI.Image goal;

        private static readonly string[] MissionObjectives = { "reach_family", "leave_sake" };

        private void Start()
        {
            rt = new RenderTexture(256, 256, 16) { name = "MiniMap_RT" };
            mapCam = new GameObject("MiniMap_Camera").AddComponent<Camera>();
            mapCam.orthographic = true; mapCam.orthographicSize = WorldRadius; mapCam.targetTexture = rt;
            mapCam.clearFlags = CameraClearFlags.SolidColor; mapCam.backgroundColor = new Color(0.1f, 0.12f, 0.1f);
            mapCam.nearClipPlane = 0.3f; mapCam.farClipPlane = 140f; mapCam.depth = -10;
            var data = mapCam.GetUniversalAdditionalCameraData();
            data.renderShadows = false; data.renderPostProcessing = false; data.antialiasing = AntialiasingMode.None;

            circleSprite = Circle(128, false); dotSprite = Circle(32, false); coneSprite = Cone(128, 150f); arrowSprite = Arrow();

            var canvasGo = new GameObject("MiniMap_UI", typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 41;
            var sc = canvasGo.GetComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920f, 1080f);
            group = canvasGo.GetComponent<CanvasGroup>(); group.blocksRaycasts = false;

            // Ring + round mask.
            var ring = new GameObject("Ring", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            ring.transform.SetParent(canvasGo.transform, false); ring.sprite = circleSprite; ring.color = new Color(0f, 0f, 0f, 0.75f); ring.raycastTarget = false;
            Anchor(ring.rectTransform, Size + 10f);
            frame = new GameObject("Mask", typeof(RectTransform), typeof(Image), typeof(Mask)).GetComponent<RectTransform>();
            frame.SetParent(ring.transform, false); frame.anchorMin = frame.anchorMax = new Vector2(0.5f, 0.5f); frame.sizeDelta = new Vector2(Size, Size);
            frame.GetComponent<Image>().sprite = circleSprite; frame.GetComponent<Mask>().showMaskGraphic = false;
            var view = new GameObject("View", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            view.transform.SetParent(frame, false); view.texture = rt; view.raycastTarget = false;
            view.rectTransform.anchorMin = Vector2.zero; view.rectTransform.anchorMax = Vector2.one; view.rectTransform.offsetMin = view.rectTransform.offsetMax = Vector2.zero;
            icons = new GameObject("Icons", typeof(RectTransform)).GetComponent<RectTransform>();
            icons.SetParent(frame, false); icons.anchorMin = icons.anchorMax = new Vector2(0.5f, 0.5f); icons.sizeDelta = Vector2.zero;
            var me = new GameObject("Lwano", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            me.transform.SetParent(frame, false); me.sprite = arrowSprite; me.color = Color.white; me.rectTransform.sizeDelta = new Vector2(18f, 22f); me.raycastTarget = false; meArrow = me.rectTransform;
            // The objective: a small yellow dot that blinks (at the edge of the map when it is further away).
            goal = new GameObject("Objective", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            goal.transform.SetParent(frame, false); goal.sprite = dotSprite; goal.raycastTarget = false; goal.rectTransform.sizeDelta = new Vector2(10f, 10f); goal.color = new Color(1f, 0.85f, 0.1f);
            var north = new GameObject("N", typeof(RectTransform)).AddComponent<TMPro.TextMeshProUGUI>();
            north.transform.SetParent(icons, false); north.text = "N"; north.fontSize = 18f; north.fontStyle = TMPro.FontStyles.Bold; north.color = Color.white;
            north.alignment = TMPro.TextAlignmentOptions.Center; north.rectTransform.sizeDelta = new Vector2(30f, 30f); north.name = "North";
        }

        private static void Anchor(RectTransform r, float size)
        {
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(1f, 1f); r.sizeDelta = new Vector2(size, size); r.anchoredPosition = new Vector2(-30f, -25f);
        }

        private void LateUpdate()
        {
            Transform p = CombatEvents.Player; Camera main = Camera.main;
            if (p == null || main == null || mapCam == null) return;
            group.alpha = DialogueRunner.InCinematic ? 0f : 1f;
            float yaw = main.transform.eulerAngles.y;
            mapCam.transform.SetPositionAndRotation(p.position + Vector3.up * 70f, Quaternion.Euler(90f, yaw, 0f));
            icons.localRotation = Quaternion.identity;
            // The map turns with the camera; the arrow shows where Lwano himself is facing.
            if (meArrow != null) meArrow.localRotation = Quaternion.Euler(0f, 0f, -(p.eulerAngles.y - yaw));
            float scale = (Size * 0.5f) / WorldRadius;     // UI pixels per metre

            Transform n = icons.Find("North");
            if (n != null) { float a = -yaw * Mathf.Deg2Rad; ((RectTransform)n).anchoredPosition = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * (Size * 0.5f - 14f); }

            var om = ObjectiveManager.Instance;
            if (goal != null)
            {
                bool has = om != null && om.HasTarget;
                goal.enabled = has;
                if (has)
                {
                    Vector3 rel = Quaternion.Euler(0f, -yaw, 0f) * (om.TargetPosition - p.position);
                    Vector2 ui = new Vector2(rel.x, rel.z) * scale;
                    float edge = Size * 0.5f - 9f;
                    if (ui.magnitude > edge) ui = ui.normalized * edge;
                    goal.rectTransform.anchoredPosition = ui;
                    float blink = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 3.2f));
                    goal.color = new Color(1f, 0.85f, 0.1f, blink);
                    goal.rectTransform.sizeDelta = Vector2.one * (9f + 3f * blink);
                }
            }
            bool mission = ObjectiveManager.Instance != null && MissionObjectives.Any(o => ObjectiveManager.Instance.IsCurrent(o));
            if (Time.time > scanAt) { soldiers = FindObjectsByType<NpcCombat>(FindObjectsSortMode.None).Where(s => s.Faction == Faction.Katanyama).ToArray(); scanAt = Time.time + 1f; }
            EnsureIcons(soldiers.Length);
            float night = TimeOfDay.Instance != null ? TimeOfDay.Instance.NightAmount : 0f;
            for (int i = 0; i < cones.Length; i++)
            {
                bool on = mission && i < soldiers.Length && soldiers[i] != null && soldiers[i].isActiveAndEnabled;
                cones[i].enabled = dots[i].enabled = on;
                if (!on) continue;
                NpcCombat s = soldiers[i];
                Vector3 rel = Quaternion.Euler(0f, -yaw, 0f) * (s.transform.position - p.position);
                Vector2 ui = new Vector2(rel.x, rel.z) * scale;
                float range = s.SightRange * Mathf.Lerp(1f, 0.45f, night);
                float facing = s.transform.eulerAngles.y - yaw;
                float aw = s.Awareness;
                Color c = aw >= 0.99f ? new Color(1f, 0.15f, 0.1f) : Color.Lerp(new Color(1f, 1f, 1f), new Color(0.85f, 0.1f, 0.1f), aw);
                dots[i].rectTransform.anchoredPosition = ui; dots[i].color = new Color(0.9f, 0.1f, 0.1f);
                cones[i].rectTransform.anchoredPosition = ui;
                cones[i].rectTransform.sizeDelta = Vector2.one * range * 2f * scale;
                cones[i].rectTransform.localRotation = Quaternion.Euler(0f, 0f, -facing);
                c.a = 0.28f + 0.3f * aw; cones[i].color = c;
            }
        }

        private void EnsureIcons(int count)
        {
            if (cones.Length >= count) return;
            var c = cones.ToList(); var d = dots.ToList();
            while (c.Count < count)
            {
                var cone = new GameObject("Vision", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                cone.transform.SetParent(icons, false); cone.sprite = coneSprite; cone.raycastTarget = false; cone.transform.SetAsFirstSibling();
                var dot = new GameObject("Soldier", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                dot.transform.SetParent(icons, false); dot.sprite = dotSprite; dot.raycastTarget = false; dot.rectTransform.sizeDelta = new Vector2(11f, 11f);
                c.Add(cone); d.Add(dot);
            }
            cones = c.ToArray(); dots = d.ToArray();
        }

        private void OnDestroy() { if (rt != null) rt.Release(); if (mapCam != null) Destroy(mapCam.gameObject); }

        // ---- generated sprites
        private static Sprite Circle(int n, bool ring)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((1f - d) * n * 0.5f)));
            }
            t.Apply(); return Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        }

        /// <summary>A pie slice pointing up, centred in the texture (the soldier sits at the centre).</summary>
        private static Sprite Cone(int n, float angle)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                Vector2 v = new Vector2(x + 0.5f - n / 2f, y + 0.5f - n / 2f);
                float d = v.magnitude / (n / 2f);
                float a = Vector2.Angle(Vector2.up, v);
                float alpha = d <= 1f && a <= angle / 2f ? Mathf.Lerp(0.9f, 0.35f, d) : 0f;
                t.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
            t.Apply(); return Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        }

        private static Sprite Arrow()
        {
            const int w = 32, h = 40; var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                // Tip at the top (+y), notched base at the bottom: points forward.
                float half = (float)(h - y) / h * (w / 2f);
                bool inside = Mathf.Abs(x - w / 2f) <= half && y > h * 0.25f - Mathf.Abs(x - w / 2f) * 0.9f;
                t.SetPixel(x, y, inside ? Color.white : Color.clear);
            }
            t.Apply(); return Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        }
    }
}

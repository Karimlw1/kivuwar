using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using KivuVita.Combat;
using KivuVita.Dialogue;

namespace KivuVita.UI
{
    /// <summary>
    /// Sensors around the crosshair: an arrow points to every soldier who is noticing Lwano (white = curious,
    /// orange = suspicious, red = he has seen you / is shooting), and a red arc flashes where a hit came from.
    /// </summary>
    public class ThreatHud : MonoBehaviour
    {
        private const float Radius = 150f;
        private RectTransform root;
        private readonly List<Image> arrows = new List<Image>();
        private readonly List<(Vector3 from, float time)> hits = new List<(Vector3, float)>();
        private readonly List<Image> hitMarks = new List<Image>();
        private NpcCombat[] soldiers = new NpcCombat[0];
        private float scanAt;
        private Sprite arrowSprite, arcSprite;

        private void Start()
        {
            var go = new GameObject("Threat_HUD", typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(transform, false);
            var canvas = go.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 45;
            var sc = go.GetComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920f, 1080f); sc.matchWidthOrHeight = 1f;
            root = new GameObject("Centre", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(go.transform, false); root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f); root.sizeDelta = Vector2.zero;
            arrowSprite = MakeArrow(); arcSprite = MakeArc();
            PlayerDamageable.HitFrom += OnHit;
        }

        private void OnDestroy() => PlayerDamageable.HitFrom -= OnHit;

        private void OnHit(Vector3 from) => hits.Add((from, Time.time));

        private void Update()
        {
            if (root == null) return;
            Transform player = CombatEvents.Player; Camera cam = Camera.main;
            bool show = player != null && cam != null && !DialogueRunner.InCinematic;
            if (Time.time > scanAt) { soldiers = FindObjectsByType<NpcCombat>(FindObjectsSortMode.None); scanAt = Time.time + 1f; }

            int used = 0;
            if (show)
                foreach (NpcCombat s in soldiers)
                {
                    if (s == null || !s.isActiveAndEnabled) continue;
                    if (s.Faction != Faction.Katanyama && s.Faction != Faction.Bandit) continue;
                    float a = s.Awareness;
                    if (a < 0.05f) continue;
                    Image img = Get(arrows, used++, arrowSprite, new Vector2(34f, 30f));
                    Place(img.rectTransform, Angle(cam, player.position, s.transform.position), Radius);
                    Color c = a >= 0.99f ? new Color(1f, 0.15f, 0.1f) : Color.Lerp(new Color(1f, 1f, 1f), new Color(0.82f, 0.07f, 0.09f), a * 0.7f);
                    c.a = Mathf.Lerp(0.35f, 1f, a);
                    img.color = c;
                    img.enabled = true;
                }
            for (int i = used; i < arrows.Count; i++) arrows[i].enabled = false;

            hits.RemoveAll(h => Time.time - h.time > 1.6f);
            int hu = 0;
            if (show)
                foreach (var h in hits)
                {
                    Image img = Get(hitMarks, hu++, arcSprite, new Vector2(150f, 46f));
                    Place(img.rectTransform, Angle(cam, player.position, h.from), Radius + 40f);
                    img.color = new Color(0.9f, 0.05f, 0.05f, Mathf.Clamp01(1.6f - (Time.time - h.time)) * 0.9f);
                    img.enabled = true;
                }
            for (int i = hu; i < hitMarks.Count; i++) hitMarks[i].enabled = false;
        }

        /// <summary>Screen angle (degrees, 0 = up) of a world position seen from the player, relative to the camera's facing.</summary>
        private static float Angle(Camera cam, Vector3 player, Vector3 target)
        {
            Vector3 to = target - player; to.y = 0f;
            Vector3 fwd = cam.transform.forward; fwd.y = 0f;
            return Vector3.SignedAngle(fwd, to, Vector3.up);
        }

        private static void Place(RectTransform r, float angle, float radius)
        {
            float rad = angle * Mathf.Deg2Rad;
            r.anchoredPosition = new Vector2(Mathf.Sin(rad), Mathf.Cos(rad)) * radius;
            r.localRotation = Quaternion.Euler(0f, 0f, -angle);
        }

        private Image Get(List<Image> list, int i, Sprite sprite, Vector2 size)
        {
            while (list.Count <= i)
            {
                var img = new GameObject("Marker", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                img.transform.SetParent(root, false); img.sprite = sprite; img.raycastTarget = false;
                img.rectTransform.sizeDelta = size;
                list.Add(img);
            }
            return list[i];
        }

        private static Sprite MakeArrow()
        {
            const int w = 64, h = 56; var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                float half = (float)y / h * (w / 2f);                    // a triangle pointing up
                bool inside = Mathf.Abs(x - w / 2f) <= half && y < h;
                t.SetPixel(x, y, inside ? Color.white : Color.clear);
            }
            t.Apply(); return Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        }

        private static Sprite MakeArc()
        {
            const int w = 128, h = 40; var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                float u = (x - w / 2f) / (w / 2f);                        // -1..1
                float curve = (1f - u * u) * 22f;                          // a thin curved band
                float d = Mathf.Abs(y - curve - 8f);
                float a = Mathf.Clamp01(1f - d / 6f) * Mathf.Clamp01(1.4f - Mathf.Abs(u));
                t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            t.Apply(); return Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        }
    }
}

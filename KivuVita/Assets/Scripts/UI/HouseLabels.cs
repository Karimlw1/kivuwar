using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using KivuVita.Combat;
using KivuVita.Dialogue;
using KivuVita.Localization;

namespace KivuVita.UI
{
    /// <summary>
    /// Inside Lwano's house: small labels float over what is there (bed, radio, table, chair, light switch,
    /// water) when he is close, so the player knows the room at a glance.
    /// </summary>
    public class HouseLabels : MonoBehaviour
    {
        private static readonly Dictionary<string, string> Keys = new Dictionary<string, string>
        {
            { "Bed_Lwano", "house.bed" }, { "Radio_Lwano", "house.radio" }, { "Table", "house.table" }, { "Chair", "house.chair" },
            { "Light_Switch", "house.switch" }, { "Jerrycan_A", "house.water" }, { "Crate", "house.crate" },
        };
        private readonly List<(Transform t, TextMeshProUGUI label)> items = new List<(Transform, TextMeshProUGUI)>();
        private Canvas canvas;

        private void Start()
        {
            var go = new GameObject("House_Labels", typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(transform, false);
            canvas = go.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 35;
            var sc = go.GetComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920f, 1080f);
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
            {
                if (!Keys.TryGetValue(t.name, out string key)) continue;
                var l = new GameObject("Label", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
                l.transform.SetParent(go.transform, false);
                l.text = Loc.Get(key); l.fontSize = 20f; l.alignment = TextAlignmentOptions.Center; l.color = new Color(0.96f, 0.96f, 0.96f);
                l.outlineWidth = 0.25f; l.outlineColor = new Color32(0, 0, 0, 230); l.rectTransform.sizeDelta = new Vector2(240f, 30f); l.raycastTarget = false;
                items.Add((t, l));
            }
        }

        private void LateUpdate()
        {
            Transform p = CombatEvents.Player; Camera cam = Camera.main;
            bool on = p != null && cam != null && !DialogueRunner.InCinematic && Vector3.Distance(p.position, transform.position) < 6f;
            foreach (var (t, label) in items)
            {
                if (t == null) { label.enabled = false; continue; }
                Collider c = t.GetComponent<Collider>();
                Vector3 top = c != null ? new Vector3(c.bounds.center.x, c.bounds.max.y + 0.25f, c.bounds.center.z) : t.position + Vector3.up * 0.4f;
                float d = p != null ? Vector3.Distance(p.position, top) : 99f;
                Vector3 s = cam != null ? cam.WorldToScreenPoint(top) : Vector3.back;
                bool show = on && d < 4.5f && s.z > 0f;
                label.enabled = show;
                if (!show) continue;
                label.rectTransform.position = s;
                label.alpha = Mathf.Clamp01((4.5f - d) / 1.5f);
            }
        }
    }
}

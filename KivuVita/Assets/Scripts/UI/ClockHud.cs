using TMPro;
using UnityEngine;
using UnityEngine.UI;
using KivuVita.Dialogue;
using KivuVita.World;

namespace KivuVita.UI
{
    /// <summary>The time of day under the NSG Cash (top right), e.g. "21:34". Hidden during cinematics.</summary>
    public class ClockHud : MonoBehaviour
    {
        private TextMeshProUGUI label;
        private CanvasGroup group;
        private int shown = -1;

        private void Start()
        {
            var go = new GameObject("Clock_HUD", typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
            go.transform.SetParent(transform, false);
            var canvas = go.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 40;
            var sc = go.GetComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920f, 1080f);
            group = go.GetComponent<CanvasGroup>(); group.blocksRaycasts = false;
            var t = new GameObject("Time", typeof(RectTransform), typeof(TextMeshProUGUI));
            t.transform.SetParent(go.transform, false);
            var rt = (RectTransform)t.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-40f, -310f); rt.sizeDelta = new Vector2(300f, 40f);
            label = t.GetComponent<TextMeshProUGUI>();
            label.fontSize = 24f; label.alignment = TextAlignmentOptions.Right; label.raycastTarget = false;
            label.color = new Color(0.96f, 0.96f, 0.96f); label.outlineWidth = 0.2f; label.outlineColor = new Color32(0, 0, 0, 200);
        }

        private void Update()
        {
            if (label == null) return;
            group.alpha = DialogueRunner.InCinematic ? 0f : 1f;
            if (TimeOfDay.Instance == null) { label.text = ""; return; }
            float h = TimeOfDay.Instance.Hour;
            int minutes = Mathf.FloorToInt(h * 60f) % (24 * 60);
            if (minutes == shown) return;
            shown = minutes;
            label.text = $"{minutes / 60:00}:{minutes % 60:00}";
        }
    }
}

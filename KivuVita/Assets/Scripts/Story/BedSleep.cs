using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using KivuVita.Localization;

namespace KivuVita.Story
{
    /// <summary>
    /// Lwano's bed: while the objective is "go to bed", standing near it shows "[L] Sleep" on screen
    /// (controller: Y); before 21:00 it says it is too early.
    /// </summary>
    public class BedSleep : MonoBehaviour
    {
        [SerializeField] private float reach = 2.6f;
        private CanvasGroup group;
        private TMP_Text label;

        private void Update()
        {
            var night = ActOneNight.Instance;
            GameObject p = GameObject.FindWithTag("Player");
            Collider c = GetComponent<Collider>();
            Vector3 centre = c != null ? c.bounds.center : transform.position;
            // Near any part of the bed (its long side or its foot), not only its middle.
            Vector3 closest = c != null && p != null ? c.ClosestPoint(p.transform.position + Vector3.up * 0.3f) : centre;
            bool near = night != null && night.CanSleep && p != null &&
                        (Vector3.Distance(Flat(p.transform.position), Flat(closest)) < 1.3f || Vector3.Distance(Flat(p.transform.position), Flat(centre)) < reach);
            Show(near);
            if (!near) return;
            bool bedtime = ActOneNight.Bedtime;
            label.text = bedtime ? "<b>[L]</b>  " + Loc.Get("hint.sleep").Replace("L :", "").Replace("L:", "").Trim() : Loc.Get("hint.sleep_early");
            if (!bedtime) return;
            bool press = (Keyboard.current != null && Keyboard.current.lKey.wasPressedThisFrame) || (Gamepad.current != null && Gamepad.current.buttonNorth.wasPressedThisFrame);
            if (press) { Show(false); night.Sleep(transform); }
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        private void Show(bool on)
        {
            if (group == null)
            {
                if (!on) return;
                var go = new GameObject("Bed_Prompt", typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
                go.transform.SetParent(transform, false);
                var canvas = go.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 50;
                var sc = go.GetComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920f, 1080f);
                group = go.GetComponent<CanvasGroup>(); group.blocksRaycasts = false;
                label = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
                label.transform.SetParent(go.transform, false);
                var r = label.rectTransform; r.anchorMin = r.anchorMax = new Vector2(0.5f, 0f); r.sizeDelta = new Vector2(1000f, 60f); r.anchoredPosition = new Vector2(0f, 190f);
                label.fontSize = 30f; label.alignment = TextAlignmentOptions.Center; label.color = Color.white; label.outlineWidth = 0.2f; label.outlineColor = new Color32(0, 0, 0, 220);
            }
            group.alpha = on ? 1f : 0f;
        }
    }
}

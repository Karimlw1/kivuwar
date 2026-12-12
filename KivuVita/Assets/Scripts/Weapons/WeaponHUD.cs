using TMPro;
using UnityEngine;
using UnityEngine.UI;
using KivuVita.Localization;

namespace KivuVita.Weapons
{
    /// <summary>
    /// Bottom right: the weapon in hand, rounds in the magazine / rounds carried, reloading; the five tier slots
    /// (1-5) with what is in each. Centre: a crosshair that opens up with the spread. Hidden during cinematics.
    /// </summary>
    public class WeaponHUD : MonoBehaviour
    {
        private WeaponLoadout loadout;
        private CanvasGroup group, crossGroup;
        private TMP_Text nameText, ammoText, reserveText, statusText;
        private readonly TMP_Text[] slotTexts = new TMP_Text[WeaponLoadout.Tiers];
        private readonly Image[] slotBacks = new Image[WeaponLoadout.Tiers];
        private readonly RectTransform[] ticks = new RectTransform[4];

        public void Bind(WeaponLoadout l)
        {
            loadout = l;
            Build();
            loadout.Changed += Refresh;
            Loc.LanguageChanged += Refresh;
            Refresh();
        }

        private void OnDestroy()
        {
            if (loadout != null) loadout.Changed -= Refresh;
            Loc.LanguageChanged -= Refresh;
        }

        private void Update()
        {
            if (loadout == null || group == null || crossGroup == null) return;   // e.g. after a script reload in Play mode
            bool cine = KivuVita.Dialogue.DialogueRunner.InCinematic;
            bool any = false;
            for (int i = 0; i < WeaponLoadout.Tiers; i++) any |= loadout.Slot(i) != null && !loadout.Slot(i).IsEmpty;
            group.alpha = Mathf.MoveTowards(group.alpha, any && !cine ? 1f : 0f, Time.unscaledDeltaTime * 4f);
            WeaponDefinition w = loadout.Current;
            crossGroup.alpha = w != null && !w.IsMelee && !cine ? 1f : 0f;
            if (w != null)
            {
                float px = 8f + loadout.CurrentSpread * 9f;
                ticks[0].anchoredPosition = new Vector2(0f, px); ticks[1].anchoredPosition = new Vector2(0f, -px);
                ticks[2].anchoredPosition = new Vector2(px, 0f); ticks[3].anchoredPosition = new Vector2(-px, 0f);
                if (loadout.IsReloading) statusText.text = Loc.Get("weapon.reloading") + " " + Mathf.RoundToInt(loadout.ReloadProgress * 100f) + "%";
                else if (w.UsesAmmo && loadout.CurrentMag == 0) statusText.text = loadout.Reserve(w) > 0 ? Loc.Get("weapon.reload_hint") : Loc.Get("weapon.empty");
                else statusText.text = "";
                ammoText.text = w.UsesAmmo ? loadout.CurrentMag.ToString() : "";
                reserveText.text = w.UsesAmmo ? "/ " + loadout.Reserve(w) : "";
                ammoText.color = w.UsesAmmo && loadout.CurrentMag <= Mathf.Max(1, w.magazineSize / 5) ? new Color(0.82f, 0.07f, 0.09f) : Color.white;
            }
        }

        private void Refresh()
        {
            if (loadout == null || nameText == null) return;
            WeaponDefinition w = loadout.Current;
            nameText.text = w != null ? Loc.Get(w.nameKey) : Loc.Get("weapon.hands");
            if (w == null) { ammoText.text = ""; reserveText.text = ""; statusText.text = ""; }
            for (int i = 0; i < WeaponLoadout.Tiers; i++)
            {
                WeaponSlot s = loadout.Slot(i);
                slotTexts[i].text = $"<b>{i + 1}</b>  " + (s.IsEmpty ? "<alpha=#55>—" : Loc.Get(s.def.nameKey));
                slotBacks[i].color = i == loadout.CurrentIndex ? new Color(0.82f, 0.07f, 0.09f, 0.5f) : new Color(0f, 0f, 0f, s.IsEmpty ? 0.25f : 0.45f);
            }
        }

        private void Build()
        {
            var canvasGo = new GameObject("Weapon_HUD", typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var panel = new GameObject("Panel", typeof(RectTransform), typeof(CanvasGroup));
            panel.transform.SetParent(canvasGo.transform, false);
            var pr = (RectTransform)panel.transform;
            pr.anchorMin = pr.anchorMax = pr.pivot = new Vector2(1f, 0f);
            pr.anchoredPosition = new Vector2(-48f, 40f);
            pr.sizeDelta = new Vector2(420f, 330f);
            group = panel.GetComponent<CanvasGroup>();
            group.alpha = 0f;

            for (int i = 0; i < WeaponLoadout.Tiers; i++)
            {
                var row = new GameObject("Slot" + (i + 1), typeof(RectTransform), typeof(Image));
                row.transform.SetParent(pr, false);
                var rr = (RectTransform)row.transform;
                rr.anchorMin = rr.anchorMax = rr.pivot = new Vector2(1f, 1f);
                rr.anchoredPosition = new Vector2(0f, -i * 34f);
                rr.sizeDelta = new Vector2(260f, 30f);
                slotBacks[i] = row.GetComponent<Image>();
                slotTexts[i] = Text(rr, 20f, TextAlignmentOptions.MidlineLeft, new Vector2(12f, 0f), new Vector2(240f, 30f));
            }
            nameText = Text(pr, 30f, TextAlignmentOptions.BottomRight, new Vector2(0f, 110f), new Vector2(420f, 40f), true);
            ammoText = Text(pr, 64f, TextAlignmentOptions.BottomRight, new Vector2(-110f, 28f), new Vector2(200f, 80f), true);
            reserveText = Text(pr, 30f, TextAlignmentOptions.BottomLeft, new Vector2(320f, 36f), new Vector2(110f, 40f), true);
            statusText = Text(pr, 22f, TextAlignmentOptions.BottomRight, new Vector2(0f, 0f), new Vector2(420f, 30f), true);
            statusText.color = new Color(0.96f, 0.96f, 0.96f);

            var cross = new GameObject("Crosshair", typeof(RectTransform), typeof(CanvasGroup));
            cross.transform.SetParent(canvasGo.transform, false);
            var cr = (RectTransform)cross.transform;
            cr.anchorMin = cr.anchorMax = new Vector2(0.5f, 0.5f);
            cr.sizeDelta = Vector2.zero;
            crossGroup = cross.GetComponent<CanvasGroup>();
            for (int i = 0; i < 4; i++)
            {
                var t = new GameObject("Tick", typeof(RectTransform), typeof(Image));
                t.transform.SetParent(cr, false);
                ticks[i] = (RectTransform)t.transform;
                ticks[i].sizeDelta = i < 2 ? new Vector2(2f, 10f) : new Vector2(10f, 2f);
                t.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.85f);
            }
        }

        private static TMP_Text Text(RectTransform parent, float size, TextAlignmentOptions align, Vector2 pos, Vector2 sizeDelta, bool fromBottom = false)
        {
            var g = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            g.transform.SetParent(parent, false);
            var r = (RectTransform)g.transform;
            if (fromBottom) { r.anchorMin = r.anchorMax = new Vector2(0f, 0f); r.pivot = new Vector2(0f, 0f); }
            else { r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 0.5f); }
            r.anchoredPosition = pos;
            r.sizeDelta = sizeDelta;
            var t = g.GetComponent<TextMeshProUGUI>();
            t.fontSize = size; t.alignment = align; t.color = Color.white;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.outlineWidth = 0.18f; t.outlineColor = new Color32(0, 0, 0, 200);
            t.raycastTarget = false;
            return t;
        }
    }
}

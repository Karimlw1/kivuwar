using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using KivuVita.Localization;
using KivuVita.UI;

namespace KivuVita.Economy
{
    /// <summary>
    /// Lwano's NSG Cash: the in-game money. Earned by work and missions (and later bought in the NSG store).
    /// It only exists inside the game: no cash value, no withdrawal, no transfer.
    /// Shown at the top right. Dev key: F1 = +100.
    /// </summary>
    public class Wallet : MonoBehaviour
    {
        [SerializeField] private int startingCash = 15;
        [SerializeField] private bool devKeys = true;

        private int cash;
        private TextMeshProUGUI label;
        private float flashUntil;
        private Color flashColor;

        public static Wallet Instance { get; private set; }
        public int Cash => cash;
        public event Action<int> Changed;

        public static string Format(int amount) => "$" + amount.ToString("N0");

        private void Awake()
        {
            Instance = this;
            cash = startingCash;
            BuildHud();
            Refresh();
        }

        public void SetCash(int value) { cash = Mathf.Max(0, value); Refresh(); }

        /// <summary>Earn money. reasonKey is a localization key shown with the amount ("job.paid").</summary>
        public void Add(int amount, string reasonKey = null)
        {
            if (amount <= 0) return;
            cash += amount;
            Flash(Color.white);
            HudMessages.ShowText("+" + Format(amount) + (string.IsNullOrEmpty(reasonKey) ? "" : "  " + Loc.Get(reasonKey)));
            Refresh();
        }

        public bool CanAfford(int amount) => cash >= amount;

        /// <summary>Pay if there is enough; otherwise shows "not enough money" and returns false.</summary>
        public bool TrySpend(int amount)
        {
            if (amount <= 0) return true;
            if (cash < amount)
            {
                HudMessages.Show("msg.no_money");
                Flash(new Color(1f, 0.4f, 0.35f));
                return false;
            }
            cash -= amount;
            Flash(Color.white);
            Refresh();
            return true;
        }

        /// <summary>Money taken (robbed, fined). Returns how much was actually taken.</summary>
        public int Take(int amount)
        {
            int taken = Mathf.Min(cash, Mathf.Max(0, amount));
            cash -= taken;
            Flash(new Color(1f, 0.4f, 0.35f));
            Refresh();
            return taken;
        }

        private void Update()
        {
            if (devKeys && UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.f1Key.wasPressedThisFrame) Add(100);
            if (label != null) label.color = Time.unscaledTime < flashUntil ? flashColor : Color.white;
        }

        private void Flash(Color c) { flashColor = c; flashUntil = Time.unscaledTime + 1.2f; }

        private void Refresh()
        {
            if (label != null) label.text = "NSG  " + Format(cash);
            Changed?.Invoke(cash);
        }

        private void BuildHud()
        {
            var go = new GameObject("Wallet_HUD", typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(transform, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            var t = new GameObject("Cash", typeof(RectTransform), typeof(TextMeshProUGUI));
            t.transform.SetParent(go.transform, false);
            var rt = (RectTransform)t.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-40f, -262f);     // under the round map
            rt.sizeDelta = new Vector2(400f, 50f);
            label = t.GetComponent<TextMeshProUGUI>();
            label.fontSize = 30f;
            label.alignment = TextAlignmentOptions.Right;
            label.fontStyle = FontStyles.Bold;
            label.raycastTarget = false;
            label.outlineWidth = 0.2f;
            label.outlineColor = new Color32(0, 0, 0, 200);
        }
    }
}

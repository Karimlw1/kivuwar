using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using KivuVita.Items;
using KivuVita.Localization;
using KivuVita.Player;
using KivuVita.Survival;
using KivuVita.UI;

namespace KivuVita.Economy
{
    /// <summary>
    /// A market vendor. E opens a small list: buy water, food, a meal, first aid, or ask for work
    /// (a delivery to another vendor). Keys 1-6 choose, E or Esc closes, walking away closes too.
    /// Prices follow the NSG 1 business model (NSG Cash).
    /// </summary>
    public class VendorShop : MonoBehaviour, IInteractable, IPromptText
    {
        // Static state lives on when the scene reloads (death, failed mission, loading a save): start clean.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void HookStaticReset()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= ResetOnLoad;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += ResetOnLoad;
        }
        private static void ResetOnLoad(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m) => ResetForReload();
        private static void ResetForReload() { open = null; }

        private struct Offer { public string key; public int price; public string itemId; public float eat, drink; }

        private static readonly Offer[] Offers =
        {
            new Offer { key = "shop.water", price = 2, itemId = "water_bottle" },
            new Offer { key = "shop.food", price = 5, itemId = "canned_food" },
            new Offer { key = "shop.meal", price = 10, eat = 60f, drink = 20f },
            new Offer { key = "shop.first_aid", price = 15, itemId = "first_aid_kit" },
        };

        private static VendorShop open;
        public static bool IsOpen => open != null;
        private static GameObject panel;
        private static TextMeshProUGUI text;
        private Transform player;

        public string GetPromptKey() => "interact.shop";
        public string GetPromptText() => DeliveryJob.IsTarget(this) ? Loc.Get("interact.deliver") : Loc.Get("interact.shop");

        public bool CanInteract(Interactor interactor)
        {
            var fight = GetComponent<Combat.NpcCombat>();
            var npc = GetComponent<NPC.NpcAgent>();
            return (fight == null || !fight.Busy) && (npc == null || !npc.Panicking) && !Dialogue.DialogueRunner.InCinematic;
        }

        public void Interact(Interactor interactor)
        {
            player = interactor != null ? interactor.transform.root : null;
            if (DeliveryJob.IsTarget(this)) { DeliveryJob.Deliver(this); return; }
            if (open == this) { Close(); return; }
            open = this;
            Show();
        }

        private void Update()
        {
            if (open != this) return;
            Keyboard k = Keyboard.current;
            if (k == null) return;
            if (k.escapeKey.wasPressedThisFrame || (player != null && Vector3.Distance(player.position, transform.position) > 3.5f)) { Close(); return; }
            for (int i = 0; i < Offers.Length + 1; i++)
                if (k[Key.Digit1 + i].wasPressedThisFrame) { Choose(i); return; }
        }

        private void Choose(int i)
        {
            if (i == Offers.Length) { DeliveryJob.Offer(this); Close(); return; }
            Offer o = Offers[i];
            Wallet w = Wallet.Instance;
            if (w == null || !w.CanAfford(o.price)) { if (w != null) w.TrySpend(o.price); return; }
            GameObject p = player != null ? player.gameObject : GameObject.FindWithTag("Player");
            if (!string.IsNullOrEmpty(o.itemId))
            {
                Inventory inv = p != null ? p.GetComponentInChildren<Inventory>() : null;
                if (inv == null) inv = FindFirstObjectByType<Inventory>();
                ItemDefinition item = Resources.Load<ItemDefinition>("Items/Item_" + o.itemId);
                if (inv == null || item == null || inv.TryAdd(item, 1) > 0) { HudMessages.Show("msg.inventory_full"); return; }
            }
            else
            {
                SurvivalNeeds needs = p != null ? p.GetComponentInChildren<SurvivalNeeds>() : FindFirstObjectByType<SurvivalNeeds>();
                if (needs != null) { needs.Eat(o.eat); needs.Drink(o.drink); }
            }
            w.TrySpend(o.price);
            HudMessages.ShowText(Loc.Get(o.key) + "  -" + Wallet.Format(o.price));
            Show();
        }

        private void Show()
        {
            EnsurePanel();
            panel.SetActive(true);
            var lines = new List<string> { "<b>" + Loc.Get("shop.title") + "</b>   " + Loc.Get("shop.you_have") + " " + Wallet.Format(Wallet.Instance != null ? Wallet.Instance.Cash : 0), "" };
            for (int i = 0; i < Offers.Length; i++)
                lines.Add($"<b>{i + 1}</b>   {Loc.Get(Offers[i].key)}   <color=#D11218>{Wallet.Format(Offers[i].price)}</color>");
            lines.Add($"<b>{Offers.Length + 1}</b>   " + (DeliveryJob.Active ? Loc.Get("shop.work_busy") : Loc.Get("shop.work")));
            lines.Add("");
            lines.Add("<size=70%>" + Loc.Get("shop.close") + "</size>");
            text.text = string.Join("\n", lines);
        }

        private static void Close()
        {
            open = null;
            if (panel != null) panel.SetActive(false);
        }

        private void OnDisable() { if (open == this) Close(); }

        private static void EnsurePanel()
        {
            if (panel != null) return;
            panel = new GameObject("Shop_Panel", typeof(Canvas), typeof(CanvasScaler));
            var canvas = panel.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 60;
            var scaler = panel.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            var bg = new GameObject("Back", typeof(RectTransform), typeof(Image));
            bg.transform.SetParent(panel.transform, false);
            var brt = (RectTransform)bg.transform;
            brt.anchorMin = brt.anchorMax = new Vector2(0f, 0.5f);
            brt.pivot = new Vector2(0f, 0.5f);
            brt.anchoredPosition = new Vector2(60f, 0f);
            brt.sizeDelta = new Vector2(560f, 360f);
            bg.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.72f);
            var t = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            t.transform.SetParent(bg.transform, false);
            var trt = (RectTransform)t.transform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(28f, 20f); trt.offsetMax = new Vector2(-28f, -20f);
            text = t.GetComponent<TextMeshProUGUI>();
            text.fontSize = 26f;
            text.lineSpacing = 12f;
            text.raycastTarget = false;
            panel.SetActive(false);
        }
    }
}

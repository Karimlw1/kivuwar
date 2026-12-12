using TMPro;
using UnityEngine;
using UnityEngine.UI;
using KivuVita.Items;
using KivuVita.Localization;
using KivuVita.Player;

namespace KivuVita.UI
{
    /// <summary>
    /// The inventory screen (Tab or I). Click a slot to select it, then Use or Drop.
    /// The whole layout is created in code inside the given panel, so it needs no prefab.
    /// While open, the game keeps running (danger does not pause), but Lwano cannot move.
    /// </summary>
    public class InventoryUI : MonoBehaviour
    {
        [SerializeField] private Inventory inventory;
        [SerializeField] private PlayerItemEffects effects;
        [SerializeField] private PlayerInputReader input;
        [Tooltip("Where dropped items appear (the player).")]
        [SerializeField] private Transform dropOrigin;
        [Tooltip("Material used for dropped placeholder items; tinted per item.")]
        [SerializeField] private Material dropMaterial;
        [Tooltip("Full-screen panel the layout is built in. Starts hidden.")]
        [SerializeField] private RectTransform panel;

        private static readonly Color WindowColor = new Color(0.07f, 0.07f, 0.08f, 0.96f);
        private static readonly Color SlotColor = new Color(0.15f, 0.15f, 0.16f, 1f);
        private static readonly Color SlotSelectedColor = new Color(0.45f, 0.05f, 0.06f, 1f);
        private static readonly Color TextColor = new Color(0.96f, 0.96f, 0.96f, 1f);
        private static readonly Color MutedText = new Color(0.6f, 0.6f, 0.6f, 1f);

        private Image[] slotBackgrounds;
        private Image[] slotSwatches;
        private TMP_Text[] slotNames;
        private TMP_Text[] slotCounts;
        private TMP_Text titleText;
        private TMP_Text capacityText;
        private TMP_Text detailName;
        private TMP_Text detailDescription;
        private TMP_Text hintText;
        private Button useButton;
        private Button dropButton;
        private TMP_Text useLabel;
        private TMP_Text dropLabel;

        private int selected = -1;
        private bool isOpen;

        public bool IsOpen => isOpen;

        private void Awake()
        {
            BuildLayout();
            panel.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            if (inventory != null) inventory.Changed += Refresh;
            Loc.LanguageChanged += Refresh;
        }

        private void OnDisable()
        {
            if (inventory != null) inventory.Changed -= Refresh;
            Loc.LanguageChanged -= Refresh;
        }

        private void Update()
        {
            if (input == null) return;

            if (isOpen && (input.InventoryTogglePressed || input.BackPressed))
            {
                SetOpen(false);
            }
            else if (!isOpen && input.InventoryTogglePressed && input.GameplayEnabled)
            {
                SetOpen(true);
            }
        }

        public void SetOpen(bool open)
        {
            if (open != isOpen) KivuVita.Audio.GameSounds.Paper();
            isOpen = open;
            panel.gameObject.SetActive(open);
            input.SetUiMode(open);
            if (open)
            {
                if (selected < 0 || inventory.GetSlot(selected).IsEmpty) selected = FirstFilledSlot();
                Refresh();
            }
        }

        // ------------------------------------------------------------ actions

        private void Select(int index)
        {
            selected = index;
            Refresh();
        }

        private void UseSelected()
        {
            ItemStack s = inventory.GetSlot(selected);
            if (s == null || s.IsEmpty || effects == null) return;

            bool remove = effects.Use(s.item, out bool used);
            if (remove) inventory.RemoveAt(selected, 1);
            if (used && s.IsEmpty) selected = FirstFilledSlot();
            Refresh();
        }

        private void DropSelected()
        {
            ItemStack s = inventory.GetSlot(selected);
            if (s == null || s.IsEmpty) return;

            ItemDefinition item = s.item;
            int count = s.count;
            inventory.RemoveAt(selected, count);
            SpawnDropped(item, count);
            selected = FirstFilledSlot();
            Refresh();
        }

        private void SpawnDropped(ItemDefinition item, int count)
        {
            Transform origin = dropOrigin != null ? dropOrigin : transform;
            Vector3 start = origin.position + origin.forward * 0.8f + Vector3.up * 1.0f;
            Vector3 position = start;
            if (Physics.Raycast(start, Vector3.down, out RaycastHit hit, 3f, ~(1 << 2), QueryTriggerInteraction.Ignore))
            {
                position = hit.point + Vector3.up * (item.placeholderSize.y * 0.5f);
            }

            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = $"Dropped_{item.id}";
            go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            go.transform.localScale = item.placeholderSize;

            Renderer r = go.GetComponent<Renderer>();
            if (dropMaterial != null) r.sharedMaterial = dropMaterial;
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", item.placeholderColor);
            block.SetColor("_Color", item.placeholderColor);
            r.SetPropertyBlock(block);

            ItemPickup pickup = go.AddComponent<ItemPickup>();
            pickup.Setup(item, count, string.Empty);
        }

        private int FirstFilledSlot()
        {
            for (int i = 0; i < inventory.SlotCount; i++)
            {
                if (!inventory.GetSlot(i).IsEmpty) return i;
            }
            return -1;
        }

        // ------------------------------------------------------------ display

        private void Refresh()
        {
            if (inventory == null || slotNames == null) return;

            int used = inventory.SlotCount - inventory.FreeSlots();
            titleText.text = Loc.Get("ui.inventory.title");
            capacityText.text = string.Format(Loc.Get("ui.inventory.capacity"), used, inventory.SlotCount);
            hintText.text = Loc.Get("ui.inventory.hint");
            useLabel.text = Loc.Get("ui.inventory.use");
            dropLabel.text = Loc.Get("ui.inventory.drop");

            for (int i = 0; i < slotNames.Length; i++)
            {
                ItemStack s = inventory.GetSlot(i);
                bool empty = s == null || s.IsEmpty;
                slotBackgrounds[i].color = i == selected && !empty ? SlotSelectedColor : SlotColor;
                slotNames[i].text = empty ? Loc.Get("ui.inventory.empty") : Loc.Get(s.item.nameKey);
                slotNames[i].color = empty ? MutedText : TextColor;
                slotCounts[i].text = !empty && s.count > 1 ? $"x{s.count}" : string.Empty;

                slotSwatches[i].enabled = !empty;
                if (!empty)
                {
                    slotSwatches[i].sprite = s.item.icon;
                    slotSwatches[i].color = s.item.icon != null ? Color.white : s.item.placeholderColor;
                }
            }

            ItemStack current = selected >= 0 ? inventory.GetSlot(selected) : null;
            bool hasSelection = current != null && !current.IsEmpty;
            detailName.text = hasSelection ? Loc.Get(current.item.nameKey) : string.Empty;
            detailDescription.text = hasSelection ? Loc.Get(current.item.descriptionKey) : Loc.Get("ui.inventory.select");
            useButton.interactable = hasSelection && current.item.useType != ItemUseType.None;
            dropButton.interactable = hasSelection;
        }

        // ------------------------------------------------------------ layout

        private void BuildLayout()
        {
            const float windowWidth = 820f;
            const float windowHeight = 470f;
            const int columns = 3;
            const float slotWidth = 150f;
            const float slotHeight = 120f;
            const float gap = 12f;

            Image dim = panel.GetComponent<Image>();
            if (dim == null) dim = panel.gameObject.AddComponent<Image>();
            dim.color = new Color(0f, 0f, 0f, 0.55f);

            RectTransform window = NewRect("Window", panel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(windowWidth, windowHeight));
            window.gameObject.AddComponent<Image>().color = WindowColor;

            titleText = NewText("Title", window, new Vector2(28f, 22f), new Vector2(400f, 40f), 30f, TextColor, TextAlignmentOptions.Left);
            titleText.fontStyle = FontStyles.Bold;
            capacityText = NewText("Capacity", window, new Vector2(28f, 60f), new Vector2(400f, 28f), 20f, MutedText, TextAlignmentOptions.Left);

            int count = inventory != null ? inventory.SlotCount : 6;
            slotBackgrounds = new Image[count];
            slotSwatches = new Image[count];
            slotNames = new TMP_Text[count];
            slotCounts = new TMP_Text[count];

            for (int i = 0; i < count; i++)
            {
                int col = i % columns;
                int row = i / columns;
                float x = 28f + col * (slotWidth + gap);
                float y = 104f + row * (slotHeight + gap);

                RectTransform slot = NewTopLeftRect($"Slot_{i}", window, new Vector2(x, y), new Vector2(slotWidth, slotHeight));
                Image bg = slot.gameObject.AddComponent<Image>();
                bg.color = SlotColor;
                Button button = slot.gameObject.AddComponent<Button>();
                button.targetGraphic = bg;
                int index = i;
                button.onClick.AddListener(() => Select(index));

                RectTransform swatch = NewTopLeftRect("Swatch", slot, new Vector2(slotWidth / 2f - 24f, 16f), new Vector2(48f, 48f));
                Image swatchImage = swatch.gameObject.AddComponent<Image>();
                swatchImage.raycastTarget = false;
                swatchImage.preserveAspect = true;

                slotBackgrounds[i] = bg;
                slotSwatches[i] = swatchImage;
                slotNames[i] = NewText("Name", slot, new Vector2(8f, 72f), new Vector2(slotWidth - 16f, 40f), 17f, TextColor, TextAlignmentOptions.Center);
                slotCounts[i] = NewText("Count", slot, new Vector2(slotWidth - 58f, 6f), new Vector2(50f, 24f), 18f, TextColor, TextAlignmentOptions.Right);
            }

            float detailX = 28f + columns * (slotWidth + gap) + 14f;
            float detailWidth = windowWidth - detailX - 28f;
            detailName = NewText("DetailName", window, new Vector2(detailX, 104f), new Vector2(detailWidth, 34f), 24f, TextColor, TextAlignmentOptions.Left);
            detailName.fontStyle = FontStyles.Bold;
            detailDescription = NewText("DetailDescription", window, new Vector2(detailX, 144f), new Vector2(detailWidth, 160f), 18f, MutedText, TextAlignmentOptions.TopLeft);
            detailDescription.textWrappingMode = TextWrappingModes.Normal;

            useButton = NewButton("UseButton", window, new Vector2(detailX, 320f), new Vector2(detailWidth, 44f), out useLabel);
            useButton.onClick.AddListener(UseSelected);
            dropButton = NewButton("DropButton", window, new Vector2(detailX, 374f), new Vector2(detailWidth, 44f), out dropLabel);
            dropButton.onClick.AddListener(DropSelected);

            hintText = NewText("Hint", window, new Vector2(28f, windowHeight - 40f), new Vector2(500f, 26f), 16f, MutedText, TextAlignmentOptions.Left);
        }

        private static RectTransform NewRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        /// <summary>Rect positioned from the parent's top-left corner (x right, y down).</summary>
        private static RectTransform NewTopLeftRect(string name, Transform parent, Vector2 topLeft, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(topLeft.x, -topLeft.y);
            rect.sizeDelta = size;
            return rect;
        }

        private static TMP_Text NewText(string name, Transform parent, Vector2 topLeft, Vector2 size, float fontSize, Color color, TextAlignmentOptions alignment)
        {
            RectTransform rect = NewTopLeftRect(name, parent, topLeft, size);
            TextMeshProUGUI text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = alignment;
            text.raycastTarget = false;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.overflowMode = TextOverflowModes.Ellipsis;
            return text;
        }

        private static Button NewButton(string name, Transform parent, Vector2 topLeft, Vector2 size, out TMP_Text label)
        {
            RectTransform rect = NewTopLeftRect(name, parent, topLeft, size);
            Image bg = rect.gameObject.AddComponent<Image>();
            bg.color = new Color(0.16f, 0.16f, 0.16f, 1f);
            Button button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = bg;
            ColorBlock colors = button.colors;
            colors.highlightedColor = new Color(1.2f, 1.2f, 1.2f, 1f);
            colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.5f);
            button.colors = colors;

            label = NewText("Label", rect, new Vector2(0f, 0f), size, 20f, new Color(0.96f, 0.96f, 0.96f, 1f), TextAlignmentOptions.Center);
            return button;
        }
    }
}

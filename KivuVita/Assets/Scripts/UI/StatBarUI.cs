using TMPro;
using UnityEngine;
using UnityEngine.UI;
using KivuVita.Localization;
using KivuVita.Survival;

namespace KivuVita.UI
{
    public enum StatKind
    {
        Health,
        Food,
        Water
    }

    /// <summary>
    /// One small labelled bar for health, food or water.
    /// The bar flashes when the value is low.
    /// </summary>
    public class StatBarUI : MonoBehaviour
    {
        [SerializeField] private StatKind stat = StatKind.Health;
        [SerializeField] private Health health;
        [SerializeField] private SurvivalNeeds needs;
        [SerializeField] private RectTransform fill;
        [SerializeField] private Image fillImage;
        [SerializeField] private TMP_Text label;
        [SerializeField] private string labelKey;
        [SerializeField] private Color color = Color.white;
        [SerializeField] private float lowThreshold = 0.25f;

        private void OnEnable()
        {
            Loc.LanguageChanged += RefreshLabel;
            RefreshLabel();
        }

        private void OnDisable()
        {
            Loc.LanguageChanged -= RefreshLabel;
        }

        private void Update()
        {
            float value = Read();

            if (fill != null)
            {
                Vector2 max = fill.anchorMax;
                max.x = value;
                fill.anchorMax = max;
            }

            if (fillImage != null)
            {
                bool low = value < lowThreshold;
                float pulse = low ? 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.time * 4f)) : 1f;
                Color c = color;
                c.a = pulse;
                fillImage.color = c;
            }
        }

        private float Read()
        {
            switch (stat)
            {
                case StatKind.Health: return health != null ? health.Normalized : 1f;
                case StatKind.Food: return needs != null ? needs.FoodNormalized : 1f;
                case StatKind.Water: return needs != null ? needs.WaterNormalized : 1f;
                default: return 1f;
            }
        }

        private void RefreshLabel()
        {
            if (label != null && !string.IsNullOrEmpty(labelKey)) label.text = Loc.Get(labelKey);
        }
    }
}

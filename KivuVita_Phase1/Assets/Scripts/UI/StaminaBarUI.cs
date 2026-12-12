using UnityEngine;
using UnityEngine.UI;
using KivuVita.Survival;

namespace KivuVita.UI
{
    /// <summary>
    /// A thin stamina bar that appears while stamina is being used and fades out when full.
    /// Turns red-orange while Lwano is exhausted.
    /// The fill works by changing its right anchor, so it needs no sprite.
    /// </summary>
    public class StaminaBarUI : MonoBehaviour
    {
        [SerializeField] private Stamina stamina;
        [SerializeField] private RectTransform fill;
        [SerializeField] private Image fillImage;
        [SerializeField] private CanvasGroup group;
        [SerializeField] private Color normalColor = new Color(0.92f, 0.9f, 0.84f, 1f);
        [SerializeField] private Color exhaustedColor = new Color(0.85f, 0.35f, 0.25f, 1f);
        [SerializeField] private float fadeSpeed = 3f;
        [SerializeField] private float hideDelay = 1.5f;

        private float fullSince;

        private void Update()
        {
            float value = stamina != null ? stamina.Normalized : 1f;

            if (fill != null)
            {
                Vector2 max = fill.anchorMax;
                max.x = value;
                fill.anchorMax = max;
            }

            if (fillImage != null)
            {
                fillImage.color = stamina != null && stamina.IsExhausted ? exhaustedColor : normalColor;
            }

            if (group != null)
            {
                bool full = value >= 0.999f;
                if (!full) fullSince = Time.time;
                float targetAlpha = full && Time.time - fullSince > hideDelay ? 0f : 1f;
                group.alpha = Mathf.MoveTowards(group.alpha, targetAlpha, fadeSpeed * Time.deltaTime);
            }
        }
    }
}

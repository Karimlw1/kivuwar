using TMPro;
using UnityEngine;
using KivuVita.Localization;

namespace KivuVita.UI
{
    /// <summary>
    /// Shows messages sent through HudMessages.Show(key), then fades them out.
    /// </summary>
    public class HudMessageUI : MonoBehaviour
    {
        [SerializeField] private TMP_Text label;
        [SerializeField] private float holdTime = 2.2f;
        [SerializeField] private float fadeTime = 0.6f;

        private float shownAt = -999f;

        private void OnEnable()
        {
            HudMessages.Requested += Show;
        }

        private void OnDisable()
        {
            HudMessages.Requested -= Show;
        }

        private void Start()
        {
            if (label != null) label.alpha = 0f;
        }

        private void Update()
        {
            if (label == null) return;
            float age = Time.unscaledTime - shownAt;
            label.alpha = age < holdTime ? 1f : Mathf.Clamp01(1f - (age - holdTime) / fadeTime);
        }

        private void Show(string key)
        {
            if (label == null) return;
            label.text = key.StartsWith("#") ? key.Substring(1) : Loc.Get(key);
            shownAt = Time.unscaledTime;
        }
    }
}

using TMPro;
using UnityEngine;
using KivuVita.Localization;
using KivuVita.Player;

namespace KivuVita.UI
{
    /// <summary>
    /// Shows "[E] Open door" (or the French text) when Lwano looks at something usable.
    /// Put this on the HUD canvas, not on the label itself, because the label is hidden when unused.
    /// </summary>
    public class InteractionPromptUI : MonoBehaviour
    {
        [SerializeField] private Interactor interactor;
        [SerializeField] private TMP_Text label;
        [SerializeField] private string keyHint = "E";

        private string shownKey;
        private IInteractable shownTarget;

        private void OnEnable()
        {
            Loc.LanguageChanged += ForceRefresh;
        }

        private void OnDisable()
        {
            Loc.LanguageChanged -= ForceRefresh;
        }

        private void Update()
        {
            if (label == null) return;

            IInteractable target = interactor != null ? interactor.Current : null;
            string key = target != null ? target.GetPromptKey() : null;

            if (string.IsNullOrEmpty(key))
            {
                if (label.gameObject.activeSelf) label.gameObject.SetActive(false);
                shownKey = null;
                shownTarget = null;
                return;
            }

            if (!label.gameObject.activeSelf) label.gameObject.SetActive(true);

            if (key != shownKey || target != shownTarget)
            {
                shownKey = key;
                shownTarget = target;
                string text = target is IPromptText custom ? custom.GetPromptText() : Loc.Get(key);
                label.text = $"[{keyHint}]  {text}";
            }
        }

        private void ForceRefresh()
        {
            shownKey = null;
        }
    }
}

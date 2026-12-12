using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using KivuVita.Localization;
using KivuVita.Player;

namespace KivuVita.Combat
{
    /// <summary>On each soldier: while he is arresting Lwano, E = give up. They take him (game over: back to the last save).</summary>
    public class KatanyamaArrest : MonoBehaviour, IInteractable, IPromptText
    {
        private static bool captured;

        public string GetPromptKey() => "interact.give_up";
        public string GetPromptText() => Loc.Get("interact.give_up");

        public bool CanInteract(Interactor interactor)
        {
            var c = GetComponent<NpcCombat>();
            return !captured && c != null && c.Arresting && c.Target == CombatEvents.Player;
        }

        public void Interact(Interactor interactor)
        {
            if (captured) return;
            captured = true;
            var runner = new GameObject("Captured").AddComponent<CaptureScreen>();
            runner.StartCoroutine(runner.Run());
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => captured = false;

        private class CaptureScreen : MonoBehaviour
        {
            public IEnumerator Run()
            {
                DontDestroyOnLoad(gameObject);
                var input = FindFirstObjectByType<PlayerInputReader>();
                if (input != null) input.SetGameplayInputEnabled(false);
                var canvas = new GameObject("UI", typeof(Canvas), typeof(CanvasScaler)).GetComponent<Canvas>();
                canvas.transform.SetParent(transform, false);
                canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 190;
                var cs = canvas.GetComponent<CanvasScaler>(); cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; cs.referenceResolution = new Vector2(1920f, 1080f);
                var bg = new GameObject("Black", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
                bg.transform.SetParent(canvas.transform, false);
                var r = (RectTransform)bg.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
                bg.GetComponent<Image>().color = Color.black;
                var g = bg.GetComponent<CanvasGroup>(); g.alpha = 0f;
                var t = new GameObject("Text", typeof(RectTransform), typeof(TMPro.TextMeshProUGUI));
                t.transform.SetParent(bg.transform, false);
                var tr = (RectTransform)t.transform; tr.anchorMin = new Vector2(0.1f, 0.35f); tr.anchorMax = new Vector2(0.9f, 0.65f); tr.offsetMin = tr.offsetMax = Vector2.zero;
                var text = t.GetComponent<TMPro.TextMeshProUGUI>();
                text.alignment = TMPro.TextAlignmentOptions.Center; text.fontSize = 38f;
                text.text = "<b>" + Loc.Get("capture.title") + "</b>\n\n<size=70%>" + Loc.Get("capture.body") + "</size>";
                for (float a = 0f; a < 1f; a += Time.unscaledDeltaTime / 1.5f) { g.alpha = a; yield return null; }
                g.alpha = 1f;
                yield return new WaitForSecondsRealtime(4.5f);
                captured = false;
                var save = Saving.SaveManager.Instance;
                if (save != null && Saving.SaveManager.HasSave) save.LoadGame();
                else if (save != null) save.RestartScene();
                else UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
                yield return new WaitForSecondsRealtime(1f);
                Destroy(gameObject);
            }
        }
    }
}

using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Video;

namespace KivuVita.Story
{
    /// <summary>
    /// The NSG logo video (Resources/Video/NSG_Logo), full screen on top of everything from the very first frame.
    /// While it plays, the game keeps loading and preparing the opening behind it. Space/Enter/A skips.
    /// </summary>
    public class NsgLogo : MonoBehaviour
    {
        public bool Done { get; private set; }
        /// <summary>The logo can't end before this is true (the scene behind it is still getting ready).</summary>
        public System.Func<bool> HoldWhile;

        private VideoPlayer vp;
        private RenderTexture rt;
        private CanvasGroup group;

        /// <summary>Starts the logo now and returns at once.</summary>
        public static NsgLogo Show()
        {
            var go = new GameObject("NSG_Logo", typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
            DontDestroyOnLoad(go);
            var canvas = go.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 32000;
            var logo = go.AddComponent<NsgLogo>();
            logo.group = go.GetComponent<CanvasGroup>(); logo.group.blocksRaycasts = true;
            var bg = new GameObject("Black", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            bg.transform.SetParent(go.transform, false); bg.color = Color.black; Fill(bg.rectTransform);
            var view = new GameObject("Video", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
            view.transform.SetParent(go.transform, false);
            var raw = view.GetComponent<RawImage>(); Fill(raw.rectTransform); raw.color = new Color(1f, 1f, 1f, 0f);
            var fit = view.GetComponent<AspectRatioFitter>(); fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent; fit.aspectRatio = 16f / 9f;
            logo.StartCoroutine(logo.Run(raw, fit));
            return logo;
        }

        /// <summary>Plays the logo and waits for it.</summary>
        public static IEnumerator Play()
        {
            NsgLogo l = Show();
            while (!l.Done) yield return null;
        }

        private IEnumerator Run(RawImage raw, AspectRatioFitter fit)
        {
            var clip = Resources.Load<VideoClip>("Video/NSG_Logo");
            float shown = 0f;
            if (clip != null)
            {
                rt = new RenderTexture((int)Mathf.Max(16, clip.width), (int)Mathf.Max(16, clip.height), 0) { name = "NSG_Logo_RT" };
                fit.aspectRatio = clip.height > 0 ? (float)clip.width / clip.height : 16f / 9f;
                raw.texture = rt;
                vp = gameObject.AddComponent<VideoPlayer>();
                var audio = KivuVita.Audio.QuietSource.Add(gameObject); audio.playOnAwake = false;
                vp.playOnAwake = false; vp.clip = clip; vp.isLooping = false;
                vp.renderMode = VideoRenderMode.RenderTexture; vp.targetTexture = rt;
                vp.audioOutputMode = VideoAudioOutputMode.AudioSource; vp.SetTargetAudioSource(0, audio);
                vp.Prepare();
                for (float t = 0f; !vp.isPrepared && t < 4f; t += Time.unscaledDeltaTime) yield return null;
                vp.Play();
                yield return null;
                raw.color = Color.white;
                float length = (float)clip.length + 0.2f;
                for (; shown < length; shown += Time.unscaledDeltaTime)
                {
                    if (shown > 0.5f && Skip()) break;
                    yield return null;
                }
                if (vp != null) vp.Pause();
            }
            // Still loading behind it? Stay on the last frame of the logo until the opening is ready.
            for (float t = 0f; HoldWhile != null && HoldWhile() && t < 20f; t += Time.unscaledDeltaTime) yield return null;
            for (float t = 0f; t < 0.35f; t += Time.unscaledDeltaTime) { raw.color = new Color(1f, 1f, 1f, 1f - t / 0.35f); yield return null; }
            Done = true;
            yield return null;
            Destroy(gameObject);
        }

        private static bool Skip()
        {
            var k = Keyboard.current; var g = Gamepad.current;
            return (k != null && (k.spaceKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame)) || (g != null && g.buttonSouth.wasPressedThisFrame);
        }

        private static void Fill(RectTransform r) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; }

        private void OnDestroy() { if (rt != null) rt.Release(); }
    }
}

using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using KivuVita.Localization;
using KivuVita.Saving;
using KivuVita.Survival;

namespace KivuVita.Player
{
    /// <summary>
    /// When Lwano dies: a heavy fall sound, a heartbeat and ringing ears, the world slows and goes black,
    /// "You did not survive", and about 3 seconds later he is back at the last checkpoint. No scene reload
    /// (that takes half a minute): SaveManager.ReloadInPlace puts the checkpoint back in the same scene.
    /// </summary>
    public class PlayerDeathHandler : MonoBehaviour
    {
        [SerializeField] private Health health;
        [SerializeField] private PlayerInputReader input;
        [SerializeField] private PlayerMotor motor;
#pragma warning disable CS0414   // kept so the scene keeps its saved value; the death now takes about 3 s
        [SerializeField] private float delayBeforeReload = 3.5f;
#pragma warning restore CS0414

        private CanvasGroup black;
        private TMP_Text text;
        private AudioSource sound;
        private bool dying;

        private void OnEnable() { if (health != null) health.Died += HandleDeath; }
        private void OnDisable() { if (health != null) health.Died -= HandleDeath; }

        private void HandleDeath()
        {
            if (dying) return;
            dying = true;
            StartCoroutine(DeathThenCheckpoint());
        }

        private IEnumerator DeathThenCheckpoint()
        {
            if (black == null) BuildUi();
            var car = KivuVita.Vehicles.CarController.Driving;
            if (car != null) car.ForceExit();
            if (input != null) input.SetGameplayInputEnabled(false);
            if (motor != null) motor.SetMovementEnabled(false);
            sound.PlayOneShot(DeathClip(), 1f);

            // The world slows while it goes dark.
            Time.timeScale = 0.35f;
            for (float t = 0f; t < 1.3f; t += Time.unscaledDeltaTime) { black.alpha = Mathf.SmoothStep(0f, 1f, t / 1.3f); yield return null; }
            black.alpha = 1f;
            Time.timeScale = 1f;
            text.text = Loc.Get("msg.died");
            for (float t = 0f; t < 0.4f; t += Time.unscaledDeltaTime) { text.alpha = t / 0.4f; yield return null; }
            yield return new WaitForSecondsRealtime(1.1f);

            // Back to the checkpoint, in place.
            SaveManager saves = SaveManager.Instance;
            if (saves != null)
            {
                if (SaveManager.HasSave) saves.ReloadInPlace();
                else { saves.RestartScene(); yield break; }
            }
            if (health != null && health.IsDead) health.SetCurrent(health.Max * 0.5f);
            if (motor != null) motor.SetMovementEnabled(true);
            if (input != null) input.SetGameplayInputEnabled(true);
            dying = false;
            for (float t = 0f; t < 0.3f; t += Time.unscaledDeltaTime) { text.alpha = 1f - t / 0.3f; yield return null; }
            text.alpha = 0f;
            for (float t = 0f; t < 0.9f; t += Time.unscaledDeltaTime) { black.alpha = 1f - t / 0.9f; yield return null; }
            black.alpha = 0f;
        }

        private void BuildUi()
        {
            var go = new GameObject("Death_UI", typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(transform, false);
            var c = go.GetComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = 300;
            var sc = go.GetComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920f, 1080f); sc.matchWidthOrHeight = 1f;
            var b = new GameObject("Black", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            b.transform.SetParent(go.transform, false);
            var r = (RectTransform)b.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
            b.GetComponent<Image>().color = Color.black; b.GetComponent<Image>().raycastTarget = false;
            black = b.GetComponent<CanvasGroup>(); black.alpha = 0f; black.blocksRaycasts = false;
            text = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            text.transform.SetParent(go.transform, false);
            var tr = text.rectTransform; tr.anchorMin = tr.anchorMax = new Vector2(0.5f, 0.5f); tr.sizeDelta = new Vector2(1400f, 120f);
            text.fontSize = 52f; text.fontStyle = FontStyles.Bold; text.characterSpacing = 6f; text.alignment = TextAlignmentOptions.Center;
            text.color = new Color(0.82f, 0.07f, 0.09f); text.alpha = 0f;
            sound = KivuVita.Audio.QuietSource.Add(go); sound.spatialBlend = 0f; sound.ignoreListenerPause = true;
        }

        private static AudioClip clip;

        /// <summary>A body hitting the ground, two slow heartbeats and ringing ears. Made in code.</summary>
        private static AudioClip DeathClip()
        {
            if (clip != null) return clip;
            const int rate = 22050; int n = rate * 3;
            var d = new float[n]; var rnd = new System.Random(11);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float noise = (float)rnd.NextDouble() * 2f - 1f;
                float thud = Mathf.Sin(2f * Mathf.PI * 55f * t) * Mathf.Exp(-t * 9f) * 0.9f + noise * Mathf.Exp(-t * 30f) * 0.35f;
                float beat = 0f;
                foreach (float at in new[] { 0.7f, 1.55f })
                {
                    float u = t - at;
                    if (u > 0f) beat += Mathf.Sin(2f * Mathf.PI * 48f * u) * Mathf.Exp(-u * 14f) * 0.7f;
                    u = t - at - 0.18f;
                    if (u > 0f) beat += Mathf.Sin(2f * Mathf.PI * 42f * u) * Mathf.Exp(-u * 16f) * 0.45f;
                }
                float ring = Mathf.Sin(2f * Mathf.PI * 3600f * t) * 0.05f * Mathf.Clamp01(t * 3f) * Mathf.Exp(-t * 0.8f);
                d[i] = Mathf.Clamp(thud + beat + ring, -1f, 1f);
            }
            clip = AudioClip.Create("Death", n, 1, rate, false); clip.SetData(d, 0);
            return clip;
        }
    }
}

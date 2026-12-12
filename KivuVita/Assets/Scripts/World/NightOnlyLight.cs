using UnityEngine;

namespace KivuVita.World
{
    /// <summary>
    /// Street lamp that switches on at dusk and off at dawn. Each lamp has its own small delay so they
    /// don't all switch at the same instant. Optionally swaps the lamp head between a glowing and an
    /// unlit material. Works with FlickeringLight on the same light.
    /// </summary>
    public class NightOnlyLight : MonoBehaviour
    {
        [SerializeField] private Light lightSource;
        [SerializeField] private Renderer lampRenderer;
        [SerializeField] private Material onMaterial;
        [SerializeField] private Material offMaterial;
        [Tooltip("Electrical hum, playing only while the lamp is lit.")]
        [SerializeField] private AudioSource hum;
        [Tooltip("Night amount (0-1) at which this lamp turns on. A random spread is added per lamp.")]
        [SerializeField] private float switchAt = 0.45f;
        [SerializeField] private float randomSpread = 0.2f;

        private float threshold;
        private bool? isOn;
        private float nextCheck;

        private void Awake()
        {
            if (lightSource == null) lightSource = GetComponent<Light>();
            threshold = Mathf.Clamp01(switchAt + Random.Range(0f, randomSpread));
        }

        private void Update()
        {
            if (Time.time < nextCheck) return;
            nextCheck = Time.time + 0.5f;

            TimeOfDay time = TimeOfDay.Instance;
            bool on = time == null || time.NightAmount >= threshold;
            if (isOn == on) return;
            isOn = on;

            if (lightSource != null) lightSource.enabled = on;
            // The lamp hum is a 2-second loop: heard all night it became a disturbing tick. Lamps are silent now.
            if (hum != null && hum.isPlaying) hum.Stop();
            if (lampRenderer != null)
            {
                Material m = on ? onMaterial : offMaterial;
                if (m != null) lampRenderer.sharedMaterial = m;
            }
        }
    }
}

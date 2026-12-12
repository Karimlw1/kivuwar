using UnityEngine;

namespace KivuVita.Story
{
    /// <summary>An oil-lamp flame: the light breathes and flickers a little.</summary>
    public class LampFlicker : MonoBehaviour
    {
        private Light lamp; private float baseIntensity; private float seed;
        private void Awake() { lamp = GetComponent<Light>(); baseIntensity = lamp != null ? lamp.intensity : 1f; seed = Random.value * 10f; }
        private void Update()
        {
            if (lamp == null) return;
            float n = Mathf.PerlinNoise(seed, Time.unscaledTime * 7f);
            lamp.intensity = baseIntensity * (0.82f + 0.3f * n);
        }
    }
}

using UnityEngine;

namespace KivuVita.Environment
{
    /// <summary>
    /// Makes a light flicker and occasionally drop out, for unstable electricity.
    /// Cheap enough for integrated graphics: it only changes the intensity value.
    /// </summary>
    [RequireComponent(typeof(Light))]
    public class FlickeringLight : MonoBehaviour
    {
        [Tooltip("How much the brightness wavers (0 = steady, 1 = strong).")]
        [Range(0f, 1f)]
        [SerializeField] private float flickerAmount = 0.25f;
        [SerializeField] private float flickerSpeed = 8f;
        [Tooltip("Chance per second of a short power dip.")]
        [SerializeField] private float dropoutChancePerSecond = 0.15f;
        [SerializeField] private Vector2 dropoutDuration = new Vector2(0.05f, 0.4f);

        private Light lightSource;
        private float baseIntensity;
        private float noiseSeed;
        private float dropoutUntil;

        private void Awake()
        {
            lightSource = GetComponent<Light>();
            baseIntensity = lightSource.intensity;
            noiseSeed = Random.value * 100f;
        }

        private void Update()
        {
            if (!lightSource.enabled) return;

            float noise = Mathf.PerlinNoise(noiseSeed, Time.time * flickerSpeed);
            float intensity = baseIntensity * (1f - flickerAmount * noise);

            if (Time.time < dropoutUntil)
            {
                intensity = baseIntensity * 0.05f;
            }
            else if (Random.value < dropoutChancePerSecond * Time.deltaTime)
            {
                dropoutUntil = Time.time + Random.Range(dropoutDuration.x, dropoutDuration.y);
            }

            lightSource.intensity = intensity;
        }
    }
}

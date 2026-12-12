using UnityEngine;
using KivuVita.World;

namespace KivuVita.Audio
{
    /// <summary>
    /// Background sound of the world. Night layers (night bed, crickets, insects) fade in as it gets dark,
    /// the day layer (birds and nature) at dawn, and the wind rises and falls in slow gusts.
    /// All layers are 2D loops started at random points so they never line up the same way twice.
    /// </summary>
    public class AmbienceController : MonoBehaviour
    {
        [SerializeField] private AudioClip nightBed;
        [SerializeField] private AudioClip crickets;
        [SerializeField] private AudioClip insects;
        [SerializeField] private AudioClip wind;
        [SerializeField] private AudioClip dayNature;
        [Range(0f, 1f)] [SerializeField] private float volume = 0.8f;

        private AudioSource night, cricket, insect, windSource, day;

        /// <summary>Global ambience volume (settings menu later).</summary>
        public static float Volume = 1f;

        private void Start()
        {
            night = Layer(nightBed);
            cricket = Layer(crickets);
            insect = Layer(insects);
            windSource = Layer(wind);
            day = Layer(dayNature);
        }

        private AudioSource Layer(AudioClip clip)
        {
            if (clip == null) return null;
            var s = KivuVita.Audio.QuietSource.Add(gameObject); s.playOnAwake = false;
            s.clip = clip;
            s.loop = true;
            s.spatialBlend = 0f;
            s.priority = 0;          // the background never loses its voice to other sounds
            s.volume = 0f;
            s.playOnAwake = false;
            s.time = Random.Range(0f, clip.length * 0.9f);
            s.Play();
            return s;
        }

        private void Update()
        {
            float nightAmount = TimeOfDay.Instance != null ? TimeOfDay.Instance.NightAmount : 1f;
            float master = volume * Volume;
            float gust = 0.55f + 0.45f * Mathf.PerlinNoise(Time.time * 0.07f, 3.1f);
            // Rain quiets the crickets and insects; storms bring the wind up.
            float rain = WeatherController.RainAmount, windUp = 1f + 1.3f * WeatherController.WindAmount;
            Set(night, 0.9f * nightAmount * (1f - 0.4f * rain) * master);
            Set(cricket, 0.7f * nightAmount * (1f - 0.85f * rain) * master);
            Set(insect, 0.45f * Mathf.Clamp01(nightAmount * 1.3f - 0.2f) * (1f - 0.9f * rain) * master);
            Set(windSource, Mathf.Min(1f, (0.35f + 0.25f * (1f - nightAmount)) * gust * windUp) * master);
            Set(day, 0.8f * (1f - nightAmount) * (1f - 0.7f * rain) * master);
        }

        private static void Set(AudioSource s, float v)
        {
            if (s != null) s.volume = Mathf.MoveTowards(s.volume, v, Time.deltaTime * 0.5f);
        }
    }
}

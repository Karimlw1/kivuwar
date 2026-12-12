using UnityEngine;
using KivuVita.World;

namespace KivuVita.Audio
{
    /// <summary>
    /// The war in the distance: gunshots, bursts of gunfire, people shouting in panic, dogs barking.
    /// Each sound plays at a random time, from a random direction 70-200 m away, muffled by distance.
    /// Story scripts raise or lower Intensity (0 = calm, 1 = the attack is close).
    /// </summary>
    public class DistantEvents : MonoBehaviour
    {
        [SerializeField] private AudioClip[] singleShots = new AudioClip[0];
        [SerializeField] private AudioClip[] bursts = new AudioClip[0];
        [SerializeField] private AudioClip[] crowd = new AudioClip[0];
        [SerializeField] private AudioClip[] dogs = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float intensity = 0.5f;
        [Tooltip("Only at night (Act I). Untick for daytime scenes.")]
        [SerializeField] private bool nightOnly = true;
        [Range(0f, 1f)] [SerializeField] private float volume = 1f;

        private float nextGun, nextCrowd, nextDog;

        public static float Volume = 1f;
        public float Intensity { get => intensity; set => intensity = Mathf.Clamp01(value); }

        private void Start()
        {
            nextGun = Time.time + Random.Range(2f, 6f);
            nextCrowd = Time.time + Random.Range(15f, 30f);
            nextDog = Time.time + Random.Range(4f, 10f);
        }

        private void Update()
        {
            if (nightOnly && TimeOfDay.Instance != null && TimeOfDay.Instance.NightAmount < 0.3f) return;
            float k = Mathf.Lerp(2.5f, 0.5f, intensity);   // higher intensity = shorter gaps
            if (Time.time > nextGun)
            {
                bool burst = Random.value < 0.35f + intensity * 0.3f && bursts.Length > 0;
                PlayFar(burst ? Pick(bursts) : Pick(singleShots), Random.Range(80f, 200f), 1f);
                // Sometimes an answering shot from another direction.
                if (Random.value < 0.3f) Invoke(nameof(AnswerShot), Random.Range(0.6f, 2.5f));
                nextGun = Time.time + Random.Range(6f, 25f) * k;
            }
            if (Time.time > nextCrowd && crowd.Length > 0)
            {
                PlayFar(Pick(crowd), Random.Range(70f, 160f), 0.8f);
                nextCrowd = Time.time + Random.Range(25f, 60f) * k;
            }
            if (Time.time > nextDog && dogs.Length > 0)
            {
                PlayFar(Pick(dogs), Random.Range(40f, 120f), 0.9f);
                nextDog = Time.time + Random.Range(8f, 25f);
            }
        }

        private void AnswerShot() => PlayFar(Pick(singleShots), Random.Range(90f, 200f), 0.9f);

        private static AudioClip Pick(AudioClip[] set) => set.Length == 0 ? null : set[Random.Range(0, set.Length)];

        private void PlayFar(AudioClip clip, float distance, float vol)
        {
            if (clip == null) return;
            Transform listener = Camera.main != null ? Camera.main.transform : transform;
            float a = Random.Range(0f, Mathf.PI * 2f);
            Vector3 pos = listener.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * distance + Vector3.up * 8f;
            var go = new GameObject("Distant_Sound");
            go.transform.position = pos;
            var s = KivuVita.Audio.QuietSource.Add(go); s.playOnAwake = false;
            s.clip = clip;
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = 30f;
            s.maxDistance = 450f;
            s.dopplerLevel = 0f;
            s.pitch = Random.Range(0.9f, 1.08f);
            s.volume = vol * volume * Volume;
            var lp = s.gameObject.AddComponent<AudioLowPassFilter>();
            lp.cutoffFrequency = Mathf.Lerp(5000f, 1200f, Mathf.InverseLerp(40f, 200f, distance));   // far = muffled
            s.Play();
            Destroy(go, clip.length / s.pitch + 0.2f);
        }
    }
}

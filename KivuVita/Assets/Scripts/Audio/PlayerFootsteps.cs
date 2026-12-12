using UnityEngine;
using KivuVita.Player;

namespace KivuVita.Audio
{
    /// <summary>
    /// Footsteps that follow Lwano's real stride and the ground under him: soil, stones, grass and road come
    /// from the terrain's texture at that spot; floors, the bridge and wood come from the collider's name.
    /// Crouching is quiet, sprinting is loud. Also plays a landing thump after a jump.
    /// </summary>
    public class PlayerFootsteps : MonoBehaviour
    {
        public enum Surface { Soil, Stones, Grass, Road, Wood, Concrete }

        [SerializeField] private PlayerMotor motor;
        [SerializeField] private AudioClip[] steps = new AudioClip[0];
        [SerializeField] private AudioClip[] grassSteps = new AudioClip[0];
        [SerializeField] private AudioClip[] woodSteps = new AudioClip[0];
        [SerializeField] private AudioClip[] concreteSteps = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float volume = 0.6f;

        private AudioSource source;
        private AudioLowPassFilter lowPass;
        private float distance;
        private bool wasGrounded = true;
        private Vector3 lastPos;
        private int lastIndex = -1;

        public static float Volume = 1f;

        private void Awake()
        {
            if (motor == null) motor = GetComponent<PlayerMotor>();
            source = KivuVita.Audio.QuietSource.Add(gameObject); source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.playOnAwake = false;
            lowPass = source.gameObject.AddComponent<AudioLowPassFilter>();
            lowPass.cutoffFrequency = 22000f;
            lastPos = transform.position;
        }

        private void Update()
        {
            if (motor == null) return;
            Vector3 p = transform.position;
            Vector3 delta = p - lastPos;
            lastPos = p;
            delta.y = 0f;

            bool grounded = motor.IsGrounded;
            if (grounded && !wasGrounded) Step(1.2f);   // landing
            wasGrounded = grounded;
            if (!grounded) return;

            distance += delta.magnitude;
            float stride = motor.IsCrouching ? 0.55f : motor.IsSprinting ? 1.3f : 0.78f;
            if (distance >= stride)
            {
                distance = 0f;
                Step(motor.IsCrouching ? 0.35f : motor.IsSprinting ? 1f : 0.65f);
            }
        }

        private void Step(float loudness)
        {
            Surface surface = DetectSurface();
            AudioClip[] set = steps;
            float pitch = 1f, vol = 1f, cutoff = 22000f;
            switch (surface)
            {
                case Surface.Grass: if (grassSteps.Length > 0) set = grassSteps; else { vol = 0.6f; cutoff = 2500f; pitch = 0.95f; } break;
                case Surface.Stones: pitch = 1.12f; vol = 1.1f; break;
                case Surface.Road: pitch = 1.04f; break;
                case Surface.Wood: if (woodSteps.Length > 0) set = woodSteps; else { pitch = 0.8f; cutoff = 3500f; vol = 0.9f; } break;
                case Surface.Concrete: if (concreteSteps.Length > 0) set = concreteSteps; else { pitch = 1.25f; cutoff = 6000f; vol = 0.8f; } break;
            }
            if (set.Length == 0) return;
            int i = Random.Range(0, set.Length);
            if (set.Length > 1 && i == lastIndex) i = (i + 1) % set.Length;
            lastIndex = i;
            source.pitch = pitch * Random.Range(0.93f, 1.07f);
            lowPass.cutoffFrequency = cutoff;
            source.PlayOneShot(set[i], loudness * vol * volume * Volume * Random.Range(0.85f, 1f));
        }

        private Surface DetectSurface()
        {
            if (!Physics.Raycast(transform.position + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 1.5f, ~(1 << 2), QueryTriggerInteraction.Ignore))
                return Surface.Soil;
            if (hit.collider is TerrainCollider tc)
            {
                Terrain t = tc.GetComponent<Terrain>();
                TerrainData d = t.terrainData;
                Vector3 local = hit.point - t.transform.position;
                int x = Mathf.Clamp(Mathf.FloorToInt(local.x / d.size.x * d.alphamapWidth), 0, d.alphamapWidth - 1);
                int z = Mathf.Clamp(Mathf.FloorToInt(local.z / d.size.z * d.alphamapHeight), 0, d.alphamapHeight - 1);
                float[,,] a = d.GetAlphamaps(x, z, 1, 1);
                int best = 0;
                for (int l = 1; l < a.GetLength(2); l++) if (a[0, 0, l] > a[0, 0, best]) best = l;
                return best == 1 ? Surface.Stones : best == 2 ? Surface.Grass : best == 3 ? Surface.Road : Surface.Soil;
            }
            string n = hit.collider.name;
            if (n.Contains("Deck") || n.Contains("Floor") || n.Contains("Steps") || n.Contains("Veranda") || n.Contains("Parapet")) return Surface.Concrete;
            if (n.Contains("Wood") || n.Contains("Plank") || n.Contains("Table") || n.Contains("Bed") || n.Contains("Crate")) return Surface.Wood;
            return Surface.Soil;
        }
    }
}

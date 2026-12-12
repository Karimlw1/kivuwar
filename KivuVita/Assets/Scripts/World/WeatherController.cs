using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace KivuVita.World
{
    public enum WeatherType { Clear, Cloudy, Drizzle, Rain, Storm }

    /// <summary>
    /// Weather on top of the day-night cycle. Blends between Clear, Cloudy, Drizzle, Rain and Storm:
    /// darker, greyer light and sky, thicker mist, rain that stops on roofs and splashes, wet shiny ground and
    /// growing puddles, lightning that lights the whole town, thunder delayed by distance, and rain on tin when
    /// Lwano stands under a roof. Runs after TimeOfDay each frame and adjusts what it set.
    ///
    /// Story scripts: WeatherController.Instance.SetWeather(WeatherType.Storm) and SetAuto(false) to keep it.
    /// Dev key: F8 = next weather (quick blend).
    /// </summary>
    [DefaultExecutionOrder(-40)]
    public class WeatherController : MonoBehaviour
    {
        public static WeatherController Instance { get; private set; }
        /// <summary>0-1, read by the ambience (crickets go quiet in the rain).</summary>
        public static float RainAmount;
        /// <summary>0-1, read by the ambience (wind louder in storms).</summary>
        public static float WindAmount;

        [Header("Weather")]
        [SerializeField] private WeatherType startWeather = WeatherType.Cloudy;
        [Tooltip("Let the weather change by itself (story scripts can turn this off).")]
        [SerializeField] private bool autoChange = true;
        [Tooltip("Seconds a weather lasts before it may change (min, max).")]
        [SerializeField] private Vector2 holdSeconds = new Vector2(150f, 360f);
        [Tooltip("Seconds to blend from one weather to the next.")]
        [SerializeField] private float blendSeconds = 45f;
        [SerializeField] private bool devKeys = true;

        [Header("Rain")]
        [SerializeField] private ParticleSystem rain;
        [SerializeField] private ParticleSystem splash;
        [SerializeField] private float maxRainRate = 3200f;
        [SerializeField] private float fallSpeed = 16f;
        [SerializeField] private float spawnHeight = 12f;

        [Header("Lightning and thunder")]
        [SerializeField] private Light lightning;
        [SerializeField] private AudioClip[] thunderDistant;
        [SerializeField] private AudioClip[] thunderClose;

        [Header("Rain sound")]
        [SerializeField] private AudioClip rainLight;
        [SerializeField] private AudioClip rainHeavy;
        [SerializeField] private AudioClip rainRoof;
        [Range(0f, 1f)] [SerializeField] private float volume = 0.85f;

        [Header("Wet surfaces")]
        [SerializeField] private List<Material> wetMaterials = new List<Material>();

        // cloud, rain, wind, storm for each weather
        private static readonly Vector4[] Profiles =
        {
            new Vector4(0.0f, 0.0f, 0.2f, 0f),    // Clear
            new Vector4(0.7f, 0.0f, 0.4f, 0f),    // Cloudy
            new Vector4(0.85f, 0.25f, 0.35f, 0f), // Drizzle
            new Vector4(0.95f, 0.7f, 0.6f, 0f),   // Rain
            new Vector4(1.0f, 1.0f, 1.0f, 1f),    // Storm
        };

        private Vector4 now, goal;
        private float blendRate, holdTimer, wet, flash, roofed;
        private Vector3 windDir = new Vector3(1f, 0f, 0.4f).normalized;
        private Transform follow, player;
        private AudioSource lightSrc, heavySrc, roofSrc;
        private AudioLowPassFilter lightLp, heavyLp;
        private readonly List<AudioSource> thunderPool = new List<AudioSource>();
        private Coroutine storming;

        private struct MatState { public Material mat; public float smooth; public Color color; public bool metal; }
        private readonly List<MatState> mats = new List<MatState>();
        private readonly List<(Transform t, Vector3 scale, Renderer r)> puddles = new List<(Transform, Vector3, Renderer)>();
        private TerrainLayer[] terrainLayers;
        private float[] terrainSmooth;
        private Vector4[] terrainRemap;
        private float lastWetApplied = -1f;

        public WeatherType Current { get; private set; }

        private void Awake()
        {
            Instance = this;
            Current = startWeather;
            now = goal = Profiles[(int)startWeather];
            wet = now.y > 0.1f ? 0.6f : 0f;
            blendRate = 1f / Mathf.Max(1f, blendSeconds);
            holdTimer = Random.Range(holdSeconds.x, holdSeconds.y);
        }

        private void Start()
        {
            Camera cam = Camera.main;
            follow = cam != null ? cam.transform : transform;
            GameObject p = GameObject.FindWithTag("Player");
            if (p == null) p = GameObject.Find("Player_Lwano");
            player = p != null ? p.transform : follow;

            lightSrc = Loop("Rain_Light", rainLight, out lightLp);
            heavySrc = Loop("Rain_Heavy", rainHeavy, out heavyLp);
            roofSrc = Loop("Rain_Roof", rainRoof, out _);
            for (int i = 0; i < 3; i++)
            {
                var s = KivuVita.Audio.QuietSource.Add(gameObject); s.playOnAwake = false;
                s.playOnAwake = false; s.spatialBlend = 0f;
                thunderPool.Add(s);
            }

            foreach (Material m in wetMaterials)
            {
                if (m == null || !m.HasProperty("_Smoothness")) continue;
                string n = m.name;
                mats.Add(new MatState
                {
                    mat = m, smooth = m.GetFloat("_Smoothness"),
                    color = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white,
                    metal = n.Contains("Roof") || n.Contains("Metal"),
                });
            }
            foreach (Renderer r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (r.gameObject.name == "Puddle") puddles.Add((r.transform, r.transform.localScale, r));
            Terrain terrain = Terrain.activeTerrain;
            if (terrain != null && terrain.terrainData != null)
            {
                terrainLayers = terrain.terrainData.terrainLayers;
                terrainSmooth = new float[terrainLayers.Length];
                terrainRemap = new Vector4[terrainLayers.Length];
                for (int i = 0; i < terrainLayers.Length; i++)
                {
                    if (terrainLayers[i] == null) continue;
                    terrainSmooth[i] = terrainLayers[i].smoothness;
                    terrainRemap[i] = terrainLayers[i].diffuseRemapMax;
                }
            }
            ApplyWet(true);
        }

        private AudioSource Loop(string name, AudioClip clip, out AudioLowPassFilter lp)
        {
            lp = null;
            if (clip == null) return null;
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var s = KivuVita.Audio.QuietSource.Add(go); s.playOnAwake = false;
            s.clip = clip; s.loop = true; s.spatialBlend = 0f; s.volume = 0f; s.playOnAwake = false; s.priority = 1;
            s.time = Random.Range(0f, clip.length * 0.9f);
            s.Play();
            lp = s.gameObject.AddComponent<AudioLowPassFilter>();
            lp.cutoffFrequency = 22000f;
            return s;
        }

        private void OnDisable() => RestoreSurfaces();
        private void OnApplicationQuit() => RestoreSurfaces();
        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            RainAmount = WindAmount = 0f;
        }

        // ------------------------------------------------------------------ story API

        /// <summary>Change the weather. blend: seconds to get there (negative = the normal blend time, 0 = at once).</summary>
        public void SetWeather(WeatherType type, float blend = -1f)
        {
            Current = type;
            goal = Profiles[(int)type];
            float secs = blend < 0f ? blendSeconds : blend;
            if (secs <= 0.01f) { now = goal; wet = goal.y > 0.1f ? 1f : wet; ApplyWet(true); }
            else blendRate = 1f / secs;
            holdTimer = Random.Range(holdSeconds.x, holdSeconds.y);
        }

        public void SetAuto(bool value) => autoChange = value;

        // ------------------------------------------------------------------ per frame

        private void Update()
        {
            float dt = Time.deltaTime;
            if (devKeys && Keyboard.current != null && Keyboard.current.f8Key.wasPressedThisFrame)
                SetWeather((WeatherType)(((int)Current + 1) % 5), 6f);

            if (autoChange)
            {
                holdTimer -= dt;
                if (holdTimer <= 0f) { blendRate = 1f / blendSeconds; SetWeather(NextWeather()); }
            }

            now = Vector4.MoveTowards(now, goal, blendRate * dt);
            float cloud = now.x, rainAmt = now.y, wind = now.z, storm = now.w;
            RainAmount = rainAmt; WindAmount = wind;

            // Ground gets wet quickly in rain and dries slowly afterwards.
            wet = rainAmt > 0.05f ? Mathf.MoveTowards(wet, 1f, dt * (0.01f + rainAmt * 0.03f)) : Mathf.MoveTowards(wet, 0f, dt / 300f);
            if (Mathf.Abs(wet - lastWetApplied) > 0.004f) ApplyWet(false);

            ApplyLight(cloud, rainAmt);
            UpdateRain(rainAmt, wind);
            UpdateSound(rainAmt);

            if (storm > 0.5f && storming == null) storming = StartCoroutine(Lightning());
            flash = Mathf.MoveTowards(flash, 0f, dt * 6f);
            if (lightning != null)
            {
                lightning.intensity = flash * 3.2f;
                lightning.enabled = flash > 0.01f;
            }
        }

        private WeatherType NextWeather()
        {
            float r = Random.value;
            switch (Current)
            {
                case WeatherType.Clear: return r < 0.7f ? WeatherType.Cloudy : WeatherType.Clear;
                case WeatherType.Cloudy: return r < 0.25f ? WeatherType.Clear : r < 0.65f ? WeatherType.Drizzle : WeatherType.Rain;
                case WeatherType.Drizzle: return r < 0.4f ? WeatherType.Cloudy : WeatherType.Rain;
                case WeatherType.Rain: return r < 0.35f ? WeatherType.Drizzle : r < 0.7f ? WeatherType.Storm : WeatherType.Cloudy;
                default: return r < 0.75f ? WeatherType.Rain : WeatherType.Storm;
            }
        }

        private void ApplyLight(float cloud, float rainAmt)
        {
            TimeOfDay tod = TimeOfDay.Instance;
            float dim = 1f - 0.65f * cloud - 0.1f * rainAmt;
            if (tod != null)
            {
                if (tod.Sun != null) { tod.Sun.intensity *= dim; tod.Sun.shadowStrength = 1f - 0.7f * cloud; }
                if (tod.Moon != null) { tod.Moon.intensity *= dim; tod.Moon.shadowStrength = 1f - 0.7f * cloud; }
            }

            RenderSettings.ambientSkyColor = Overcast(RenderSettings.ambientSkyColor, cloud) + Color.white * flash * 0.9f;
            RenderSettings.ambientEquatorColor = Overcast(RenderSettings.ambientEquatorColor, cloud) + Color.white * flash * 0.6f;
            RenderSettings.ambientGroundColor = Overcast(RenderSettings.ambientGroundColor, cloud) + Color.white * flash * 0.3f;

            Color fog = RenderSettings.fogColor;
            float lum = fog.grayscale;
            RenderSettings.fogColor = Color.Lerp(fog, new Color(lum, lum * 1.02f, lum * 1.06f) * 0.9f, cloud * 0.6f) + new Color(0.5f, 0.55f, 0.65f) * flash * 0.5f;
            RenderSettings.fogDensity += cloud * 0.002f + rainAmt * 0.008f;

            Material sky = tod != null ? tod.Skybox : RenderSettings.skybox;
            if (sky != null)
            {
                if (sky.HasProperty("_Exposure")) sky.SetFloat("_Exposure", sky.GetFloat("_Exposure") * (1f - 0.55f * cloud) + flash * 1.4f);
                if (sky.HasProperty("_SunSize")) sky.SetFloat("_SunSize", sky.GetFloat("_SunSize") * (1f - cloud));
                if (sky.HasProperty("_AtmosphereThickness")) sky.SetFloat("_AtmosphereThickness", Mathf.Lerp(sky.GetFloat("_AtmosphereThickness"), 2.6f, cloud * 0.6f));
                if (sky.HasProperty("_SkyTint"))
                {
                    Color t = sky.GetColor("_SkyTint");
                    sky.SetColor("_SkyTint", Color.Lerp(t, new Color(t.grayscale, t.grayscale, t.grayscale), cloud));
                }
            }
        }

        private static Color Overcast(Color c, float cloud)
        {
            float g = c.grayscale;
            return Color.Lerp(c, new Color(g, g * 1.02f, g * 1.06f), cloud * 0.7f) * (1f - 0.3f * cloud);
        }

        private void UpdateRain(float rainAmt, float wind)
        {
            if (rain == null) return;
            Vector3 windVel = windDir * (wind * wind * 6f);
            float fallTime = spawnHeight / fallSpeed;
            Vector3 ahead = follow.forward; ahead.y = 0f;
            rain.transform.position = player.position + Vector3.up * spawnHeight + ahead.normalized * 6f - windVel * fallTime;

            var em = rain.emission;
            em.rateOverTime = rainAmt * maxRainRate;
            var vol = rain.velocityOverLifetime;
            vol.x = new ParticleSystem.MinMaxCurve(windVel.x);
            vol.y = new ParticleSystem.MinMaxCurve(-fallSpeed);
            vol.z = new ParticleSystem.MinMaxCurve(windVel.z);

            // Drops take the colour of the light around them, so they never glow at night.
            Color amb = RenderSettings.ambientSkyColor * 0.7f + RenderSettings.fogColor * 0.5f;
            float b = Mathf.Clamp(amb.maxColorComponent, 0.08f, 1f);
            Color c = new Color(b * 0.9f, b * 0.95f, b, 0.22f + 0.18f * rainAmt);
            var main = rain.main;
            main.startColor = c;
            if (splash != null)
            {
                var sm = splash.main;
                sm.startColor = new Color(c.r, c.g, c.b, 0.35f);
            }
            if (rainAmt > 0.01f && !rain.isPlaying) rain.Play();
        }

        private void UpdateSound(float rainAmt)
        {
            // Under a roof? Look straight down from above Lwano's head.
            Vector3 head = player.position + Vector3.up * 1.7f;
            bool covered = Physics.Raycast(head + Vector3.up * 15f, Vector3.down, out RaycastHit hit, 14.6f, ~0, QueryTriggerInteraction.Ignore)
                           && hit.point.y > head.y + 0.2f;
            roofed = Mathf.MoveTowards(roofed, covered ? 1f : 0f, Time.deltaTime * 2f);

            float master = volume * (KivuVita.Audio.AmbienceController.Volume);
            float outdoor = 1f - 0.55f * roofed;
            Set(lightSrc, Mathf.Clamp01(rainAmt * 3f) * (1f - Mathf.Clamp01((rainAmt - 0.3f) * 1.5f) * 0.6f) * 0.7f * outdoor * master);
            Set(heavySrc, Mathf.Pow(Mathf.Clamp01((rainAmt - 0.25f) / 0.75f), 1.2f) * 0.9f * outdoor * master);
            Set(roofSrc, rainAmt * Mathf.Lerp(0.12f, 1f, roofed) * master);
            float cutoff = Mathf.Lerp(22000f, 1600f, roofed);
            if (lightLp != null) lightLp.cutoffFrequency = cutoff;
            if (heavyLp != null) heavyLp.cutoffFrequency = cutoff;
        }

        private static void Set(AudioSource s, float v)
        {
            if (s != null) s.volume = Mathf.MoveTowards(s.volume, v, Time.deltaTime * 0.4f);
        }

        // ------------------------------------------------------------------ lightning

        private IEnumerator Lightning()
        {
            while (now.w > 0.5f)
            {
                yield return new WaitForSeconds(Random.Range(5f, 18f) / Mathf.Max(0.5f, now.w));
                if (now.w <= 0.5f) break;
                bool close = Random.value < 0.15f;
                float distance = close ? Random.Range(250f, 700f) : Random.Range(900f, 4500f);
                float strength = close ? 1f : Mathf.Lerp(0.55f, 0.2f, Mathf.InverseLerp(900f, 4500f, distance));
                if (lightning != null)
                    lightning.transform.rotation = Quaternion.Euler(Random.Range(35f, 70f), Random.Range(0f, 360f), 0f);
                int pulses = Random.Range(1, 4);
                for (int i = 0; i < pulses; i++)
                {
                    flash = Mathf.Max(flash, strength * Random.Range(0.7f, 1f));
                    yield return new WaitForSeconds(Random.Range(0.05f, 0.14f));
                }
                StartCoroutine(Thunder(distance, close));
            }
            storming = null;
        }

        private IEnumerator Thunder(float distance, bool close)
        {
            yield return new WaitForSeconds(distance / 343f);
            AudioClip[] set = close && thunderClose != null && thunderClose.Length > 0 ? thunderClose : thunderDistant;
            if (set == null || set.Length == 0 || thunderPool.Count == 0) yield break;
            AudioSource s = thunderPool.Find(a => !a.isPlaying) ?? thunderPool[0];
            s.clip = set[Random.Range(0, set.Length)];
            s.pitch = close ? Random.Range(0.95f, 1.05f) : Random.Range(0.8f, 0.98f);
            s.volume = (close ? 1f : Mathf.Lerp(0.85f, 0.35f, Mathf.InverseLerp(900f, 4500f, distance))) * volume * KivuVita.Audio.AmbienceController.Volume;
            s.Play();
        }

        // ------------------------------------------------------------------ wet surfaces

        private void ApplyWet(bool force)
        {
            lastWetApplied = wet;
            foreach (MatState s in mats)
            {
                float target = s.metal ? 0.85f : 0.6f;
                s.mat.SetFloat("_Smoothness", Mathf.Lerp(s.smooth, Mathf.Max(s.smooth, target), wet));
                if (s.mat.HasProperty("_BaseColor"))
                    s.mat.SetColor("_BaseColor", s.color * Mathf.Lerp(1f, s.metal ? 0.9f : 0.72f, wet));
            }
            foreach (var p in puddles)
            {
                if (p.t == null) continue;
                float k = Mathf.Lerp(0.15f, 1.15f, Mathf.SmoothStep(0f, 1f, wet));
                p.t.localScale = new Vector3(p.scale.x * k, p.scale.y, p.scale.z * k);
                p.r.enabled = wet > 0.03f;
            }
            if (terrainLayers != null)
                for (int i = 0; i < terrainLayers.Length; i++)
                {
                    if (terrainLayers[i] == null) continue;
                    terrainLayers[i].smoothness = Mathf.Lerp(terrainSmooth[i], 0.55f, wet);
                    terrainLayers[i].diffuseRemapMax = terrainRemap[i] * Mathf.Lerp(1f, 0.75f, wet);
                }
        }

        /// <summary>Materials are shared assets: put them back exactly as they were when play stops.</summary>
        private void RestoreSurfaces()
        {
            foreach (MatState s in mats)
            {
                if (s.mat == null) continue;
                s.mat.SetFloat("_Smoothness", s.smooth);
                if (s.mat.HasProperty("_BaseColor")) s.mat.SetColor("_BaseColor", s.color);
            }
            if (terrainLayers != null)
                for (int i = 0; i < terrainLayers.Length; i++)
                    if (terrainLayers[i] != null)
                    {
                        terrainLayers[i].smoothness = terrainSmooth[i];
                        terrainLayers[i].diffuseRemapMax = terrainRemap[i];
                    }
        }
    }
}

using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace KivuVita.World
{
    /// <summary>
    /// Day and night cycle. Moves the sun and moon, and blends light colour, ambient light, fog, sky and
    /// post-processing between day, dusk and night. Everything is real-time and cheap (no baked lighting,
    /// one shadow-casting light at a time), so it runs on integrated graphics.
    ///
    /// Story scripts: TimeOfDay.Instance.SetTime(21f) to jump to a time, SetRunning(false) to freeze it.
    /// Dev keys: F3 = +1 hour, F4 = fast-forward on/off.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class TimeOfDay : MonoBehaviour
    {
        public static TimeOfDay Instance { get; private set; }

        [Header("Time")]
        [Tooltip("Hour of the day, 0-24 (e.g. 18.5 = 6:30 pm).")]
        [Range(0f, 24f)]
        [SerializeField] private float hour = 17.5f;
        [Tooltip("Real minutes for one full game day.")]
        [SerializeField] private float dayLengthMinutes = 24f;
        /// <summary>Real minutes for the 12 daylight hours and for the 12 night hours.</summary>
        public static float DayRealMinutes = 4f, NightRealMinutes = 2f;
        [SerializeField] private bool running = true;
        [SerializeField] private float fastForwardMultiplier = 30f;
        [Tooltip("Stop the clock when it reaches Hold At Hour (e.g. first light), until a story script moves it on.")]
        [SerializeField] private bool holdAtEnabled;
        [Range(0f, 24f)]
        [SerializeField] private float holdAtHour = 5.5f;
        [SerializeField] private bool devKeys = true;

        [Header("Lights")]
        [SerializeField] private Light sun;
        [SerializeField] private Light moon;
        [Tooltip("Compass direction the sun travels along (degrees).")]
        [SerializeField] private float sunYaw = 150f;
        [SerializeField] private float sunMaxIntensity = 1.35f;
        [SerializeField] private float moonMaxIntensity = 0.6f;
        /// <summary>Extra moonlight for a scene (the road to Goma is far from any lamp). 1 = normal.</summary>
        public static float MoonBoost = 1f;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] private static void ResetMoonBoost() => MoonBoost = 1f;

        [Header("Sky, fog and grading")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private Material skybox;
        [Tooltip("Night colour grading volume. Its weight follows the night amount.")]
        [SerializeField] private Volume nightVolume;
        [SerializeField] private float dayFogDensity = 0.0022f;
        [SerializeField] private float nightFogDensity = 0.011f;

        [Header("Colours")]
        [SerializeField] private Color sunDawnColor = new Color(1f, 0.55f, 0.3f);
        [SerializeField] private Color sunNoonColor = new Color(1f, 0.96f, 0.88f);
        [SerializeField] private Color moonColor = new Color(0.55f, 0.65f, 0.92f);
        [SerializeField] private Color daySky = new Color(0.55f, 0.62f, 0.75f);
        [SerializeField] private Color dayEquator = new Color(0.45f, 0.45f, 0.42f);
        [SerializeField] private Color dayGround = new Color(0.22f, 0.2f, 0.17f);
        [SerializeField] private Color duskTint = new Color(0.62f, 0.42f, 0.34f);
        [SerializeField] private Color nightSky = new Color(0.16f, 0.18f, 0.27f);
        [SerializeField] private Color nightEquator = new Color(0.11f, 0.11f, 0.14f);
        [SerializeField] private Color nightGround = new Color(0.05f, 0.05f, 0.05f);
        [SerializeField] private Color dayFog = new Color(0.62f, 0.7f, 0.8f);
        [SerializeField] private Color duskFog = new Color(0.55f, 0.38f, 0.3f);
        [SerializeField] private Color nightFog = new Color(0.04f, 0.05f, 0.08f);

        private bool fastForward;

        /// <summary>Current hour, 0-24.</summary>
        public float Hour => hour;
        /// <summary>0 in full daylight, 1 at full night, in between at dawn and dusk.</summary>
        public float NightAmount { get; private set; }
        public bool IsNight => NightAmount > 0.5f;
        public bool IsRunning => running;
        /// <summary>Lights and sky material, for the weather to adjust after the cycle has set them.</summary>
        public Light Sun => sun;
        public Light Moon => moon;
        public Material Skybox => skybox;

        /// <summary>Raised whenever the whole hour changes (0-23).</summary>
        public event Action<int> HourChanged;
        private int lastWholeHour = -1;

        private void Awake()
        {
            Instance = this;
            if (targetCamera == null) targetCamera = Camera.main;
            if (skybox != null)
            {
                skybox = new Material(skybox);   // runtime copy, so play mode never edits the asset
                RenderSettings.skybox = skybox;
                if (targetCamera != null) targetCamera.clearFlags = CameraClearFlags.Skybox;
            }
            Apply();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (devKeys) HandleDevKeys();

            if (running && dayLengthMinutes > 0.01f)
            {
                // Day (06:00-18:00) lasts DayRealMinutes, night (18:00-06:00) NightRealMinutes of real time.
                bool daytime = hour >= 6f && hour < 18f;
                float hoursPerSecond = 12f / ((daytime ? DayRealMinutes : NightRealMinutes) * 60f) * (fastForward ? fastForwardMultiplier : 1f);
                float step = hoursPerSecond * Time.deltaTime;
                if (holdAtEnabled && HoursUntil(holdAtHour) <= step)
                {
                    hour = holdAtHour;
                    running = false;   // held: a story script calls SetRunning(true) or SetTime() to continue
                }
                else
                {
                    hour = Mathf.Repeat(hour + step, 24f);
                }
            }
            Apply();
        }

        /// <summary>Jump to an hour (0-24).</summary>
        public void SetTime(float newHour)
        {
            hour = Mathf.Repeat(newHour, 24f);
            Apply();
        }

        public void SetRunning(bool value) => running = value;

        /// <summary>Stop the clock at an hour (or pass a negative value to remove the hold).</summary>
        public void SetHold(float atHour)
        {
            holdAtEnabled = atHour >= 0f;
            if (holdAtEnabled) holdAtHour = Mathf.Repeat(atHour, 24f);
        }

        private float HoursUntil(float target) => Mathf.Repeat(target - hour, 24f);

        private void HandleDevKeys()
        {
            Keyboard k = Keyboard.current;
            if (k == null) return;
            if (k.f3Key.wasPressedThisFrame) { SetTime(hour + 1f); running = true; }
            if (k.f4Key.wasPressedThisFrame) fastForward = !fastForward;
        }

        private void OnValidate()
        {
            if (!Application.isPlaying) Apply();
        }

        // ------------------------------------------------------------------ the look

        private void Apply()
        {
            // Sun: rises in the east at 6:00, highest at 12:00, sets at 18:00. Moon is opposite.
            float sunAngle = (hour - 6f) / 24f * 360f;              // 0 at sunrise, 180 at sunset
            float sunElevation = Mathf.Sin(sunAngle * Mathf.Deg2Rad) * 90f;
            float moonElevation = -sunElevation;

            NightAmount = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-8f, 6f, sunElevation));
            float day = 1f - NightAmount;
            // Dusk/dawn glow: strongest when the sun is just around the horizon.
            float dusk = Mathf.Clamp01(1f - Mathf.Abs(sunElevation - 2f) / 14f);

            if (sun != null)
            {
                sun.transform.rotation = Quaternion.Euler(sunAngle, sunYaw, 0f);
                float k = Mathf.Clamp01(Mathf.InverseLerp(-2f, 25f, sunElevation));
                sun.intensity = sunMaxIntensity * Mathf.SmoothStep(0f, 1f, k);
                sun.color = Color.Lerp(sunDawnColor, sunNoonColor, Mathf.InverseLerp(4f, 35f, sunElevation));
            }
            if (moon != null)
            {
                moon.transform.rotation = Quaternion.Euler(Mathf.Max(moonElevation, 15f), sunYaw + 180f, 0f);
                moon.intensity = Mathf.Max(moonMaxIntensity, 2.3f) * MoonBoost * NightAmount;   // a bright moon: the night is readable, not black
                moon.color = moonColor;
            }
            ChooseShadowCaster();

            // Ambient light (trilight: sky / horizon / ground).
            Color sky = Color.Lerp(nightSky, daySky, day);
            Color equator = Color.Lerp(nightEquator, dayEquator, day);
            Color ground = Color.Lerp(nightGround, dayGround, day);
            sky = Color.Lerp(sky, sky * duskTint * 1.6f, dusk * 0.5f);
            equator = Color.Lerp(equator, duskTint, dusk * 0.45f);
            // A little more fill light at dusk and night: dark wood and walls keep their grain instead of going black.
            float fillBoost = Mathf.Lerp(2.4f * Mathf.Sqrt(MoonBoost), 1f, day);
            sky *= fillBoost; equator *= fillBoost; ground *= fillBoost;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = sky;
            RenderSettings.ambientEquatorColor = equator;
            RenderSettings.ambientGroundColor = ground;

            // Fog, and the camera background when there is no sky material.
            Color fog = Color.Lerp(nightFog, dayFog, day);
            fog = Color.Lerp(fog, duskFog, dusk * 0.6f);
            RenderSettings.fog = true;
            RenderSettings.fogColor = fog;
            RenderSettings.fogDensity = Mathf.Lerp(nightFogDensity, dayFogDensity, day);
            if (targetCamera != null && targetCamera.clearFlags == CameraClearFlags.SolidColor)
                targetCamera.backgroundColor = fog;

            if (skybox != null)
            {
                if (skybox.HasProperty("_Exposure")) skybox.SetFloat("_Exposure", Mathf.Lerp(0.04f, 1.15f, day));
                if (skybox.HasProperty("_AtmosphereThickness")) skybox.SetFloat("_AtmosphereThickness", Mathf.Lerp(0.9f, 1.7f, dusk));
                if (skybox.HasProperty("_SkyTint")) skybox.SetColor("_SkyTint", Color.Lerp(new Color(0.3f, 0.35f, 0.5f), new Color(0.5f, 0.55f, 0.6f), day));
                if (skybox.HasProperty("_GroundColor")) skybox.SetColor("_GroundColor", fog);
                if (skybox.HasProperty("_SunSize")) skybox.SetFloat("_SunSize", IsNight ? 0.025f : 0.04f);
            }

            if (nightVolume != null) nightVolume.weight = NightAmount;

            int whole = Mathf.FloorToInt(hour) % 24;
            if (whole != lastWholeHour)
            {
                bool first = lastWholeHour < 0;
                lastWholeHour = whole;
                if (!first) HourChanged?.Invoke(whole);
            }
        }

        /// <summary>Only the brighter of sun and moon casts shadows; a light with no output is switched off.</summary>
        private void ChooseShadowCaster()
        {
            if (sun == null || moon == null) return;
            bool sunMain = sun.intensity >= moon.intensity;
            sun.enabled = sun.intensity > 0.01f;
            moon.enabled = moon.intensity > 0.01f;
            sun.shadows = sunMain ? LightShadows.Soft : LightShadows.None;
            moon.shadows = sunMain ? LightShadows.None : LightShadows.Soft;
            RenderSettings.sun = sunMain ? sun : moon;
        }
    }
}

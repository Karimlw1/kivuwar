using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using KivuVita.World;

namespace KivuVita.EditorTools
{
    /// <summary>
    /// Menu: KivuVita > 5. Add Day-Night Cycle. Adds a sun, a day colour-grading volume, a procedural sky and
    /// the TimeOfDay controller to the open scene, and makes street lamps switch on at dusk.
    /// Safe to run again. The scene builder (menu 2) calls it too.
    /// </summary>
    public static class DayNightSetup
    {
        private const string DayProfilePath = "Assets/Settings/KivuVita_DayProfile.asset";
        private const string SkyMaterialPath = "Assets/Settings/KivuVita_Sky.mat";
        private const string LampOnPath = "Assets/Materials/Greybox/Lamp_Sodium_On.mat";
        private const string LampOffPath = "Assets/Materials/Greybox/Lamp_Sodium_Off.mat";

        [MenuItem("KivuVita/5. Add Day-Night Cycle", priority = 5)]
        public static void AddFromMenu()
        {
            if (!AddToOpenScene(out string problem))
            {
                EditorUtility.DisplayDialog("Day-night cycle", problem, "OK");
                return;
            }
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            EditorUtility.DisplayDialog("Day-night cycle",
                "Added. Sake is one long night: it starts at 21:00 and reaches first light (05:30) after about an hour of play, then waits there.\n\n" +
                "F3 = +1 hour, F4 = fast-forward on/off.\nChange the times on the TimeOfDay object.", "OK");
        }

        public static bool AddToOpenScene(out string problem)
        {
            problem = null;
            Light moon = FindLight("Moonlight");
            if (moon == null)
            {
                problem = "No 'Moonlight' in the open scene. Run KivuVita > 2. Build Sake Test Area first.";
                return false;
            }

            Light sun = FindLight("Sunlight");
            if (sun == null)
            {
                var sunGo = new GameObject("Sunlight");
                sun = sunGo.AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.shadows = LightShadows.Soft;
                sun.shadowStrength = 0.85f;
            }

            // Colour grading: day volume always on underneath; the night volume fades in on top.
            Volume nightVolume = FindVolume("PostProcess_Night");
            if (nightVolume != null) nightVolume.priority = 1f;
            Volume dayVolume = FindVolume("PostProcess_Day");
            if (dayVolume == null)
            {
                dayVolume = new GameObject("PostProcess_Day").AddComponent<Volume>();
                dayVolume.isGlobal = true;
            }
            dayVolume.priority = 0f;
            dayVolume.weight = 1f;
            dayVolume.sharedProfile = DayProfile();

            Material sky = SkyMaterial();
            Camera cam = Camera.main;
            if (cam != null && sky != null) cam.clearFlags = CameraClearFlags.Skybox;
            RenderSettings.skybox = sky;

            TimeOfDay time = Object.FindFirstObjectByType<TimeOfDay>();
            if (time == null) time = new GameObject("TimeOfDay").AddComponent<TimeOfDay>();
            var so = new SerializedObject(time);
            so.FindProperty("sun").objectReferenceValue = sun;
            so.FindProperty("moon").objectReferenceValue = moon;
            so.FindProperty("targetCamera").objectReferenceValue = cam;
            so.FindProperty("skybox").objectReferenceValue = sky;
            so.FindProperty("nightVolume").objectReferenceValue = nightVolume;
            // Act I, Sake: one long night. 21:00 to first light (05:30) takes about an hour of play,
            // then the clock waits at first light until the story moves on.
            so.FindProperty("hour").floatValue = 21f;
            so.FindProperty("dayLengthMinutes").floatValue = 170f;
            so.FindProperty("holdAtEnabled").boolValue = true;
            so.FindProperty("holdAtHour").floatValue = 5.5f;
            so.FindProperty("dayFogDensity").floatValue = 0.0022f;   // light haze: the hills and volcano stay visible
            so.FindProperty("nightFogDensity").floatValue = 0.011f;
            if (cam != null) cam.farClipPlane = 900f;
            so.ApplyModifiedPropertiesWithoutUndo();

            // Street lamps: on at dusk, off at dawn, with the lamp head glowing only when on.
            var lampOn = AssetDatabase.LoadAssetAtPath<Material>(LampOnPath);
            var lampOff = AssetDatabase.LoadAssetAtPath<Material>(LampOffPath);
            int lamps = 0;
            foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (l.gameObject.name != "Street_Light") continue;
                NightOnlyLight n = l.GetComponent<NightOnlyLight>();
                if (n == null) n = l.gameObject.AddComponent<NightOnlyLight>();
                Transform head = l.transform.parent != null ? l.transform.parent.Find("Lamp_Head") : null;
                var nso = new SerializedObject(n);
                nso.FindProperty("lightSource").objectReferenceValue = l;
                nso.FindProperty("lampRenderer").objectReferenceValue = head != null ? head.GetComponent<Renderer>() : null;
                nso.FindProperty("onMaterial").objectReferenceValue = lampOn;
                nso.FindProperty("offMaterial").objectReferenceValue = lampOff;
                nso.ApplyModifiedPropertiesWithoutUndo();
                lamps++;
            }
            Debug.Log($"[KivuVita] Day-night cycle added ({lamps} street lamps).");
            return true;
        }

        private static Light FindLight(string name)
        {
            foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (l.gameObject.name == name) return l;
            return null;
        }

        private static Volume FindVolume(string name)
        {
            foreach (Volume v in Object.FindObjectsByType<Volume>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (v.gameObject.name == name) return v;
            return null;
        }

        /// <summary>Daytime grading: natural, slightly warm, light vignette. Cheap effects only.</summary>
        private static VolumeProfile DayProfile()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(DayProfilePath);
            if (profile != null) return profile;
            if (!AssetDatabase.IsValidFolder("Assets/Settings")) AssetDatabase.CreateFolder("Assets", "Settings");
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, DayProfilePath);

            Tonemapping tone = Add<Tonemapping>(profile);
            tone.mode.Override(TonemappingMode.Neutral);
            ColorAdjustments color = Add<ColorAdjustments>(profile);
            color.postExposure.Override(0.1f);
            color.contrast.Override(10f);
            color.saturation.Override(4f);
            WhiteBalance wb = Add<WhiteBalance>(profile);
            wb.temperature.Override(6f);
            Bloom bloom = Add<Bloom>(profile);
            bloom.threshold.Override(1.1f);
            bloom.intensity.Override(0.25f);
            Vignette vignette = Add<Vignette>(profile);
            vignette.intensity.Override(0.18f);
            vignette.smoothness.Override(0.4f);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        private static T Add<T>(VolumeProfile profile) where T : VolumeComponent
        {
            T c = profile.Add<T>(false);
            c.name = typeof(T).Name;
            c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(c, profile);
            return c;
        }

        /// <summary>Unity's built-in procedural sky (sun disc, blue sky, sunset colours). No textures, very cheap.</summary>
        private static Material SkyMaterial()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(SkyMaterialPath);
            if (mat != null) return mat;
            Shader shader = Shader.Find("Skybox/Procedural");
            if (shader == null) return null;
            mat = new Material(shader);
            mat.SetFloat("_SunDisk", 2f);          // high quality disc
            mat.SetFloat("_SunSize", 0.04f);
            mat.SetFloat("_AtmosphereThickness", 1f);
            mat.SetFloat("_Exposure", 1.1f);
            AssetDatabase.CreateAsset(mat, SkyMaterialPath);
            return mat;
        }
    }
}

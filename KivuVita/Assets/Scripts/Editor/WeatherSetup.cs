using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using KivuVita.World;

namespace KivuVita.EditorTools
{
    /// <summary>
    /// Menu: KivuVita > 9. Add Weather. Puts the weather system into the open scene: rain (with splashes that
    /// land on roofs and the ground), lightning light, rain and thunder sounds from Assets/Audio/Weather, and the
    /// list of surfaces that get wet. Safe to run again; the town rebuild runs it too.
    /// </summary>
    public static class WeatherSetup
    {
        private const string TexFolder = "Assets/Textures/Weather";
        private const string MatFolder = "Assets/Materials/Weather";
        private const string AudioFolder = "Assets/Audio/Weather";

        private static readonly string[] WetWords = { "Road", "Ground", "Dirt", "Soil", "Mud", "Roof", "Metal", "Plank", "Wood", "Paint", "Plaster", "Rock", "Stone", "Concrete", "Sand", "Trunk", "Bark" };
        private static readonly string[] DryWords = { "Puddle", "Leaves", "Leaf", "Glass", "Shadow", "Water", "Lamp", "Sign", "Mural", "Interior", "Grass", "Maize", "Banana", "Sky", "Hills", "Volcano", "Frond" };

        [MenuItem("KivuVita/9. Add Weather", priority = 9)]
        public static void AddFromMenu()
        {
            string report = AddToOpenScene();
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            EditorUtility.DisplayDialog("Weather", report, "OK");
        }

        public static string AddToOpenScene()
        {
            GameObject root = GameObject.Find("Weather") ?? new GameObject("Weather");
            WeatherController wc = root.GetComponent<WeatherController>();
            if (wc == null) wc = root.AddComponent<WeatherController>();
            for (int i = root.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.transform.GetChild(i).gameObject);

            Material rainMat = ParticleMaterial("Rain", StreakTexture());
            Material splashMat = ParticleMaterial("Rain_Splash", SplashTexture());
            ParticleSystem rain = BuildRain(root.transform, rainMat);
            ParticleSystem splash = BuildSplash(rain, splashMat);

            var lgo = new GameObject("Lightning");
            lgo.transform.SetParent(root.transform, false);
            Light l = lgo.AddComponent<Light>();
            l.type = LightType.Directional;
            l.color = new Color(0.78f, 0.84f, 1f);
            l.intensity = 0f;
            l.shadows = LightShadows.None;
            l.enabled = false;

            ConfigureAudio();
            var so = new SerializedObject(wc);
            so.FindProperty("rain").objectReferenceValue = rain;
            so.FindProperty("splash").objectReferenceValue = splash;
            so.FindProperty("lightning").objectReferenceValue = l;
            so.FindProperty("rainLight").objectReferenceValue = Clip("Rain_Light");
            so.FindProperty("rainHeavy").objectReferenceValue = Clip("Rain_Heavy");
            so.FindProperty("rainRoof").objectReferenceValue = Clip("Rain_Tin_Roof");
            SetArray(so, "thunderDistant", Clips("Thunder_Distant"));
            SetArray(so, "thunderClose", Clips("Thunder_Close"));

            List<Material> wet = WetMaterials();
            SerializedProperty wp = so.FindProperty("wetMaterials");
            wp.arraySize = wet.Count;
            for (int i = 0; i < wet.Count; i++) wp.GetArrayElementAtIndex(i).objectReferenceValue = wet[i];
            so.ApplyModifiedPropertiesWithoutUndo();

            return $"Weather added. It starts cloudy and changes by itself (clear, cloudy, drizzle, rain, storm).\n" +
                   $"{wet.Count} surfaces get wet in the rain.\n\nF8 in play mode = next weather.";
        }

        // ------------------------------------------------------------------ particles

        private static ParticleSystem BuildRain(Transform parent, Material mat)
        {
            var go = new GameObject("Rain");
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.duration = 5f;
            main.startLifetime = 1.6f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.03f);
            main.startColor = new Color(0.8f, 0.85f, 0.9f, 0.3f);
            main.maxParticles = 6000;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 0f;

            var em = ps.emission;
            em.rateOverTime = 0f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(36f, 0.1f, 36f);

            var vol = ps.velocityOverLifetime;
            vol.enabled = true;
            vol.space = ParticleSystemSimulationSpace.World;
            vol.x = new ParticleSystem.MinMaxCurve(0f);
            vol.y = new ParticleSystem.MinMaxCurve(-16f);
            vol.z = new ParticleSystem.MinMaxCurve(0f);

            // Drops stop on whatever they hit: roofs keep the inside of houses dry.
            var col = ps.collision;
            col.enabled = true;
            col.type = ParticleSystemCollisionType.World;
            col.mode = ParticleSystemCollisionMode.Collision3D;
            col.quality = ParticleSystemCollisionQuality.High;
            col.lifetimeLoss = 1f;
            col.bounce = 0f;
            col.dampen = 1f;
            col.enableDynamicColliders = false;
            col.collidesWith = ~0;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.045f;
            r.lengthScale = 2f;
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortMode = ParticleSystemSortMode.None;
            return ps;
        }

        private static ParticleSystem BuildSplash(ParticleSystem rain, Material mat)
        {
            var go = new GameObject("Splash");
            go.transform.SetParent(rain.transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.3f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.2f);
            main.startColor = new Color(0.8f, 0.85f, 0.9f, 0.35f);
            main.maxParticles = 1500;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });

            var shape = ps.shape;
            shape.enabled = false;

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.3f, 1f, 1f));

            var color = ps.colorOverLifetime;
            color.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            color.color = g;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;

            var sub = rain.subEmitters;
            sub.enabled = true;
            while (sub.subEmittersCount > 0) sub.RemoveSubEmitter(0);
            sub.AddSubEmitter(ps, ParticleSystemSubEmitterType.Collision, ParticleSystemSubEmitterProperties.InheritNothing, 0.35f);
            return ps;
        }

        private static Material ParticleMaterial(string name, Texture2D tex)
        {
            EnsureFolder(MatFolder);
            string path = $"{MatFolder}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ------------------------------------------------------------------ textures (drawn here, saved as PNG)

        private static Texture2D StreakTexture() => SaveTexture("Rain_Streak", 16, 128, (x, y) =>
        {
            float u = (x + 0.5f) / 16f - 0.5f, v = (y + 0.5f) / 128f;
            float across = Mathf.Exp(-u * u / 0.012f);
            float along = Mathf.SmoothStep(0f, 1f, v / 0.25f) * Mathf.SmoothStep(0f, 1f, (1f - v) / 0.15f);
            return across * along;
        });

        private static Texture2D SplashTexture() => SaveTexture("Rain_Splash", 64, 64, (x, y) =>
        {
            float dx = (x + 0.5f) / 32f - 1f, dy = (y + 0.5f) / 32f - 1f;
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            float ring = Mathf.Exp(-Mathf.Pow((r - 0.7f) / 0.09f, 2f));
            float dot = Mathf.Exp(-r * r / 0.03f) * 0.6f;
            return Mathf.Clamp01(ring + dot);
        });

        private static Texture2D SaveTexture(string name, int w, int h, System.Func<int, int, float> alpha)
        {
            EnsureFolder(TexFolder);
            string path = $"{TexFolder}/{name}.png";
            if (!File.Exists(path))
            {
                var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        t.SetPixel(x, y, new Color(1f, 1f, 1f, alpha(x, y)));
                File.WriteAllBytes(path, t.EncodeToPNG());
                Object.DestroyImmediate(t);
                AssetDatabase.ImportAsset(path);
                var imp = (TextureImporter)AssetImporter.GetAtPath(path);
                imp.alphaIsTransparency = true;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ------------------------------------------------------------------ surfaces, sound, helpers

        private static List<Material> WetMaterials()
        {
            var set = new HashSet<Material>();
            foreach (Renderer r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                foreach (Material m in r.sharedMaterials)
                {
                    if (m == null || m.shader == null || !m.shader.name.Contains("Lit") || m.shader.name.Contains("Unlit")) continue;
                    if (!m.HasProperty("_Smoothness")) continue;
                    if (DryWords.Any(w => m.name.Contains(w))) continue;
                    if (WetWords.Any(w => m.name.Contains(w))) set.Add(m);
                }
            return set.OrderBy(m => m.name).ToList();
        }

        private static void ConfigureAudio()
        {
            if (!AssetDatabase.IsValidFolder(AudioFolder)) return;
            foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { AudioFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var imp = AssetImporter.GetAtPath(path) as AudioImporter;
                if (imp == null) continue;
                bool loop = Path.GetFileName(path).StartsWith("Rain_");
                AudioImporterSampleSettings s = imp.defaultSampleSettings;
                AudioClipLoadType want = loop ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
                if (s.loadType == want && imp.forceToMono) continue;
                s.loadType = want;
                s.compressionFormat = AudioCompressionFormat.Vorbis;
                s.quality = 0.6f;
                imp.defaultSampleSettings = s;
                imp.forceToMono = true;
                imp.SaveAndReimport();
            }
        }

        private static AudioClip Clip(string name)
        {
            foreach (string ext in new[] { ".ogg", ".wav", ".mp3" })
            {
                var c = AssetDatabase.LoadAssetAtPath<AudioClip>($"{AudioFolder}/{name}{ext}");
                if (c != null) return c;
            }
            return null;
        }

        private static AudioClip[] Clips(string prefix)
        {
            if (!AssetDatabase.IsValidFolder(AudioFolder)) return new AudioClip[0];
            return AssetDatabase.FindAssets("t:AudioClip", new[] { AudioFolder })
                .Select(g => AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(c => c != null && c.name.StartsWith(prefix)).OrderBy(c => c.name).ToArray();
        }

        private static void SetArray(SerializedObject so, string field, AudioClip[] clips)
        {
            SerializedProperty p = so.FindProperty(field);
            p.arraySize = clips.Length;
            for (int i = 0; i < clips.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = clips[i];
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}

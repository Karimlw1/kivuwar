using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using KivuVita.Cameras;
using KivuVita.Environment;
using KivuVita.Player;
using KivuVita.Settings;
using KivuVita.Survival;
using KivuVita.UI;

namespace KivuVita.EditorTools
{
    /// <summary>
    /// Editor menu "KivuVita":
    ///   1. Create Project Folders  - creates the folder structure from the master script.
    ///   2. Build Sake Test Area    - builds the Phase 1 greybox scene with Lwano, camera, HUD and a few houses.
    /// Everything it makes is placeholder geometry (boxes) meant to be replaced by real models later.
    /// Running the builder again recreates the scene from scratch.
    /// </summary>
    public static class KivuVitaProjectSetup
    {
        private const string ScenePath = "Assets/Scenes/Act01_Sake/Sake_TestArea.unity";
        private const string MaterialFolder = "Assets/Materials/Greybox";
        private const string TextureFolder = "Assets/Textures/Generated";
        private const string NightProfilePath = "Assets/Settings/KivuVita_NightProfile.asset";
        private static readonly Color NightFogColor = new Color(0.04f, 0.05f, 0.08f);
        private const int IgnoreRaycastLayer = 2;

        private static readonly string[] Folders =
        {
            "Assets/Animations",
            "Assets/Audio",
            "Assets/Materials/Greybox",
            "Assets/Models",
            "Assets/Prefabs/Characters",
            "Assets/Prefabs/Environment",
            "Assets/Prefabs/UI",
            "Assets/Resources/Localization",
            "Assets/Scenes/MainMenu",
            "Assets/Scenes/Act01_Sake",
            "Assets/Scenes/Act02_Journey",
            "Assets/Scenes/Act03_Goma",
            "Assets/Scenes/Act04_Escape",
            "Assets/Scenes/Act05_LakeKivu",
            "Assets/Scripts/Player",
            "Assets/Scripts/Camera",
            "Assets/Scripts/Survival",
            "Assets/Scripts/Inventory",
            "Assets/Scripts/Dialogue",
            "Assets/Scripts/Companion",
            "Assets/Scripts/Missions",
            "Assets/Scripts/Environment",
            "Assets/Scripts/Audio",
            "Assets/Scripts/UI",
            "Assets/Scripts/SaveSystem",
            "Assets/Scripts/Localization",
            "Assets/Scripts/Settings",
            "Assets/Scripts/Editor",
            "Assets/Textures/Generated",
            "Assets/UI"
        };

        // ---------------------------------------------------------------- menu items

        [MenuItem("KivuVita/1. Create Project Folders", priority = 1)]
        public static void CreateProjectFolders()
        {
            foreach (string folder in Folders)
            {
                EnsureFolder(folder);
            }
            AssetDatabase.Refresh();
            Debug.Log("[KivuVita] Project folders are ready.");
        }

        [MenuItem("KivuVita/2. Build Sake Test Area", priority = 2)]
        public static void BuildSakeTestArea()
        {
            if (Resources.Load<TMP_Settings>("TMP Settings") == null)
            {
                EditorUtility.DisplayDialog(
                    "TextMeshPro resources missing",
                    "Import them first:\nWindow > TextMeshPro > Import TMP Essential Resources\n\nThen run KivuVita > 2. Build Sake Test Area again.",
                    "OK");
                return;
            }

            if (GraphicsSettings.defaultRenderPipeline == null)
            {
                Debug.LogWarning("[KivuVita] No render pipeline asset is assigned. The project should use URP (Universal 3D template).");
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            CreateProjectFolders();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            EditorUtility.DisplayProgressBar("KivuVita", "Generating textures...", 0.2f);
            Palette p;
            try
            {
                p = CreatePalette();
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            Light moon = BuildLighting();
            BuildPostProcessing();
            BuildGround(p);
            Transform lwanoHouse = BuildLwanoHouse(p);
            BuildNeighbourhood(p);
            BuildStreetDetails(p);

            // Lwano starts inside his house, beside the bed, facing the door.
            Vector3 spawn = lwanoHouse.TransformPoint(new Vector3(1.2f, 0.1f, 1.0f));
            float spawnYaw = lwanoHouse.eulerAngles.y + 180f;
            var spawnMarker = new GameObject("SpawnPoint_LwanoHouse").transform;
            spawnMarker.SetPositionAndRotation(spawn, Quaternion.Euler(0f, spawnYaw, 0f));

            GameObject player = BuildPlayer(spawn, spawnYaw, p,
                out PlayerInputReader input, out Stamina stamina, out PlayerMotor motor, out Interactor interactor,
                out Transform fpAnchor, out Transform tpPivot, out Transform bodyVisual, out Renderer[] bodyRenderers);

            CameraModeController cameraController = BuildCamera(input, player.transform, fpAnchor, tpPivot, bodyRenderers);

            SetRef(motor, "input", input);
            SetRef(motor, "cameraController", cameraController);
            SetRef(motor, "stamina", stamina);
            SetRef(motor, "firstPersonAnchor", fpAnchor);
            SetRef(motor, "thirdPersonPivot", tpPivot);
            SetRef(motor, "bodyVisual", bodyVisual);

            SetRef(interactor, "input", input);
            SetRef(interactor, "cameraController", cameraController);
            SetRef(interactor, "head", fpAnchor);

            BuildHud(interactor, stamina);

            RenderSettings.sun = moon;

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuildSettings(ScenePath);
            AssetDatabase.SaveAssets();

            Selection.activeGameObject = player;
            Debug.Log($"[KivuVita] Sake test area built and saved to {ScenePath}. Press Play.");
        }

        // ---------------------------------------------------------------- materials

        private class Palette
        {
            public Material Ground, Road, Wall, WallBlue, WallGreen, Roof, Floor, Wood, Lava, Trunk, Leaves, Player, Jerrycan, Bed, Switch, Bulb;
            public Material Block, Pole, Wire, LampOn, LampOff, Banana;
        }

        private static Palette CreatePalette()
        {
            // Textures are generated from noise, so no downloads are needed.
            // Replace them later with real photo textures (Poly Haven, ambientCG) of the same name.
            Texture2D plaster = MakeTexture("Plaster", PlasterPixel);
            Texture2D dirt = MakeTexture("Dirt_Red", DirtPixel);
            Texture2D ground = MakeTexture("Ground_Soil", GroundPixel);
            Texture2D rock = MakeTexture("Rock_Volcanic", RockPixel);
            Texture2D metal = MakeTexture("Metal_Corrugated", MetalPixel);
            Texture2D wood = MakeTexture("Wood_Planks", WoodPixel);
            Texture2D block = MakeTexture("Concrete_Block", BlockPixel);
            Texture2D concrete = MakeTexture("Concrete_Floor", ConcretePixel);

            return new Palette
            {
                Ground = Mat("Ground_Earth", Color.white, 0.05f, baseMap: ground, tiling: 20f),
                Road = Mat("Road_Dirt", Color.white, 0.08f, baseMap: dirt, tiling: 12f),
                Wall = Mat("Wall_Plaster", new Color(0.86f, 0.8f, 0.68f), 0.1f, baseMap: plaster, tiling: 2f),
                WallBlue = Mat("Wall_Blue", new Color(0.36f, 0.56f, 0.74f), 0.1f, baseMap: plaster, tiling: 2f),
                WallGreen = Mat("Wall_Green", new Color(0.46f, 0.64f, 0.46f), 0.1f, baseMap: plaster, tiling: 2f),
                Roof = Mat("Roof_Metal", Color.white, 0.4f, 0.55f, baseMap: metal, tiling: 2f),
                Floor = Mat("Floor_Concrete", Color.white, 0.15f, baseMap: concrete, tiling: 3f),
                Wood = Mat("Wood_Door", Color.white, 0.2f, baseMap: wood, tiling: 1f),
                Lava = Mat("Rock_Volcanic", Color.white, 0.15f, baseMap: rock, tiling: 1f),
                Trunk = Mat("Tree_Trunk", new Color(0.3f, 0.22f, 0.15f), 0.05f),
                Leaves = Mat("Tree_Leaves", new Color(0.16f, 0.3f, 0.13f), 0.1f),
                Player = Mat("Player_Placeholder", new Color(0.3f, 0.32f, 0.22f), 0.2f),
                Jerrycan = Mat("Jerrycan_Yellow", new Color(0.9f, 0.72f, 0.1f), 0.35f),
                Bed = Mat("Bed_Fabric", new Color(0.45f, 0.18f, 0.16f), 0.05f),
                Switch = Mat("Switch_White", new Color(0.9f, 0.9f, 0.88f), 0.4f),
                Bulb = Mat("Bulb_Emissive", new Color(1f, 0.85f, 0.6f), 0.5f, emission: new Color(1f, 0.8f, 0.5f) * 2f),
                Block = Mat("Wall_ConcreteBlock", Color.white, 0.05f, baseMap: block, tiling: 2f),
                Pole = Mat("Pole_Wood", new Color(0.24f, 0.18f, 0.13f), 0.1f),
                Wire = Mat("Wire_Black", new Color(0.03f, 0.03f, 0.03f), 0.3f),
                LampOn = Mat("Lamp_Sodium_On", new Color(1f, 0.7f, 0.35f), 0.5f, emission: new Color(1f, 0.6f, 0.25f) * 3f),
                LampOff = Mat("Lamp_Sodium_Off", new Color(0.3f, 0.28f, 0.25f), 0.5f),
                Banana = Mat("Banana_Leaf", new Color(0.2f, 0.38f, 0.12f), 0.15f)
            };
        }

        private static Material Mat(string name, Color color, float smoothness, float metallic = 0f, Color? emission = null,
            Texture2D baseMap = null, float tiling = 1f)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) shader = Shader.Find("Standard");
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }

            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);

            foreach (string texProperty in new[] { "_BaseMap", "_MainTex" })
            {
                if (!m.HasProperty(texProperty)) continue;
                m.SetTexture(texProperty, baseMap);
                m.SetTextureScale(texProperty, new Vector2(tiling, tiling));
            }

            if (emission.HasValue && m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }

            EditorUtility.SetDirty(m);
            return m;
        }

        // ---------------------------------------------------------------- generated textures

        private const int TextureSize = 512;

        private static Texture2D MakeTexture(string name, System.Func<float, float, Color> pixel)
        {
            string path = $"{TextureFolder}/{name}.png";
            var tex = new Texture2D(TextureSize, TextureSize, TextureFormat.RGB24, false);
            var pixels = new Color[TextureSize * TextureSize];
            for (int y = 0; y < TextureSize; y++)
            {
                for (int x = 0; x < TextureSize; x++)
                {
                    pixels[y * TextureSize + x] = pixel(x / (float)TextureSize, y / (float)TextureSize);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null)
            {
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.maxTextureSize = TextureSize;
                importer.anisoLevel = 2;
                importer.mipmapEnabled = true;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // Seamless noise: blends four samples so the texture repeats without visible edges.
        private static float TileNoise(float u, float v, float frequency, float seed)
        {
            float a = Mathf.PerlinNoise(seed + u * frequency, seed + v * frequency);
            float b = Mathf.PerlinNoise(seed + (u - 1f) * frequency, seed + v * frequency);
            float c = Mathf.PerlinNoise(seed + u * frequency, seed + (v - 1f) * frequency);
            float d = Mathf.PerlinNoise(seed + (u - 1f) * frequency, seed + (v - 1f) * frequency);
            return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
        }

        private static float Fbm(float u, float v, float frequency, float seed, int octaves)
        {
            float sum = 0f, amplitude = 0.5f, total = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += TileNoise(u, v, frequency, seed + i * 17.3f) * amplitude;
                total += amplitude;
                amplitude *= 0.5f;
                frequency *= 2f;
            }
            // Stretch contrast back out (blending flattens it).
            return Mathf.Clamp01((sum / total - 0.5f) * 1.8f + 0.5f);
        }

        private static Color PlasterPixel(float u, float v)
        {
            float n = Fbm(u, v, 4f, 50f, 4);
            float stain = Fbm(u, v, 2f, 90f, 3);
            float g = 0.9f + (n - 0.5f) * 0.22f - Mathf.Max(0f, stain - 0.55f) * 0.7f;
            return new Color(g, g * 0.97f, g * 0.92f);
        }

        private static Color DirtPixel(float u, float v)
        {
            float n = Fbm(u, v, 6f, 53f, 4);
            float pebbles = Fbm(u, v, 24f, 120f, 2);
            Color c = new Color(0.62f, 0.4f, 0.27f) * (0.82f + (n - 0.5f) * 0.5f);
            if (pebbles > 0.68f) c *= 0.65f;
            c.a = 1f;
            return c;
        }

        private static Color GroundPixel(float u, float v)
        {
            float patches = Fbm(u, v, 3f, 55f, 4);
            float detail = Fbm(u, v, 16f, 140f, 2);
            Color soil = new Color(0.2f, 0.17f, 0.13f);
            Color grass = new Color(0.2f, 0.28f, 0.12f);
            Color c = Color.Lerp(soil, grass, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 0.65f, patches)));
            c *= 0.85f + (detail - 0.5f) * 0.4f;
            c.a = 1f;
            return c;
        }

        private static Color RockPixel(float u, float v)
        {
            float n = Fbm(u, v, 8f, 57f, 4);
            float pores = Fbm(u, v, 40f, 83f, 1);
            float g = 0.17f + (n - 0.5f) * 0.12f;
            if (pores > 0.65f) g *= 0.45f;
            return new Color(g, g, g * 1.05f);
        }

        private static Color MetalPixel(float u, float v)
        {
            float ridge = 0.72f + 0.28f * Mathf.Sin(u * Mathf.PI * 2f * 16f);
            float rust = Fbm(u, v, 3f, 71f, 4);
            Color steel = new Color(0.6f, 0.61f, 0.63f) * ridge;
            Color rustColor = new Color(0.45f, 0.25f, 0.14f) * (0.8f + 0.2f * ridge);
            Color c = Color.Lerp(steel, rustColor, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 0.72f, rust)));
            c.a = 1f;
            return c;
        }

        private static Color WoodPixel(float u, float v)
        {
            float n = Fbm(u, v, 8f, 63f, 3);
            float edge = Mathf.Repeat(u * 5f, 1f) < 0.05f ? 0.55f : 1f;
            float g = (0.82f + (n - 0.5f) * 0.5f) * edge;
            return new Color(0.42f * g, 0.27f * g, 0.15f * g);
        }

        private static Color BlockPixel(float u, float v)
        {
            float n = Fbm(u, v, 6f, 67f, 3);
            bool joint = Mathf.Repeat(u * 4f, 1f) < 0.03f || Mathf.Repeat(v * 8f, 1f) < 0.05f;
            float g = (0.55f + (n - 0.5f) * 0.2f) * (joint ? 0.7f : 1f);
            return new Color(g, g, g * 0.98f);
        }

        private static Color ConcretePixel(float u, float v)
        {
            float n = Fbm(u, v, 5f, 77f, 4);
            float g = 0.5f + (n - 0.5f) * 0.18f;
            return new Color(g, g * 0.98f, g * 0.95f);
        }

        // ---------------------------------------------------------------- world

        private static Light BuildLighting()
        {
            var moonGo = new GameObject("Moonlight");
            Light moon = moonGo.AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.color = new Color(0.55f, 0.65f, 0.92f);
            moon.intensity = 0.65f;
            moon.shadows = LightShadows.Soft;
            moon.shadowStrength = 0.75f;
            moonGo.transform.rotation = Quaternion.Euler(35f, 150f, 0f);

            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.16f, 0.18f, 0.27f);
            RenderSettings.ambientEquatorColor = new Color(0.11f, 0.11f, 0.14f);
            RenderSettings.ambientGroundColor = new Color(0.05f, 0.05f, 0.05f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = NightFogColor;
            RenderSettings.fogDensity = 0.022f;

            return moon;
        }

        /// <summary>
        /// Night colour grading: cooler and less saturated, soft glow on lights, vignette and light film grain.
        /// All of these are cheap effects suitable for integrated graphics.
        /// </summary>
        private static void BuildPostProcessing()
        {
            AssetDatabase.DeleteAsset(NightProfilePath);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, NightProfilePath);

            Tonemapping tonemapping = AddOverride<Tonemapping>(profile);
            tonemapping.mode.Override(TonemappingMode.Neutral);

            ColorAdjustments color = AddOverride<ColorAdjustments>(profile);
            color.postExposure.Override(0.55f);
            color.contrast.Override(18f);
            color.saturation.Override(-20f);
            color.colorFilter.Override(new Color(0.92f, 0.95f, 1f));

            WhiteBalance whiteBalance = AddOverride<WhiteBalance>(profile);
            whiteBalance.temperature.Override(-8f);

            Bloom bloom = AddOverride<Bloom>(profile);
            bloom.threshold.Override(0.85f);
            bloom.intensity.Override(0.7f);
            bloom.scatter.Override(0.6f);

            Vignette vignette = AddOverride<Vignette>(profile);
            vignette.intensity.Override(0.32f);
            vignette.smoothness.Override(0.45f);

            FilmGrain grain = AddOverride<FilmGrain>(profile);
            grain.type.Override(FilmGrainLookup.Thin1);
            grain.intensity.Override(0.22f);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            var volumeGo = new GameObject("PostProcess_Night");
            Volume volume = volumeGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 1f;
            volume.sharedProfile = profile;
        }

        private static T AddOverride<T>(VolumeProfile profile) where T : VolumeComponent
        {
            T component = profile.Add<T>(false);
            component.name = typeof(T).Name;
            component.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(component, profile);
            return component;
        }

        private static void BuildGround(Palette p)
        {
            Transform env = new GameObject("Environment").transform;

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.SetParent(env, false);
            ground.transform.localScale = new Vector3(8f, 1f, 8f); // 80 x 80 m
            ground.GetComponent<Renderer>().sharedMaterial = p.Ground;
            ground.isStatic = true;

            Box("Road", env, new Vector3(0f, 0.01f, 0f), new Vector3(6f, 0.02f, 80f), p.Road);

            // Invisible walls at the edge of the test area.
            Box("Boundary_North", env, new Vector3(0f, 2f, 40f), new Vector3(80f, 4f, 1f), null, true, true, false);
            Box("Boundary_South", env, new Vector3(0f, 2f, -40f), new Vector3(80f, 4f, 1f), null, true, true, false);
            Box("Boundary_East", env, new Vector3(40f, 2f, 0f), new Vector3(1f, 4f, 80f), null, true, true, false);
            Box("Boundary_West", env, new Vector3(-40f, 2f, 0f), new Vector3(1f, 4f, 80f), null, true, true, false);

            // Volcanic rocks, common around Sake. Fixed seed so the layout is the same every build.
            Random.State previous = Random.state;
            Random.InitState(23);
            Transform rocks = new GameObject("Rocks").transform;
            rocks.SetParent(env, false);
            for (int i = 0; i < 26; i++)
            {
                float x = Random.Range(-36f, 36f);
                float z = Random.Range(-36f, 36f);
                if (Mathf.Abs(x) < 14f && Mathf.Abs(z) < 27f) continue; // keep the road and houses clear
                float s = Random.Range(0.4f, 1.3f);
                GameObject rock = Box($"Rock_{i:00}", rocks, new Vector3(x, s * 0.3f, z), new Vector3(s, s * 0.7f, s * 1.2f), p.Lava);
                rock.transform.localRotation = Quaternion.Euler(Random.Range(-10f, 10f), Random.Range(0f, 360f), Random.Range(-10f, 10f));
            }

            Transform trees = new GameObject("Trees").transform;
            trees.SetParent(env, false);
            Vector3[] treeSpots =
            {
                new Vector3(15f, 0f, 6f), new Vector3(17f, 0f, -5f), new Vector3(-16f, 0f, 2f),
                new Vector3(-6f, 0f, 30f), new Vector3(7f, 0f, -28f), new Vector3(-20f, 0f, -20f),
                new Vector3(22f, 0f, 22f), new Vector3(-25f, 0f, 15f)
            };
            for (int i = 0; i < treeSpots.Length; i++)
            {
                BuildTree($"Tree_{i:00}", trees, treeSpots[i], Random.Range(3.5f, 5.5f), p);
            }
            Random.state = previous;
        }

        private static void BuildTree(string name, Transform parent, Vector3 position, float height, Palette p)
        {
            Transform root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.localPosition = position;

            var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            trunk.name = "Trunk";
            trunk.transform.SetParent(root, false);
            trunk.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
            trunk.transform.localScale = new Vector3(0.3f, height * 0.5f, 0.3f);
            trunk.GetComponent<Renderer>().sharedMaterial = p.Trunk;
            trunk.isStatic = true;

            var leaves = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            leaves.name = "Leaves";
            leaves.transform.SetParent(root, false);
            leaves.transform.localPosition = new Vector3(0f, height + 0.6f, 0f);
            leaves.transform.localScale = new Vector3(3f, 2.2f, 3f);
            leaves.GetComponent<Renderer>().sharedMaterial = p.Leaves;
            Object.DestroyImmediate(leaves.GetComponent<Collider>());
            leaves.isStatic = true;
        }

        private static Transform BuildLwanoHouse(Palette p)
        {
            const float w = 7f, d = 6f, h = 2.8f;
            // Rotation 90: the front (door) faces the road at x = 0.
            Transform house = BuildHouse("House_Lwano", new Vector3(9f, 0f, 0f), 90f, w, d, h, p.Wall, p, false);
            BuildCompoundWall(house, w, d, p.Block);

            // Furniture (placeholders).
            Box("Bed", house, new Vector3(2.3f, 0.28f, 1.6f), new Vector3(1.0f, 0.45f, 2.0f), p.Bed);
            Box("Table", house, new Vector3(-2.2f, 0.42f, 1.8f), new Vector3(1.0f, 0.75f, 0.6f), p.Wood);
            Box("Stool", house, new Vector3(-2.2f, 0.27f, 1.0f), new Vector3(0.35f, 0.45f, 0.35f), p.Wood);
            Box("Jerrycan_A", house, new Vector3(-3.0f, 0.25f, -2.4f), new Vector3(0.3f, 0.4f, 0.18f), p.Jerrycan);
            Box("Jerrycan_B", house, new Vector3(-2.6f, 0.25f, -2.4f), new Vector3(0.3f, 0.4f, 0.18f), p.Jerrycan);
            Box("Crate", house, new Vector3(3.0f, 0.3f, -2.3f), new Vector3(0.6f, 0.5f, 0.5f), p.Wood);

            // Ceiling bulb with unstable electricity.
            var bulbGo = new GameObject("Ceiling_Bulb");
            bulbGo.transform.SetParent(house, false);
            bulbGo.transform.localPosition = new Vector3(0f, h - 0.3f, 0.5f);
            Light bulb = bulbGo.AddComponent<Light>();
            bulb.type = LightType.Point;
            bulb.range = 7f;
            bulb.intensity = 1.5f;
            bulb.color = new Color(1f, 0.8f, 0.55f);
            bulb.shadows = LightShadows.None; // cheaper on integrated graphics
            bulbGo.AddComponent<FlickeringLight>();
            Box("Bulb_Mesh", bulbGo.transform, Vector3.zero, Vector3.one * 0.08f, p.Bulb, false, false);

            // Light switch beside the door, on the inside wall.
            GameObject switchGo = Box("Light_Switch", house, new Vector3(0.9f, 1.3f, -d / 2f + 0.12f), new Vector3(0.08f, 0.12f, 0.03f), p.Switch, true, false);
            BoxCollider switchCollider = switchGo.GetComponent<BoxCollider>();
            switchCollider.size = new Vector3(2.5f, 2f, 4f); // easier to aim at
            LightSwitch lightSwitch = switchGo.AddComponent<LightSwitch>();
            SetRefArray(lightSwitch, "lights", new Object[] { bulb });

            return house;
        }

        private static void BuildNeighbourhood(Palette p)
        {
            Transform street = new GameObject("Neighbourhood").transform;
            // West side faces east (-90), east side faces west (90).
            BuildHouse("House_Neighbour_01", new Vector3(-9f, 0f, 9f), -90f, 6f, 5f, 2.7f, p.WallBlue, p, true).SetParent(street, true);
            BuildHouse("House_Neighbour_02", new Vector3(-9.5f, 0f, -7f), -90f, 7f, 6f, 2.9f, p.Wall, p, false).SetParent(street, true);
            BuildHouse("House_Neighbour_03", new Vector3(9f, 0f, 14f), 90f, 6f, 5f, 2.6f, p.WallGreen, p, true).SetParent(street, true);
            BuildHouse("House_Neighbour_04", new Vector3(9.5f, 0f, -14f), 90f, 8f, 6f, 3f, p.Wall, p, true).SetParent(street, true);
            BuildHouse("House_Neighbour_05", new Vector3(-10f, 0f, 24f), -90f, 6f, 5f, 2.7f, p.WallGreen, p, true).SetParent(street, true);
            BuildHouse("Shop_Kiosk", new Vector3(-8f, 0f, -22f), -90f, 4f, 3f, 2.5f, p.WallBlue, p, true).SetParent(street, true);
        }

        /// <summary>
        /// Builds a simple house: floor, four walls, a door opening with a working hinged door, and a tilted metal roof.
        /// Local -Z is the front of the house.
        /// </summary>
        private static Transform BuildHouse(string name, Vector3 position, float yRotation, float w, float d, float h,
            Material wallMat, Palette p, bool lockedDoor)
        {
            const float t = 0.2f;   // wall thickness
            const float dw = 1.1f;  // door width
            const float dh = 2.15f; // door height

            Transform root = new GameObject(name).transform;
            root.SetPositionAndRotation(position, Quaternion.Euler(0f, yRotation, 0f));

            Box("Floor", root, new Vector3(0f, 0.025f, 0f), new Vector3(w, 0.05f, d), p.Floor);
            Box("Wall_Back", root, new Vector3(0f, h / 2f, d / 2f), new Vector3(w, h, t), wallMat);
            Box("Wall_Left", root, new Vector3(-w / 2f, h / 2f, 0f), new Vector3(t, h, d), wallMat);
            Box("Wall_Right", root, new Vector3(w / 2f, h / 2f, 0f), new Vector3(t, h, d), wallMat);

            float sideWidth = (w - dw) / 2f;
            float sideCentre = dw / 2f + sideWidth / 2f;
            Box("Wall_Front_Left", root, new Vector3(-sideCentre, h / 2f, -d / 2f), new Vector3(sideWidth, h, t), wallMat);
            Box("Wall_Front_Right", root, new Vector3(sideCentre, h / 2f, -d / 2f), new Vector3(sideWidth, h, t), wallMat);
            Box("Wall_Front_Top", root, new Vector3(0f, dh + (h - dh) / 2f, -d / 2f), new Vector3(dw, h - dh, t), wallMat);

            BuildGableRoof(root, w, d, h, t, wallMat, p.Roof);
            BuildShutters(root, w, d, t, sideWidth, sideCentre, p.Wood);

            var hinge = new GameObject("Door_Hinge").transform;
            hinge.SetParent(root, false);
            hinge.localPosition = new Vector3(-dw / 2f, 0.05f, -d / 2f);
            float panelHeight = dh - 0.07f;
            Box("Door_Panel", hinge, new Vector3(dw / 2f, panelHeight / 2f, 0f), new Vector3(dw - 0.04f, panelHeight, 0.05f), p.Wood, true, false);
            Door door = hinge.gameObject.AddComponent<Door>();
            SetBool(door, "isLocked", lockedDoor);

            return root;
        }

        /// <summary>
        /// Two sloped metal panels meeting at a ridge, plus triangular wall pieces filling the gable ends.
        /// </summary>
        private static void BuildGableRoof(Transform root, float w, float d, float h, float t, Material wallMat, Material roofMat)
        {
            const float pitch = 18f;
            const float overhang = 0.35f;
            float tan = Mathf.Tan(pitch * Mathf.Deg2Rad);
            float halfSpan = d / 2f + overhang;
            float slopeLength = halfSpan / Mathf.Cos(pitch * Mathf.Deg2Rad);
            float ridgeHeight = h + 0.05f + (d / 2f) * tan;
            float panelCentreY = ridgeHeight - (halfSpan / 2f) * tan;

            GameObject front = Box("Roof_Front", root, new Vector3(0f, panelCentreY, -halfSpan / 2f), new Vector3(w + 0.6f, 0.06f, slopeLength), roofMat);
            front.transform.localRotation = Quaternion.Euler(-pitch, 0f, 0f);
            GameObject back = Box("Roof_Back", root, new Vector3(0f, panelCentreY, halfSpan / 2f), new Vector3(w + 0.6f, 0.06f, slopeLength), roofMat);
            back.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);

            // Gable triangles: a cube turned 45 degrees inside a squashed parent makes a diamond;
            // its lower half hides inside the wall, the upper half fills the triangle under the roof.
            foreach (float side in new[] { -1f, 1f })
            {
                var squash = new GameObject(side < 0f ? "Gable_Left" : "Gable_Right").transform;
                squash.SetParent(root, false);
                squash.localPosition = new Vector3(side * w / 2f, h, 0f);
                squash.localScale = new Vector3(1f, tan, 1f);
                float s = d / Mathf.Sqrt(2f);
                GameObject gable = Box("Gable", squash, Vector3.zero, new Vector3(t, s, s), wallMat, false);
                gable.transform.localRotation = Quaternion.Euler(45f, 0f, 0f);
                squash.gameObject.isStatic = true;
            }
        }

        /// <summary>Closed wooden window shutters on the outside walls.</summary>
        private static void BuildShutters(Transform root, float w, float d, float t, float sideWidth, float sideCentre, Material woodMat)
        {
            const float size = 0.9f;
            const float y = 1.45f;
            float outFront = -d / 2f - t / 2f - 0.03f;
            float outBack = d / 2f + t / 2f + 0.03f;
            float outSide = w / 2f + t / 2f + 0.03f;

            if (sideWidth >= 1.4f)
            {
                Box("Shutter_Front_L", root, new Vector3(-sideCentre, y, outFront), new Vector3(size, size, 0.05f), woodMat, false);
                Box("Shutter_Front_R", root, new Vector3(sideCentre, y, outFront), new Vector3(size, size, 0.05f), woodMat, false);
            }
            Box("Shutter_Back", root, new Vector3(w / 4f, y, outBack), new Vector3(size, size, 0.05f), woodMat, false);
            if (d >= 4f)
            {
                Box("Shutter_Left", root, new Vector3(-outSide, y, 0f), new Vector3(0.05f, size, size), woodMat, false);
                Box("Shutter_Right", root, new Vector3(outSide, y, 0f), new Vector3(0.05f, size, size), woodMat, false);
            }
        }

        /// <summary>Low concrete-block compound wall around a house, with an opening for the gate.</summary>
        private static void BuildCompoundWall(Transform house, float w, float d, Material blockMat)
        {
            const float height = 1.4f;
            const float t = 0.18f;
            const float gate = 2.4f;
            float cw = w + 4f;
            float cd = d + 4f;
            Transform root = new GameObject("Compound_Wall").transform;
            root.SetParent(house, false);

            Box("Back", root, new Vector3(0f, height / 2f, cd / 2f), new Vector3(cw, height, t), blockMat);
            Box("Left", root, new Vector3(-cw / 2f, height / 2f, 0f), new Vector3(t, height, cd), blockMat);
            Box("Right", root, new Vector3(cw / 2f, height / 2f, 0f), new Vector3(t, height, cd), blockMat);
            float segment = (cw - gate) / 2f;
            float centre = gate / 2f + segment / 2f;
            Box("Front_L", root, new Vector3(-centre, height / 2f, -cd / 2f), new Vector3(segment, height, t), blockMat);
            Box("Front_R", root, new Vector3(centre, height / 2f, -cd / 2f), new Vector3(segment, height, t), blockMat);
        }

        private static void BuildStreetDetails(Palette p)
        {
            Transform street = new GameObject("Street_Details").transform;

            // Wooden power poles along the west side of the road, with wires and a few sodium street lamps.
            const float poleX = -3.8f;
            const float poleHeight = 7f;
            const float spacing = 16f;
            float[] poleZ = { -32f, -16f, 0f, 16f, 32f };
            for (int i = 0; i < poleZ.Length; i++)
            {
                Transform pole = new GameObject($"Power_Pole_{i:00}").transform;
                pole.SetParent(street, false);
                pole.localPosition = new Vector3(poleX, 0f, poleZ[i]);

                var post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                post.name = "Post";
                post.transform.SetParent(pole, false);
                post.transform.localPosition = new Vector3(0f, poleHeight / 2f, 0f);
                post.transform.localScale = new Vector3(0.22f, poleHeight / 2f, 0.22f);
                post.GetComponent<Renderer>().sharedMaterial = p.Pole;
                post.isStatic = true;

                Box("Crossarm", pole, new Vector3(0f, poleHeight - 0.4f, 0f), new Vector3(1.4f, 0.1f, 0.1f), p.Pole, false);

                if (i < poleZ.Length - 1)
                {
                    foreach (float offset in new[] { -0.6f, 0.6f })
                    {
                        Box("Wire", pole, new Vector3(offset, poleHeight - 0.5f, spacing / 2f), new Vector3(0.025f, 0.025f, spacing), p.Wire, false);
                    }
                }

                // Lamps: pole 2 flickers, pole 1 is dead, pole 3 works.
                bool hasLamp = i >= 1 && i <= 3;
                if (!hasLamp) continue;
                bool dead = i == 1;

                Box("Lamp_Arm", pole, new Vector3(0.6f, 5.2f, 0f), new Vector3(1.2f, 0.08f, 0.08f), p.Pole, false);
                Box("Lamp_Head", pole, new Vector3(1.2f, 5.12f, 0f), new Vector3(0.35f, 0.12f, 0.2f), dead ? p.LampOff : p.LampOn, false);
                if (dead) continue;

                var lampGo = new GameObject("Street_Light");
                lampGo.transform.SetParent(pole, false);
                lampGo.transform.localPosition = new Vector3(1.2f, 4.9f, 0f);
                Light lamp = lampGo.AddComponent<Light>();
                lamp.type = LightType.Point;
                lamp.color = new Color(1f, 0.62f, 0.3f);
                lamp.intensity = 2.5f;
                lamp.range = 14f;
                lamp.shadows = LightShadows.None;
                if (i == 2) lampGo.AddComponent<FlickeringLight>();
            }

            // Banana plants around the houses.
            Transform plants = new GameObject("Banana_Plants").transform;
            plants.SetParent(street, false);
            Vector3[] spots =
            {
                new Vector3(7f, 0f, 4.6f), new Vector3(13f, 0f, -4.6f), new Vector3(-6f, 0f, 3f),
                new Vector3(-7f, 0f, -12f), new Vector3(12.5f, 0f, 9f), new Vector3(-13f, 0f, 18f),
                new Vector3(6f, 0f, -21f), new Vector3(-5.5f, 0f, -17f)
            };
            for (int i = 0; i < spots.Length; i++)
            {
                BuildBananaPlant($"Banana_{i:00}", plants, spots[i], i * 37f, p);
            }
        }

        private static void BuildBananaPlant(string name, Transform parent, Vector3 position, float yaw, Palette p)
        {
            Transform root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.localPosition = position;
            root.localRotation = Quaternion.Euler(0f, yaw, 0f);

            const float stemHeight = 2.1f;
            var stem = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            stem.name = "Stem";
            stem.transform.SetParent(root, false);
            stem.transform.localPosition = new Vector3(0f, stemHeight / 2f, 0f);
            stem.transform.localScale = new Vector3(0.22f, stemHeight / 2f, 0.22f);
            stem.GetComponent<Renderer>().sharedMaterial = p.Banana;
            stem.isStatic = true;

            // Each leaf has two segments: the inner half rises from the stem, the outer half droops,
            // which gives the arched shape of a banana leaf.
            const int leafCount = 8;
            const float innerLength = 1.0f;
            const float outerLength = 1.1f;
            for (int i = 0; i < leafCount; i++)
            {
                Transform pivot = new GameObject($"Leaf_{i}").transform;
                pivot.SetParent(root, false);
                pivot.localPosition = new Vector3(0f, stemHeight - 0.1f + (i % 3) * 0.12f, 0f);
                float rise = 28f + (i % 3) * 10f;
                pivot.localRotation = Quaternion.Euler(-rise, i * (360f / leafCount) + (i % 2) * 18f, 0f);

                GameObject inner = Box("Leaf_Inner", pivot, new Vector3(0f, 0f, innerLength / 2f), new Vector3(0.55f, 0.02f, innerLength), p.Banana, false, false);
                inner.isStatic = true;

                Transform bend = new GameObject("Leaf_Bend").transform;
                bend.SetParent(pivot, false);
                bend.localPosition = new Vector3(0f, 0f, innerLength);
                bend.localRotation = Quaternion.Euler(rise + 30f + (i % 2) * 10f, 0f, 0f);

                GameObject outer = Box("Leaf_Outer", bend, new Vector3(0f, 0f, outerLength / 2f), new Vector3(0.42f, 0.02f, outerLength), p.Banana, false, false);
                outer.isStatic = true;
            }
        }

        // ---------------------------------------------------------------- player and camera

        private static GameObject BuildPlayer(Vector3 position, float yaw, Palette p,
            out PlayerInputReader input, out Stamina stamina, out PlayerMotor motor, out Interactor interactor,
            out Transform fpAnchor, out Transform tpPivot, out Transform bodyVisual, out Renderer[] bodyRenderers)
        {
            var player = new GameObject("Player_Lwano");
            player.tag = "Player";
            player.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));

            CharacterController cc = player.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.3f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.stepOffset = 0.35f;
            cc.slopeLimit = 45f;
            cc.skinWidth = 0.04f;
            cc.minMoveDistance = 0f;

            // Placeholder body until Lwano's real model exists.
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body_Placeholder";
            body.transform.SetParent(player.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            body.transform.localScale = new Vector3(0.6f, 0.9f, 0.6f);
            body.GetComponent<Renderer>().sharedMaterial = p.Player;
            Object.DestroyImmediate(body.GetComponent<Collider>());

            // Small band on the face so you can see which way he faces in third person.
            var visor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visor.name = "Facing_Marker";
            visor.transform.SetParent(body.transform, false);
            visor.transform.localPosition = new Vector3(0f, 0.72f, 0.43f);
            visor.transform.localScale = new Vector3(0.53f, 0.09f, 0.17f);
            visor.GetComponent<Renderer>().sharedMaterial = p.Lava;
            Object.DestroyImmediate(visor.GetComponent<Collider>());

            fpAnchor = new GameObject("CameraAnchor_FirstPerson").transform;
            fpAnchor.SetParent(player.transform, false);
            fpAnchor.localPosition = new Vector3(0f, 1.65f, 0.08f);

            tpPivot = new GameObject("CameraPivot_ThirdPerson").transform;
            tpPivot.SetParent(player.transform, false);
            tpPivot.localPosition = new Vector3(0f, 1.45f, 0f);

            SetLayerRecursively(player, IgnoreRaycastLayer);

            input = player.AddComponent<PlayerInputReader>();
            stamina = player.AddComponent<Stamina>();
            motor = player.AddComponent<PlayerMotor>();
            interactor = player.AddComponent<Interactor>();

            bodyVisual = body.transform;
            bodyRenderers = new Renderer[] { body.GetComponent<Renderer>(), visor.GetComponent<Renderer>() };
            return player;
        }

        private static CameraModeController BuildCamera(PlayerInputReader input, Transform player, Transform fpAnchor, Transform tpPivot, Renderer[] bodyRenderers)
        {
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 250f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = NightFogColor; // matches the fog so the horizon blends in
            camGo.AddComponent<AudioListener>();

            UniversalAdditionalCameraData cameraData = cam.GetUniversalAdditionalCameraData();
            cameraData.renderPostProcessing = true;
            cameraData.antialiasing = AntialiasingMode.FastApproximateAntialiasing; // cheapest anti-aliasing
            camGo.transform.SetPositionAndRotation(fpAnchor.position, player.rotation);

            CameraModeController controller = camGo.AddComponent<CameraModeController>();
            SetRef(controller, "input", input);
            SetRef(controller, "player", player);
            SetRef(controller, "firstPersonAnchor", fpAnchor);
            SetRef(controller, "thirdPersonPivot", tpPivot);
            SetRefArray(controller, "hideInFirstPerson", bodyRenderers);
            return controller;
        }

        // ---------------------------------------------------------------- HUD

        private static void BuildHud(Interactor interactor, Stamina stamina)
        {
            var canvasGo = new GameObject("HUD", typeof(Canvas), typeof(CanvasScaler));
            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // Crosshair dot.
            var crosshair = new GameObject("Crosshair", typeof(RectTransform), typeof(Image));
            crosshair.transform.SetParent(canvasGo.transform, false);
            RectTransform crossRect = crosshair.GetComponent<RectTransform>();
            crossRect.anchorMin = crossRect.anchorMax = new Vector2(0.5f, 0.5f);
            crossRect.sizeDelta = new Vector2(6f, 6f);
            crosshair.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.75f);
            crosshair.GetComponent<Image>().raycastTarget = false;

            // Interaction prompt.
            var promptGo = new GameObject("InteractionPrompt", typeof(RectTransform));
            promptGo.transform.SetParent(canvasGo.transform, false);
            RectTransform promptRect = promptGo.GetComponent<RectTransform>();
            promptRect.anchorMin = promptRect.anchorMax = new Vector2(0.5f, 0.5f);
            promptRect.anchoredPosition = new Vector2(0f, -70f);
            promptRect.sizeDelta = new Vector2(800f, 60f);
            TextMeshProUGUI promptText = promptGo.AddComponent<TextMeshProUGUI>();
            promptText.fontSize = 30f;
            promptText.alignment = TextAlignmentOptions.Center;
            promptText.color = new Color(0.95f, 0.93f, 0.88f, 1f);
            promptText.raycastTarget = false;
            promptText.text = string.Empty;
            promptGo.SetActive(false);

            // Stamina bar.
            var barGo = new GameObject("StaminaBar", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            barGo.transform.SetParent(canvasGo.transform, false);
            RectTransform barRect = barGo.GetComponent<RectTransform>();
            barRect.anchorMin = barRect.anchorMax = new Vector2(0.5f, 0f);
            barRect.anchoredPosition = new Vector2(0f, 60f);
            barRect.sizeDelta = new Vector2(320f, 6f);
            barGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.45f);
            barGo.GetComponent<Image>().raycastTarget = false;
            barGo.GetComponent<CanvasGroup>().alpha = 0f;

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(barGo.transform, false);
            RectTransform fillRect = fillGo.GetComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;
            Image fillImage = fillGo.GetComponent<Image>();
            fillImage.raycastTarget = false;

            InteractionPromptUI promptUi = canvasGo.AddComponent<InteractionPromptUI>();
            SetRef(promptUi, "interactor", interactor);
            SetRef(promptUi, "label", promptText);

            StaminaBarUI staminaUi = canvasGo.AddComponent<StaminaBarUI>();
            SetRef(staminaUi, "stamina", stamina);
            SetRef(staminaUi, "fill", fillRect);
            SetRef(staminaUi, "fillImage", fillImage);
            SetRef(staminaUi, "group", barGo.GetComponent<CanvasGroup>());

            canvasGo.AddComponent<DevLanguageToggle>();
        }

        // ---------------------------------------------------------------- helpers

        private static GameObject Box(string name, Transform parent, Vector3 localPosition, Vector3 size, Material material,
            bool keepCollider = true, bool isStatic = true, bool visible = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = size;

            if (!visible)
            {
                Object.DestroyImmediate(go.GetComponent<MeshRenderer>());
                Object.DestroyImmediate(go.GetComponent<MeshFilter>());
            }
            else if (material != null)
            {
                go.GetComponent<Renderer>().sharedMaterial = material;
            }

            if (!keepCollider)
            {
                Object.DestroyImmediate(go.GetComponent<Collider>());
            }

            go.isStatic = isStatic;
            return go;
        }

        private static void SetLayerRecursively(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform)
            {
                SetLayerRecursively(child.gameObject, layer);
            }
        }

        private static void SetRef(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(field);
            if (prop == null)
            {
                Debug.LogError($"[KivuVita] Field '{field}' not found on {target.GetType().Name}.");
                return;
            }
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetRefArray(Object target, string field, Object[] values)
        {
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(field);
            if (prop == null || !prop.isArray)
            {
                Debug.LogError($"[KivuVita] Array field '{field}' not found on {target.GetType().Name}.");
                return;
            }
            prop.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
            {
                prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetBool(Object target, string field, bool value)
        {
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(field);
            if (prop == null)
            {
                Debug.LogError($"[KivuVita] Field '{field}' not found on {target.GetType().Name}.");
                return;
            }
            prop.boolValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            string name = Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, name);
        }

        private static void AddSceneToBuildSettings(string path)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (!scenes.Exists(s => s.path == path))
            {
                scenes.Insert(0, new EditorBuildSettingsScene(path, true));
                EditorBuildSettings.scenes = scenes.ToArray();
            }
        }
    }
}

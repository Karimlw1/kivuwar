using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace KivuVita.EditorTools
{
    /// <summary>
    /// Builds the small film sets for the opening montage (the journey ahead, shown backwards):
    /// Sake's sign and market street, the road out with the army, the forest track, the blocked road,
    /// the road down to Goma, Goma by the lake under the volcano, and Sake at dusk with smoke rising.
    /// They sit far outside the play area (x = 3000) and stay switched off except during the montage.
    /// Called by CombatSetup (KivuVita > 10 / 13).
    /// </summary>
    public static class MontageSetup
    {
        public const float BaseX = 3000f, Spacing = 900f;
        public static readonly string[] Sets = { "Sake", "LeaveSake", "Forest", "Obstacles", "RoadGoma", "Goma", "Dusk" };
        private const string MatDir = "Assets/Materials/Montage";

        private static Material lamp, ground, grass, laterite, asphalt, white, army, rust, tyre, rock, water, volcano, hills, signWhite, roofRust, roofGrey, roofBlue, roofRed, wallA, wallB, flag;
        private static GameObject[] trees, shacks, packTrees = new GameObject[0], tyreProps = new GameObject[0];
        private static bool roadPhoto;

        public static Vector3 Origin(int set) => new Vector3(BaseX, 0f, set * Spacing);

        public static string Build()
        {
            GameObject old = GameObject.Find("Opening_Montage");
            if (old != null) Object.DestroyImmediate(old);
            LoadAssets();
            Random.State saved = Random.state; Random.InitState(5150);
            var root = new GameObject("Opening_Montage");
            try
            {
                for (int i = 0; i < Sets.Length; i++)
                {
                    Transform s = new GameObject("Set_" + Sets[i]).transform;
                    s.SetParent(root.transform, false);
                    s.position = Origin(i);
                    // Goma and the road down to it: a hilltop to stand on, and the valley far below for the city and the lake.
                    if (i == 5) { Ground(s, 160f); Valley(s, -82f); }
                    else if (i == 4) { Ground(s, 300f); Valley(s, -42f); }
                    else Ground(s, 900f);
                    switch (Sets[i])
                    {
                        case "Sake": SetSake(s); break;
                        case "LeaveSake": SetLeave(s); break;
                        case "Forest": SetForest(s); break;
                        case "Obstacles": SetObstacles(s); break;
                        case "RoadGoma": SetRoadGoma(s); break;
                        case "Goma": SetGoma(s); break;
                        case "Dusk": SetDusk(s); break;
                    }
                }
            }
            finally { Random.state = saved; }
            root.SetActive(false);
            return "Opening montage sets built.";
        }

        // ------------------------------------------------------------------ end of Act I: the road to Goma, the room in Goma

        private static GameObject RootNamed(string name) =>
            Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(t => t.parent == null && t.name == name).Select(t => t.gameObject).FirstOrDefault();

        /// <summary>A solid box: drawn, with a collider (you can stand on it and crash into it).</summary>
        private static GameObject Solid(Transform parent, string name, Vector3 pos, Vector3 size, Material m)
        {
            var g = Prim(PrimitiveType.Cube, parent, name, pos, size, m);
            g.AddComponent<BoxCollider>();
            g.isStatic = true;
            return g;
        }

        /// <summary>One box collider around everything a prop draws, so a car hits it (from the meshes themselves:
        /// renderer bounds are not updated yet right after a prefab is placed).</summary>
        private static void BoundsCollider(GameObject g)
        {
            bool any = false; Bounds b = default;
            Matrix4x4 toRoot = g.transform.worldToLocalMatrix;
            foreach (MeshFilter mf in g.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                Bounds mb = mf.sharedMesh.bounds;
                Matrix4x4 m = toRoot * mf.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 p = m.MultiplyPoint3x4(c);
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
            if (!any) return;
            foreach (Collider old in g.GetComponents<Collider>()) Object.DestroyImmediate(old);
            var box = g.AddComponent<BoxCollider>(); box.center = b.center; box.size = b.size * 0.92f;
        }

        /// <summary>
        /// About 1 km of the road to Goma at night, far from the town (switched off until the story needs it):
        /// asphalt through forest, tyres and wrecks on the way, an abandoned car at the start, Goma's lights far
        /// below at the end. Then the small room in Goma where Lwano wakes up.
        /// </summary>
        public static string BuildEndOfActOne()
        {
            foreach (string n in new[] { "Road_To_Goma", "Goma_Room", "Family_Interior" }) { var o = RootNamed(n); if (o != null) Object.DestroyImmediate(o); }
            LoadAssets();
            Random.State saved = Random.state; Random.InitState(2311);
            try { BuildDriveRoad(); BuildGomaRoom(); BuildFamilyInterior(); }
            finally { Random.state = saved; }
            return "Road to Goma and Goma room built.";
        }

        private static void BuildDriveRoad()
        {
            float L = KivuVita.Story.ActOneRoad.RoadLength;
            var s = new GameObject("Road_To_Goma").transform;
            s.position = KivuVita.Story.ActOneRoad.RoadOrigin;

            var ground = Prim(PrimitiveType.Plane, s, "Ground", new Vector3(0f, 0f, L / 2f), new Vector3(30f, 1f, (L + 300f) / 10f), grass);
            ground.AddComponent<MeshCollider>(); ground.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            Material road = DryAsphalt();
            road.SetTextureScale("_BaseMap", new Vector2(1f, (L + 60f) / RoadTile));
            var strip = Prim(PrimitiveType.Quad, s, "Asphalt", new Vector3(0f, 0.04f, L / 2f), new Vector3(8f, L + 60f, 1f), road);
            strip.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);       // a flat quad: the texture maps once across, edge to edge
            Strip(s, "Shoulder_L", new Vector3(-5f, 0.015f, L / 2f), 2.2f, L + 60f, laterite);
            Strip(s, "Shoulder_R", new Vector3(5f, 0.015f, L / 2f), 2.2f, L + 60f, laterite);

            // A real forest on both sides: every tree model we have (eucalyptus, ficus, mango, palms, the tree pack),
            // big trees at the back, a wall of shrubs and young trees along the road edge, tall grass on the verge.
            var vegetation = LoadModels("Assets/Models/Vegetation", n => true);
            GameObject[] bigTrees = vegetation.Where(t => !t.name.StartsWith("Shrub") && !t.name.StartsWith("Banana")).Concat(packTrees).ToArray();
            GameObject[] shrubs = vegetation.Where(t => t.name.StartsWith("Shrub") || t.name.StartsWith("Banana")).ToArray();
            void Plant(GameObject prefab, float x, float z, float scale)
            {
                if (prefab == null) return;
                var g = (GameObject)PrefabUtility.InstantiatePrefab(prefab, s);
                Quaternion baseRot = g.transform.localRotation;
                g.transform.localPosition = new Vector3(x, 0f, z);
                g.transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * baseRot;
                g.transform.localScale *= scale;
                foreach (Collider c in g.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                foreach (Transform t in g.GetComponentsInChildren<Transform>(true)) if (t.name.StartsWith("COL")) t.gameObject.SetActive(false);
            }
            for (int i = 0; i < 700 && bigTrees.Length > 0; i++)
            {
                float side = Random.value < 0.5f ? -1f : 1f;
                float d = 8.5f + Mathf.Pow(Random.value, 1.6f) * 70f;          // thicker near the road
                Plant(bigTrees[Random.Range(0, bigTrees.Length)], side * d, Random.Range(-40f, L + 40f), Random.Range(0.85f, 1.45f));
            }
            for (int i = 0; i < 420 && shrubs.Length > 0; i++)
            {
                float side = Random.value < 0.5f ? -1f : 1f;
                Plant(shrubs[Random.Range(0, shrubs.Length)], side * Random.Range(7.2f, 14f), Random.Range(-30f, L + 30f), Random.Range(0.8f, 1.5f));
            }
            Mesh clump = AssetDatabase.FindAssets("GrassClump t:Mesh").Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<Mesh>).FirstOrDefault(m => m != null);
            Material tall = Town("Grass_Tall"), dry = Town("Grass_Tall_Dry") ?? tall;
            for (int i = 0; i < 900 && clump != null && tall != null; i++)
            {
                float side = Random.value < 0.5f ? -1f : 1f;
                var g = new GameObject("Grass"); g.transform.SetParent(s, false);
                g.transform.localPosition = new Vector3(side * Random.Range(6.6f, 9.5f), 0f, Random.Range(-30f, L + 30f));
                g.transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                float sc = Random.Range(0.9f, 1.5f); g.transform.localScale = new Vector3(sc, sc * Random.Range(0.9f, 1.3f), sc);
                g.AddComponent<MeshFilter>().sharedMesh = clump;
                g.AddComponent<MeshRenderer>().sharedMaterial = Random.value < 0.35f ? dry : tall;
            }
            // Tyres on the shoulders all the way.
            for (int i = 0; i < 70 && tyreProps.Length > 0; i++)
            {
                var g = (GameObject)PrefabUtility.InstantiatePrefab(tyreProps[Random.Range(0, tyreProps.Length)], s);
                bool lying = Random.value < 0.6f; float side = Random.value < 0.5f ? -1f : 1f;
                g.transform.localPosition = new Vector3(side * Random.Range(4.6f, 7.5f), lying ? 0f : 0.3f, Random.Range(10f, L));
                g.transform.localRotation = Quaternion.Euler(lying ? 90f : 0f, Random.Range(0f, 360f), 0f);
            }
            // Wrecks: on the shoulders, and a few across the lanes to drive around.
            string[] wrecks = { "RustyCar_A", "RustyCar_A" };    // B did not draw on the road (faces inside out): A only, turned differently each time
            for (int i = 0; i < 9; i++)
            {
                float z = 90f + i * 110f + Random.Range(-20f, 20f);
                float x = (i % 2 == 0 ? -1f : 1f) * Random.Range(5.6f, 6.8f);       // pushed off onto the verge
                int before = s.childCount;
                if (!Wreck(s, wrecks[i % 2], new Vector3(x, 0f, z), Random.Range(0f, 360f), Random.Range(-4f, 4f)))
                    BurntTruck(s, new Vector3(x, 0f, z), Random.Range(0f, 360f));
                if (s.childCount > before) BoundsCollider(s.GetChild(s.childCount - 1).gameObject);
            }
            Pickup(s, new Vector3(-5.8f, 0f, 520f), 12f, army); BoundsCollider(s.GetChild(s.childCount - 1).gameObject);
            Pickup(s, new Vector3(6.2f, 0f, 840f), 170f, army); BoundsCollider(s.GetChild(s.childCount - 1).gameObject);
            // Stones fallen on the road.
            GameObject stone = GraphicsUpgrade.Prop("Stone");
            for (int i = 0; i < 30 && stone != null; i++)
            {
                var g = (GameObject)PrefabUtility.InstantiatePrefab(stone, s);
                float sc = Random.Range(0.3f, 0.8f);
                g.transform.localPosition = new Vector3((Random.value < 0.5f ? -1f : 1f) * Random.Range(4.8f, 7f), 0f, Random.Range(40f, L));
                g.transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                g.transform.localScale = new Vector3(sc * 1.2f, sc * 0.8f, sc);
                foreach (Collider c in g.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            }
            // Invisible limits: the forest is too thick to drive into.
            foreach (float side in new[] { -1f, 1f })
            {
                var w = new GameObject("Limit"); w.transform.SetParent(s, false);
                w.transform.localPosition = new Vector3(side * 13f, 3f, L / 2f);
                w.AddComponent<BoxCollider>().size = new Vector3(1f, 8f, L + 200f);
            }
            var back = new GameObject("Limit_Back"); back.transform.SetParent(s, false);
            back.transform.localPosition = new Vector3(0f, 3f, -45f); back.AddComponent<BoxCollider>().size = new Vector3(30f, 8f, 1f);
            Hills(s, 1300f);
            // Goma far below at the end of the road, and the lake.
            Valley(s, -42f);
            City(s, new Vector3(0f, -40f, L + 700f), 1200f, 600f, 2600);
            Lake(s, new Vector3(800f, -42f, L + 1100f), 2400f);

            var start = new GameObject("Road_Start").transform; start.SetParent(s, false); start.localPosition = new Vector3(2.5f, 0f, -20f);
            var end = new GameObject("Road_End").transform; end.SetParent(s, false); end.localPosition = new Vector3(0f, 0f, L - 60f);

            // The abandoned car: the UAZ jeep if it was converted, else the first Goma car. Door side to the road.
            var cars = GraphicsUpgrade.GomaCars();
            GameObject pick = cars.FirstOrDefault(c => c.name.ToUpperInvariant().Contains("UAZ")) ?? cars.FirstOrDefault();
            if (pick != null)
            {
                var car = (GameObject)PrefabUtility.InstantiatePrefab(pick, s);
                car.name = "Car_Escape";
                car.transform.localPosition = new Vector3(-4.6f, 0.4f, 8f);
                car.transform.localRotation = Quaternion.Euler(0f, 14f, 0f);
            }
            s.gameObject.SetActive(false);
        }

        /// <summary>Metres of road one copy of the highway texture covers (lengthwise).</summary>
        public const float RoadTile = 12.9f;

        /// <summary>
        /// The road surface: the downloaded highway texture (worn asphalt, white edge lines, dashed centre line),
        /// cut to two lanes, with its own bumps and roughness. Dry and matte: the old road photo looked like water.
        /// Falls back to the plain dry asphalt made in code.
        /// </summary>
        public static Material DryAsphalt()
        {
            const string path = "Assets/Materials/Town/Asphalt_Dry.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            bool highway = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/Road/Road_Highway_Color.png") != null;
            string pre = highway ? "Assets/Textures/Road/Road_Highway" : "Assets/Textures/Road/Asphalt_Dry";
            var col = AssetDatabase.LoadAssetAtPath<Texture2D>(pre + "_Color.png");
            string nrmPath = pre + "_Normal.png", msPath = pre + "_MetalSmooth.png";
            if (AssetImporter.GetAtPath(nrmPath) is TextureImporter ti && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; ti.SaveAndReimport(); }
            if (AssetImporter.GetAtPath(msPath) is TextureImporter mi && mi.sRGBTexture) { mi.sRGBTexture = false; mi.SaveAndReimport(); }
            var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>(nrmPath);
            var ms = AssetDatabase.LoadAssetAtPath<Texture2D>(msPath);
            m.SetTexture("_BaseMap", col); m.SetColor("_BaseColor", Color.white);
            if (nrm != null) { m.SetTexture("_BumpMap", nrm); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
            if (ms != null) { m.SetTexture("_MetallicGlossMap", ms); m.EnableKeyword("_METALLICSPECGLOSSMAP"); m.SetFloat("_Smoothness", 0.55f); }
            else m.SetFloat("_Smoothness", 0.06f);
            m.SetFloat("_Metallic", 0f);
            EditorUtility.SetDirty(m);
            // The asphalt road out of Sake gets the same surface.
            var sake = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Town/Goma_Asphalt.mat");
            if (sake != null)
            {
                sake.CopyPropertiesFromMaterial(m);
                sake.SetTextureScale("_BaseMap", new Vector2(1f, 6f / RoadTile));      // that mesh repeats its UVs every 6 m
                EditorUtility.SetDirty(sake);
            }
            return m;
        }

        /// <summary>
        /// Inside the family's house, the night they fled: a lava-stone and plank room lit by one oil lamp on the
        /// table, the letter on the table under the lamp, the chairs pushed back (one on the floor), a bed with the
        /// blanket thrown aside, pots, jerrycans, a basket, clothes dropped on the floor, the family photo on the wall.
        /// Built far from the town and switched on only for that scene.
        /// </summary>
        private static void BuildFamilyInterior()
        {
            var r = new GameObject("Family_Interior").transform;
            r.position = new Vector3(-3000f, 0f, -1400f);
            Material floor = Town("Concrete_Town") ?? Mat("Room_Floor", new Color(0.45f, 0.45f, 0.44f), 0.15f);
            Material wall = Town("Paint_Ochre") ?? Town("Planks_Old");
            Material planks = Town("Planks_Old") ?? wall;
            Material stone = rock ?? wall;
            Material roof = roofRust ?? wall;
            Material wood = Town("Bed_Wood") ?? Town("Wood_Weathered"), dark = Town("Bed_Wood_Dark") ?? wood;
            Material foam = Town("Bed_Mattress") ?? floor, sheet = Town("Bed_Sheet") ?? floor, cloth = Town("Bed_Blanket") ?? floor;
            Material fab1 = Town("Fabric_Blue") ?? cloth, fab2 = Town("Fabric_Green") ?? cloth, fab3 = Town("Fabric_Red") ?? cloth;
            Material metal = Town("Metal_Door") ?? dark, jerryMat = Mat("Jerrycan_Blue", new Color(0.1f, 0.25f, 0.55f), 0.35f);
            Material paper = Mat("Letter_Paper", new Color(0.93f, 0.92f, 0.88f), 0.05f);
            var paperTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/AmbientCG/Paper003/Paper003_Color.jpg");
            if (paperTex != null) { paper.SetTexture("_BaseMap", paperTex); EditorUtility.SetDirty(paper); }
            Material photo = Mat("Photo_Frame", new Color(0.12f, 0.1f, 0.08f), 0.3f);
            const float W = 5.2f, D = 5f, H = 2.7f;

            // Room: floor, ceiling, lava-stone base and painted plank walls, a window with a shutter, the door.
            Solid(r, "Floor", new Vector3(0f, -0.05f, 0f), new Vector3(W + 0.4f, 0.1f, D + 0.4f), floor);
            Solid(r, "Ceiling", new Vector3(0f, H + 0.05f, 0f), new Vector3(W + 0.4f, 0.1f, D + 0.4f), roof);
            foreach (float sx in new[] { -1f, 1f })
            {
                Solid(r, "Wall_Side", new Vector3(sx * (W / 2f + 0.05f), H / 2f, 0f), new Vector3(0.1f, H, D), wall);
                Prim(PrimitiveType.Cube, r, "Base", new Vector3(sx * (W / 2f - 0.02f), 0.35f, 0f), new Vector3(0.05f, 0.7f, D), stone);
            }
            Solid(r, "Wall_Back_L", new Vector3(-1.45f, H / 2f, D / 2f + 0.05f), new Vector3(2.3f, H, 0.1f), wall);
            Solid(r, "Wall_Back_R", new Vector3(1.85f, H / 2f, D / 2f + 0.05f), new Vector3(1.5f, H, 0.1f), wall);
            Solid(r, "Wall_Back_Under", new Vector3(0.45f, 0.55f, D / 2f + 0.05f), new Vector3(1.3f, 1.1f, 0.1f), wall);
            Solid(r, "Wall_Back_Over", new Vector3(0.45f, 2.35f, D / 2f + 0.05f), new Vector3(1.3f, 0.7f, 0.1f), wall);
            Prim(PrimitiveType.Cube, r, "Shutter", new Vector3(0.45f, 1.35f, D / 2f + 0.12f), new Vector3(1.25f, 0.9f, 0.04f), planks);   // closed
            Prim(PrimitiveType.Cube, r, "Base_Back", new Vector3(0f, 0.35f, D / 2f - 0.02f), new Vector3(W, 0.7f, 0.05f), stone);
            Solid(r, "Wall_Front", new Vector3(0.6f, H / 2f, -D / 2f - 0.05f), new Vector3(W - 1.2f, H, 0.1f), wall);
            Solid(r, "Wall_Front_Door_Over", new Vector3(-2.0f, 2.35f, -D / 2f - 0.05f), new Vector3(1.2f, 0.7f, 0.1f), wall);
            var door = Prim(PrimitiveType.Cube, r, "Door_Open", new Vector3(-2.35f, 1f, -D / 2f + 0.4f), new Vector3(0.06f, 2f, 0.85f), planks);   // left open
            door.transform.localRotation = Quaternion.Euler(0f, 25f, 0f);
            Solid(r, "Doorway_Block", new Vector3(-2.0f, 1f, -D / 2f - 0.35f), new Vector3(1.2f, 2f, 0.1f), dark);    // the night outside

            // The table in the middle, the letter under the lamp.
            var table = new GameObject("Table").transform; table.SetParent(r, false); table.localPosition = new Vector3(0.3f, 0f, 0.2f);
            table.gameObject.AddComponent<BoxCollider>().center = new Vector3(0f, 0.38f, 0f);
            table.GetComponent<BoxCollider>().size = new Vector3(1.3f, 0.76f, 0.8f);
            Prim(PrimitiveType.Cube, table, "Top", new Vector3(0f, 0.74f, 0f), new Vector3(1.3f, 0.05f, 0.8f), wood);
            foreach (float x in new[] { -0.58f, 0.58f }) foreach (float z in new[] { -0.33f, 0.33f })
                Prim(PrimitiveType.Cube, table, "Leg", new Vector3(x, 0.36f, z), new Vector3(0.06f, 0.72f, 0.06f), dark);
            var letter = Prim(PrimitiveType.Cube, table, "Family_Letter", new Vector3(-0.15f, 0.768f, -0.05f), new Vector3(0.21f, 0.003f, 0.29f), paper);
            letter.transform.localRotation = Quaternion.Euler(0f, 18f, 0f);
            var lc = letter.AddComponent<BoxCollider>(); lc.size = new Vector3(3f, 60f, 2.5f); lc.center = new Vector3(0f, 25f, 0f);   // easy to look at
            letter.AddComponent<KivuVita.Story.FamilyLetter>();
            letter.transform.SetParent(r, true);       // the objective marker finds it by name
            // A fold and a pen.
            Prim(PrimitiveType.Cylinder, table, "Pen", new Vector3(0.05f, 0.772f, 0.06f), new Vector3(0.01f, 0.07f, 0.01f), dark).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            // The oil lamp: glass, flame light.
            Prim(PrimitiveType.Cylinder, table, "Lamp_Base", new Vector3(0.35f, 0.8f, 0.1f), new Vector3(0.1f, 0.05f, 0.1f), metal);
            Prim(PrimitiveType.Sphere, table, "Lamp_Glass", new Vector3(0.35f, 0.9f, 0.1f), new Vector3(0.09f, 0.13f, 0.09f), Town("Window_Dark") ?? metal);
            var flame = new GameObject("Lamp_Light").AddComponent<Light>(); flame.transform.SetParent(table, false); flame.transform.localPosition = new Vector3(0.35f, 1.0f, 0.1f);
            flame.type = LightType.Point; flame.range = 7f; flame.intensity = 2.6f; flame.color = new Color(1f, 0.72f, 0.42f); flame.shadows = LightShadows.Soft;
            flame.gameObject.AddComponent<KivuVita.Story.LampFlicker>();
            // Chairs pushed back; one knocked over.
            for (int i = 0; i < 4; i++)
            {
                var chair = new GameObject("Chair").transform; chair.SetParent(r, false);
                Vector3[] at = { new Vector3(-0.6f, 0f, 0.95f), new Vector3(1.2f, 0f, 0.85f), new Vector3(1.3f, 0f, -0.6f), new Vector3(-0.9f, 0.22f, -0.75f) };
                float[] yaw = { 160f, 210f, 300f, 40f };
                chair.localPosition = at[i]; chair.localRotation = Quaternion.Euler(i == 3 ? 85f : 0f, yaw[i], 0f);
                Prim(PrimitiveType.Cube, chair, "Seat", new Vector3(0f, 0.45f, 0f), new Vector3(0.42f, 0.04f, 0.42f), wood);
                Prim(PrimitiveType.Cube, chair, "Back", new Vector3(0f, 0.72f, -0.19f), new Vector3(0.42f, 0.5f, 0.04f), wood);
                foreach (float x in new[] { -0.18f, 0.18f }) foreach (float z in new[] { -0.18f, 0.18f })
                    Prim(PrimitiveType.Cube, chair, "Leg", new Vector3(x, 0.22f, z), new Vector3(0.04f, 0.44f, 0.04f), dark);
            }
            // The parents' bed, the blanket thrown off; a mattress on the floor for the boys.
            var bed = new GameObject("Bed").transform; bed.SetParent(r, false); bed.localPosition = new Vector3(-W / 2f + 0.6f, 0f, 1.3f);
            Solid(bed, "Frame", new Vector3(0f, 0.24f, 0f), new Vector3(1.05f, 0.48f, 2f), wood);
            Prim(PrimitiveType.Cube, bed, "Mattress", new Vector3(0f, 0.53f, 0f), new Vector3(0.98f, 0.12f, 1.92f), foam);
            Prim(PrimitiveType.Cube, bed, "Sheet", new Vector3(0f, 0.592f, 0f), new Vector3(0.99f, 0.006f, 1.9f), sheet);
            var blanket = Prim(PrimitiveType.Cube, bed, "Blanket", new Vector3(0.35f, 0.5f, -0.2f), new Vector3(0.9f, 0.03f, 1f), cloth);
            blanket.transform.localRotation = Quaternion.Euler(0f, 12f, 68f);
            Prim(PrimitiveType.Cube, r, "Floor_Mattress", new Vector3(1.75f, 0.06f, 1.6f), new Vector3(1.2f, 0.12f, 1.9f), foam);
            Prim(PrimitiveType.Cube, r, "Floor_Wrap", new Vector3(1.7f, 0.13f, 1.4f), new Vector3(1.1f, 0.02f, 1.1f), fab1);
            // Pots, a cooking pot left on the floor, jerrycans, a basket, clothes dropped in the rush.
            Prim(PrimitiveType.Cube, r, "Shelf", new Vector3(W / 2f - 0.25f, 1.3f, -1.2f), new Vector3(0.4f, 0.04f, 1.4f), wood);
            for (int i = 0; i < 4; i++) Prim(PrimitiveType.Cylinder, r, "Pot", new Vector3(W / 2f - 0.25f, 1.42f, -1.7f + i * 0.33f), new Vector3(0.2f, 0.1f, 0.2f), metal);
            Prim(PrimitiveType.Cylinder, r, "Cooking_Pot", new Vector3(1.6f, 0.15f, -1.6f), new Vector3(0.42f, 0.15f, 0.42f), metal);
            for (int i = 0; i < 2; i++) Solid(r, "Jerrycan", new Vector3(W / 2f - 0.3f, 0.23f, 0.2f + i * 0.4f), new Vector3(0.18f, 0.46f, 0.32f), jerryMat);
            Prim(PrimitiveType.Cylinder, r, "Basket", new Vector3(-1.9f, 0.15f, -1.3f), new Vector3(0.5f, 0.15f, 0.5f), planks);
            Material[] clothes = { fab1, fab2, fab3, cloth };
            var rnd = new System.Random(3);
            for (int i = 0; i < 6; i++)
            {
                var c = Prim(PrimitiveType.Cube, r, "Clothes", new Vector3(-1.2f + (float)rnd.NextDouble() * 2.6f, 0.02f, -1.8f + (float)rnd.NextDouble() * 1.4f), new Vector3(0.45f, 0.03f, 0.35f), clothes[i % clothes.Length]);
                c.transform.localRotation = Quaternion.Euler(0f, (float)rnd.NextDouble() * 360f, 0f);
            }
            // The family photo on the wall above the bed, a calendar.
            Prim(PrimitiveType.Cube, r, "Photo", new Vector3(-W / 2f + 0.04f, 1.65f, 1.3f), new Vector3(0.03f, 0.34f, 0.46f), photo);
            Prim(PrimitiveType.Cube, r, "Photo_Picture", new Vector3(-W / 2f + 0.06f, 1.65f, 1.3f), new Vector3(0.01f, 0.27f, 0.38f), Town("Sign_White") ?? paper);
            Prim(PrimitiveType.Cube, r, "Calendar", new Vector3(1.8f, 1.6f, D / 2f - 0.03f), new Vector3(0.36f, 0.5f, 0.01f), paper);
            // Soft moonlight through the cracks, so the corners are not black.
            var fill = new GameObject("Room_Fill").AddComponent<Light>(); fill.transform.SetParent(r, false); fill.transform.localPosition = new Vector3(0f, 2.3f, -0.5f);
            fill.type = LightType.Point; fill.range = 7f; fill.intensity = 0.55f; fill.color = new Color(0.6f, 0.68f, 0.95f); fill.shadows = LightShadows.None;
            var enter = new GameObject("Enter_Spot").transform; enter.SetParent(r, false);
            enter.localPosition = new Vector3(-1.9f, 0.05f, -1.9f); enter.localRotation = Quaternion.Euler(0f, 45f, 0f);   // just inside the door, facing the table
            r.gameObject.SetActive(false);
        }

        private static void BuildGomaRoom()
        {
            var r = new GameObject("Goma_Room").transform;
            r.position = KivuVita.Story.ActOneRoad.RoomOrigin;
            Material floor = Town("Concrete") ?? Mat("Room_Floor", new Color(0.45f, 0.45f, 0.44f), 0.15f);
            Material wall = Town("Planks_Grey") ?? Mat("Room_Wall", new Color(0.55f, 0.55f, 0.52f), 0.05f);
            Material stone = rock ?? wall;
            Material roof = roofRust ?? wall;
            Material wood = Town("Bed_Wood") ?? Town("Wood_Weathered");
            Material dark = Town("Bed_Wood_Dark") ?? wood;
            Material foam = Town("Bed_Mattress") ?? floor, sheet = Town("Bed_Sheet") ?? floor, cloth = Town("Bed_Blanket") ?? floor;
            Material jerry = Mat("Jerrycan_Blue", new Color(0.1f, 0.25f, 0.55f), 0.35f);
            const float W = 4f, D = 5f, H = 2.6f;

            Solid(r, "Floor", new Vector3(0f, -0.05f, 0f), new Vector3(W + 0.4f, 0.1f, D + 0.4f), floor);
            Solid(r, "Ceiling", new Vector3(0f, H + 0.05f, 0f), new Vector3(W + 0.4f, 0.1f, D + 0.4f), roof);
            // Lava-stone base, planks above (how Goma builds). Window in the back wall, door in the front.
            Solid(r, "Wall_L", new Vector3(-W / 2f - 0.05f, H / 2f, 0f), new Vector3(0.1f, H, D), wall);
            Solid(r, "Wall_R", new Vector3(W / 2f + 0.05f, H / 2f, 0f), new Vector3(0.1f, H, D), wall);
            Solid(r, "Base_L", new Vector3(-W / 2f + 0.02f, 0.3f, 0f), new Vector3(0.06f, 0.6f, D), stone);
            Solid(r, "Base_R", new Vector3(W / 2f - 0.02f, 0.3f, 0f), new Vector3(0.06f, 0.6f, D), stone);
            float wx = 0.6f, ww = 1.0f, wy0 = 1.0f, wy1 = 2.0f;           // the window opening
            Solid(r, "Back_Left", new Vector3((-W / 2f + (wx - ww / 2f)) / 2f, H / 2f, D / 2f + 0.05f), new Vector3((wx - ww / 2f) + W / 2f, H, 0.1f), wall);
            Solid(r, "Back_Right", new Vector3((W / 2f + (wx + ww / 2f)) / 2f, H / 2f, D / 2f + 0.05f), new Vector3(W / 2f - (wx + ww / 2f), H, 0.1f), wall);
            Solid(r, "Back_Under", new Vector3(wx, wy0 / 2f, D / 2f + 0.05f), new Vector3(ww, wy0, 0.1f), wall);
            Solid(r, "Back_Over", new Vector3(wx, (wy1 + H) / 2f, D / 2f + 0.05f), new Vector3(ww, H - wy1, 0.1f), wall);
            Solid(r, "Shutter", new Vector3(wx + ww / 2f + 0.25f, (wy0 + wy1) / 2f, D / 2f + 0.25f), new Vector3(0.5f, wy1 - wy0, 0.04f), dark).transform.localRotation = Quaternion.Euler(0f, -60f, 0f);
            Solid(r, "Front", new Vector3(0f, H / 2f, -D / 2f - 0.05f), new Vector3(W, H, 0.1f), wall);
            Prim(PrimitiveType.Cube, r, "Door", new Vector3(1.1f, 1f, -D / 2f + 0.01f), new Vector3(0.85f, 2f, 0.03f), dark);
            // Outside the window: morning, a neighbour's wall and sky (the room stands alone, far from everything).
            Prim(PrimitiveType.Cube, r, "Outside_Wall", new Vector3(0.6f, 1.5f, D / 2f + 4f), new Vector3(6f, 5f, 0.2f), stone);

            // Bed along the left wall, head to the back.
            var bed = new GameObject("Bed_Goma").transform;
            bed.SetParent(r, false); bed.localPosition = new Vector3(-W / 2f + 0.55f, 0f, 1.25f);
            var col = bed.gameObject.AddComponent<BoxCollider>(); col.center = new Vector3(0f, 0.22f, 0f); col.size = new Vector3(0.95f, 0.44f, 2f);
            foreach (float x in new[] { -0.42f, 0.42f }) foreach (float z in new[] { -0.93f, 0.93f })
                Prim(PrimitiveType.Cube, bed, "Leg", new Vector3(x, 0.12f, z), new Vector3(0.07f, 0.24f, 0.07f), dark);
            Prim(PrimitiveType.Cube, bed, "Frame", new Vector3(0f, 0.25f, 0f), new Vector3(0.92f, 0.08f, 1.95f), wood);
            Prim(PrimitiveType.Cube, bed, "Mattress", new Vector3(0f, 0.34f, 0f), new Vector3(0.86f, 0.1f, 1.88f), foam);
            Prim(PrimitiveType.Cube, bed, "Sheet", new Vector3(0f, 0.392f, 0.05f), new Vector3(0.87f, 0.006f, 1.78f), sheet);
            Prim(PrimitiveType.Cube, bed, "Pillow", new Vector3(0f, 0.43f, 0.72f), new Vector3(0.5f, 0.07f, 0.28f), sheet);
            Prim(PrimitiveType.Cube, bed, "Blanket", new Vector3(0.05f, 0.405f, -0.35f), new Vector3(0.88f, 0.02f, 1.0f), cloth);
            // His few things: a stool, a jerrycan, his bag.
            Solid(r, "Stool", new Vector3(1.3f, 0.22f, 1.6f), new Vector3(0.35f, 0.44f, 0.35f), wood);
            Prim(PrimitiveType.Cube, r, "Jerrycan", new Vector3(1.6f, 0.22f, -0.6f), new Vector3(0.18f, 0.44f, 0.32f), jerry);
            Prim(PrimitiveType.Cube, r, "Bag", new Vector3(-0.9f, 0.18f, -0.2f), new Vector3(0.45f, 0.36f, 0.3f), dark).transform.localRotation = Quaternion.Euler(0f, 20f, 0f);

            // Morning light through the window, and soft light in the room.
            var sun = new GameObject("Window_Light").AddComponent<Light>();
            sun.transform.SetParent(r, false);
            sun.transform.localPosition = new Vector3(wx, 2.6f, D / 2f + 1.6f);
            sun.transform.localRotation = Quaternion.LookRotation(new Vector3(-0.35f, -0.55f, -1f));
            sun.type = LightType.Spot; sun.range = 10f; sun.spotAngle = 60f; sun.intensity = 16f; sun.color = new Color(1f, 0.93f, 0.82f); sun.shadows = LightShadows.Soft;
            var fill = new GameObject("Room_Fill").AddComponent<Light>();
            fill.transform.SetParent(r, false); fill.transform.localPosition = new Vector3(0f, 2.2f, 0f);
            fill.type = LightType.Point; fill.range = 7f; fill.intensity = 1.8f; fill.color = new Color(0.95f, 0.95f, 1f); fill.shadows = LightShadows.None;
            r.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ the sets

        private static void SetSake(Transform s)
        {
            Strip(s, "Road", new Vector3(0f, 0.02f, 40f), 9f, 220f, laterite);
            Street(s, 120f, 13f, laterite);
            Trees(s, 60, 18f, 70f, -60f, 160f);
            // The town sign, on the left of the road.
            Transform sign = new GameObject("Sign_Sake").transform;
            sign.SetParent(s, false); sign.localPosition = new Vector3(5.8f, 0f, 14f); sign.localRotation = Quaternion.Euler(0f, -15f, 0f);
            Prim(PrimitiveType.Cylinder, sign, "Post_L", new Vector3(-1.5f, 1.3f, 0f), new Vector3(0.12f, 1.3f, 0.12f), tyre);
            Prim(PrimitiveType.Cylinder, sign, "Post_R", new Vector3(1.5f, 1.3f, 0f), new Vector3(0.12f, 1.3f, 0.12f), tyre);
            Prim(PrimitiveType.Cube, sign, "Board", new Vector3(0f, 2.3f, 0f), new Vector3(3.6f, 1.6f, 0.08f), signWhite);
            Text(sign, "SAKE", new Vector3(-0.15f, 2.6f, -0.05f), 1.0f, new Color(0.08f, 0.08f, 0.1f), FontStyles.Bold);
            Text(sign, "Territoire de Masisi", new Vector3(-0.35f, 1.95f, -0.05f), 0.34f, new Color(0.08f, 0.08f, 0.1f), FontStyles.Normal);
            var f = Prim(PrimitiveType.Quad, sign, "Flag", new Vector3(1.25f, 1.95f, -0.05f), new Vector3(0.7f, 0.47f, 1f), flag);
            f.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            // Puddles.
            for (int i = 0; i < 8; i++) Prim(PrimitiveType.Cylinder, s, "Puddle", new Vector3(Random.Range(-3.5f, 3.5f), 0.025f, Random.Range(0f, 40f)), new Vector3(Random.Range(0.8f, 2.2f), 0.005f, Random.Range(0.6f, 1.6f)), water);
            Hills(s, 700f);
        }

        private static void SetLeave(Transform s)
        {
            Asphalt(s, 260f);
            Street(s, 60f, 14f, ground);
            Trees(s, 80, 16f, 80f, 40f, 260f);
            Pickup(s, new Vector3(-1.6f, 0f, 22f), 4f, army);
            Pickup(s, new Vector3(1.8f, 0f, 70f), -2f, army);
            Hills(s, 900f);
            Marker(s, "Smoke", new Vector3(60f, 0f, 520f));
            Marker(s, "Fire", new Vector3(60f, 0f, 520f));
        }

        private static void SetForest(Transform s)
        {
            Strip(s, "Track", new Vector3(0f, 0.02f, 60f), 5f, 260f, laterite);
            Trees(s, 380, 5f, 45f, -40f, 200f);
            // A real forest: the downloaded tree pack, thick on both sides of the track.
            for (int i = 0; i < 160 && packTrees.Length > 0; i++)
            {
                float side = Random.value < 0.5f ? -1f : 1f;
                var g = (GameObject)PrefabUtility.InstantiatePrefab(packTrees[Random.Range(0, packTrees.Length)], s);
                g.transform.localPosition = new Vector3(side * Random.Range(4f, 40f), 0f, Random.Range(-40f, 200f));
                g.transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                g.transform.localScale = Vector3.one * Random.Range(0.8f, 1.3f);
            }
            Hills(s, 600f);
        }

        private static void SetObstacles(Transform s)
        {
            Asphalt(s, 240f);
            Trees(s, 160, 10f, 60f, -40f, 220f);
            BurntTruck(s, new Vector3(-3.2f, 0f, 18f), 28f);
            Wreck(s, "RustyCar_B", new Vector3(4.6f, 0f, 34f), 160f, -4f);
            Wreck(s, "RustyCar_A", new Vector3(-5.5f, 0f, 70f), 95f, 3f);
            for (int i = 0; i < 40; i++)
            {
                float sc = Random.Range(0.3f, 1.1f);
                Vector3 rp = new Vector3(Random.Range(-4.5f, 2.5f), 0f, Random.Range(15f, 22f));
                GameObject stone = GraphicsUpgrade.Prop("Stone");
                if (stone != null)
                {
                    var g = (GameObject)PrefabUtility.InstantiatePrefab(stone, s);
                    g.transform.localPosition = rp; g.transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                    g.transform.localScale = new Vector3(sc * 1.2f, sc * 0.8f, sc);
                    continue;
                }
                var r = Prim(PrimitiveType.Sphere, s, "Rock", rp + Vector3.up * sc * 0.3f, new Vector3(sc * 1.2f, sc * 0.8f, sc), rock);
                r.transform.localRotation = Random.rotation;
            }
            Hills(s, 700f);
            Marker(s, "Smoke", new Vector3(-150f, 0f, 400f));
            Marker(s, "Fire", new Vector3(-3.2f, 1f, 18f));          // the lorry still smoulders
            Marker(s, "Fire", new Vector3(-150f, 0f, 400f));
        }

        private static void SetRoadGoma(Transform s)
        {
            Asphalt(s, 200f);
            Trees(s, 120, 9f, 50f, -40f, 140f);
            City(s, new Vector3(0f, -40f, 520f), 900f, 500f, 2200);
            Lake(s, new Vector3(700f, -42f, 900f), 2000f);
            // A sports car parked at the edge of town: Goma's money next to people fleeing with bundles.
            GameObject sports = GraphicsUpgrade.SportsCar();
            if (sports != null)
            {
                var car = (GameObject)PrefabUtility.InstantiatePrefab(sports, s);
                PrefabUtility.UnpackPrefabInstance(car, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
                Object.DestroyImmediate(car.GetComponent<KivuVita.Vehicles.CarController>());
                Object.DestroyImmediate(car.GetComponent<Rigidbody>());
                car.transform.localPosition = new Vector3(6f, 0f, 24f);
                car.transform.localRotation = Quaternion.Euler(0f, 205f, 0f);
            }
            // The other Goma cars, parked along both sides of the road into town.
            var goma = GraphicsUpgrade.GomaCars();
            for (int i = 0; i < goma.Count && i < 10; i++)
            {
                var car = (GameObject)PrefabUtility.InstantiatePrefab(goma[i], s);
                PrefabUtility.UnpackPrefabInstance(car, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
                Object.DestroyImmediate(car.GetComponent<KivuVita.Vehicles.CarController>());
                Object.DestroyImmediate(car.GetComponent<Rigidbody>());
                float side = i % 2 == 0 ? -1f : 1f;
                car.transform.localPosition = new Vector3(side * 6.5f, 0f, 34f + i * 7f);
                car.transform.localRotation = Quaternion.Euler(0f, (side < 0 ? 0f : 180f) + Random.Range(-8f, 8f), 0f);
            }
            Hills(s, 1600f);
        }

        private static void SetGoma(Transform s)
        {
            // From a hill: the city spreads to the lake, the volcano behind with its plume.
            Trees(s, 40, 3f, 25f, -30f, 20f);
            City(s, new Vector3(-150f, -80f, 900f), 1900f, 1100f, 4200);
            Lake(s, new Vector3(1400f, -82f, 1300f), 3000f);
            Volcano(s, new Vector3(-700f, -80f, 3600f), 1700f, 1350f);
            Marker(s, "Plume", new Vector3(-700f, 1250f, 3600f));
            Marker(s, "Fire", new Vector3(-700f, 1290f, 3600f));     // the lava lake glows red in the crater
            Hills(s, 3200f);
        }

        private static void SetDusk(Transform s)
        {
            Street(s, 90f, 12f, ground);
            Trees(s, 120, 14f, 90f, -20f, 160f);
            Hills(s, 600f);
            Marker(s, "Smoke", new Vector3(-30f, 0f, 160f));
            Marker(s, "Smoke", new Vector3(45f, 0f, 220f));
            Marker(s, "Fire", new Vector3(-30f, 0f, 160f));
        }

        // ------------------------------------------------------------------ pieces

        private static void Ground(Transform s, float size)
        {
            var g = Prim(PrimitiveType.Plane, s, "Ground", new Vector3(0f, 0f, size * 0.3f), new Vector3(size / 10f, 1f, size / 10f), grass);
            g.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        private static void Valley(Transform s, float y)
        {
            var g = Prim(PrimitiveType.Plane, s, "Valley", new Vector3(0f, y, 1800f), new Vector3(800f, 1f, 600f), grass);
            g.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        private static void Strip(Transform s, string name, Vector3 c, float w, float len, Material m)
        {
            var r = Prim(PrimitiveType.Cube, s, name, c, new Vector3(w, 0.04f, len), m);
            r.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        private static void Asphalt(Transform s, float len)
        {
            Strip(s, "Asphalt", new Vector3(0f, 0.02f, len / 2f - 30f), 8f, len, asphalt);
            Strip(s, "Shoulder_L", new Vector3(-5f, 0.015f, len / 2f - 30f), 2.2f, len, laterite);
            Strip(s, "Shoulder_R", new Vector3(5f, 0.015f, len / 2f - 30f), 2.2f, len, laterite);
            if (!roadPhoto)   // the road photo already has its markings
                for (float z = -30f; z < len - 30f; z += 6f) Prim(PrimitiveType.Cube, s, "Dash", new Vector3(0f, 0.045f, z), new Vector3(0.14f, 0.01f, 2.6f), white);
            // Old tyres thrown along the shoulders.
            for (int i = 0; i < tyreProps.Length * 4 && tyreProps.Length > 0; i++)
            {
                var g = (GameObject)PrefabUtility.InstantiatePrefab(tyreProps[Random.Range(0, tyreProps.Length)], s);
                bool lying = Random.value < 0.6f;
                float side = Random.value < 0.5f ? -1f : 1f;
                g.transform.localPosition = new Vector3(side * Random.Range(4.5f, 7f), lying ? 0f : 0.3f, Random.Range(-10f, Mathf.Min(len - 30f, 120f)));
                g.transform.localRotation = Quaternion.Euler(lying ? 90f : 0f, Random.Range(0f, 360f), 0f);
            }
        }

        /// <summary>Plank houses with rusty roofs both sides of the street, fronts to the road.</summary>
        private static void Street(Transform s, float length, float offset, Material _)
        {
            if (shacks.Length == 0) return;
            for (int side = -1; side <= 1; side += 2)
                for (float z = -20f; z < length; z += Random.Range(7f, 10f))
                {
                    var m = (GameObject)PrefabUtility.InstantiatePrefab(shacks[Random.Range(0, shacks.Length)], s);
                    Quaternion baseRot = m.transform.localRotation;
                    m.transform.localPosition = new Vector3(side * (offset + Random.Range(0f, 2f)), 0f, z);
                    m.transform.localRotation = Quaternion.Euler(0f, side < 0 ? 90f : -90f, 0f) * baseRot;
                    foreach (Collider c in m.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                    foreach (Transform t in m.GetComponentsInChildren<Transform>(true)) if (t.name.StartsWith("COL")) t.gameObject.SetActive(false);
                }
        }

        private static void Trees(Transform s, int count, float minX, float maxX, float z0, float z1)
        {
            if (trees.Length == 0) return;
            for (int i = 0; i < count; i++)
            {
                float side = Random.value < 0.5f ? -1f : 1f;
                var t = (GameObject)PrefabUtility.InstantiatePrefab(trees[Random.Range(0, trees.Length)], s);
                Quaternion baseRot = t.transform.localRotation;
                t.transform.localPosition = new Vector3(side * Random.Range(minX, maxX), 0f, Random.Range(z0, z1));
                t.transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * baseRot;
                t.transform.localScale *= Random.Range(0.8f, 1.35f);
                foreach (Collider c in t.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                foreach (Transform x in t.GetComponentsInChildren<Transform>(true)) if (x.name.StartsWith("COL")) x.gameObject.SetActive(false);
            }
        }

        private static void Hills(Transform s, float dist)
        {
            for (int i = 0; i < 9; i++)
            {
                float a = (i - 4) * 18f * Mathf.Deg2Rad;
                Vector3 p = new Vector3(Mathf.Sin(a) * dist, -dist * 0.05f, Mathf.Cos(a) * dist);
                var h = Prim(PrimitiveType.Sphere, s, "Hill", p, new Vector3(dist * Random.Range(0.5f, 0.9f), dist * Random.Range(0.12f, 0.22f), dist * 0.35f), hills);
                h.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        private static void Lake(Transform s, Vector3 c, float size)
        {
            var l = Prim(PrimitiveType.Plane, s, "Lake_Kivu", c, new Vector3(size / 10f, 1f, size / 10f), water);
            l.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        private static void Marker(Transform s, string name, Vector3 p)
        {
            var m = new GameObject("FX_" + name).transform;
            m.SetParent(s, false); m.localPosition = p;
        }

        /// <summary>An army pickup: cab, open bed, bull bar, wheels.</summary>
        private static void Pickup(Transform s, Vector3 at, float yaw, Material body)
        {
            Transform t = new GameObject("Pickup").transform;
            t.SetParent(s, false); t.localPosition = at; t.localRotation = Quaternion.Euler(0f, yaw, 0f);
            Prim(PrimitiveType.Cube, t, "Chassis", new Vector3(0f, 0.75f, 0f), new Vector3(1.9f, 0.5f, 5.2f), body);
            Prim(PrimitiveType.Cube, t, "Cab", new Vector3(0f, 1.45f, 0.9f), new Vector3(1.8f, 0.95f, 1.9f), body);
            Prim(PrimitiveType.Cube, t, "Windscreen", new Vector3(0f, 1.55f, 1.86f), new Vector3(1.65f, 0.6f, 0.05f), water);
            Prim(PrimitiveType.Cube, t, "Bonnet", new Vector3(0f, 1.05f, 2.25f), new Vector3(1.85f, 0.3f, 1.0f), body);
            Prim(PrimitiveType.Cube, t, "Bed_L", new Vector3(-0.92f, 1.25f, -1.4f), new Vector3(0.06f, 0.5f, 2.3f), body);
            Prim(PrimitiveType.Cube, t, "Bed_R", new Vector3(0.92f, 1.25f, -1.4f), new Vector3(0.06f, 0.5f, 2.3f), body);
            Prim(PrimitiveType.Cube, t, "Bed_Back", new Vector3(0f, 1.25f, -2.55f), new Vector3(1.9f, 0.5f, 0.06f), body);
            Prim(PrimitiveType.Cube, t, "Bumper", new Vector3(0f, 0.7f, 2.75f), new Vector3(1.95f, 0.3f, 0.15f), tyre);
            foreach (float x in new[] { -0.65f, 0.65f })
            {
                Prim(PrimitiveType.Cube, t, "Headlamp", new Vector3(x, 1.0f, 2.76f), new Vector3(0.3f, 0.16f, 0.04f), lamp);
                var l = new GameObject("Headlight").AddComponent<Light>();
                l.transform.SetParent(t, false); l.transform.localPosition = new Vector3(x, 1.0f, 2.9f); l.transform.localRotation = Quaternion.Euler(6f, 0f, 0f);
                l.type = LightType.Spot; l.range = 40f; l.spotAngle = 55f; l.intensity = 6f; l.color = new Color(1f, 0.93f, 0.78f); l.shadows = LightShadows.None;
            }
            foreach (Vector3 w in new[] { new Vector3(-0.95f, 0.42f, 1.7f), new Vector3(0.95f, 0.42f, 1.7f), new Vector3(-0.95f, 0.42f, -1.6f), new Vector3(0.95f, 0.42f, -1.6f) })
            {
                var wh = Prim(PrimitiveType.Cylinder, t, "Wheel", w, new Vector3(0.84f, 0.15f, 0.84f), tyre);
                wh.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }
        }

        /// <summary>A burnt-out lorry left across the road: rust, no tyres on one side, tipped over a little.</summary>
        private static void BurntTruck(Transform s, Vector3 at, float yaw)
        {
            // The real wreck model if it was downloaded (KivuVita > 14), otherwise boxes.
            if (Wreck(s, "RustyCar_A", at, yaw, 6f)) return;
            Transform t = new GameObject("Burnt_Truck").transform;
            t.SetParent(s, false); t.localPosition = at; t.localRotation = Quaternion.Euler(0f, yaw, 6f);
            Prim(PrimitiveType.Cube, t, "Chassis", new Vector3(0f, 0.6f, 0f), new Vector3(2.2f, 0.35f, 7.5f), rust);
            Prim(PrimitiveType.Cube, t, "Cab", new Vector3(0f, 1.55f, 2.7f), new Vector3(2.2f, 1.6f, 1.9f), rust);
            Prim(PrimitiveType.Cube, t, "Grille", new Vector3(0f, 1.1f, 3.7f), new Vector3(2.0f, 0.9f, 0.12f), tyre);
            Prim(PrimitiveType.Cube, t, "Bed_Floor", new Vector3(0f, 1.0f, -1.2f), new Vector3(2.4f, 0.1f, 4.6f), rust);
            Prim(PrimitiveType.Cube, t, "Bed_L", new Vector3(-1.2f, 1.6f, -1.2f), new Vector3(0.08f, 1.2f, 4.6f), rust);
            Prim(PrimitiveType.Cube, t, "Bed_R", new Vector3(1.2f, 1.6f, -1.2f), new Vector3(0.08f, 1.2f, 4.6f), rust);
            Prim(PrimitiveType.Cube, t, "Bed_Front", new Vector3(0f, 1.6f, 1.1f), new Vector3(2.4f, 1.2f, 0.08f), rust);
            foreach (Vector3 w in new[] { new Vector3(1.05f, 0.5f, 2.6f), new Vector3(1.05f, 0.5f, -2.4f), new Vector3(-1.05f, 0.3f, -2.4f) })
            {
                var wh = Prim(PrimitiveType.Cylinder, t, "Rim", w, new Vector3(0.9f, 0.12f, 0.9f), tyre);
                wh.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }
        }

        /// <summary>Puts a downloaded prop prefab in a set. False if it is missing.</summary>
        private static bool Wreck(Transform s, string prop, Vector3 at, float yaw, float roll)
        {
            GameObject p = GraphicsUpgrade.Prop(prop);
            if (p == null) return false;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(p, s);
            go.transform.localPosition = at;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, roll);
            return true;
        }

        /// <summary>Thousands of small houses with coloured roofs, merged into a few meshes (one per roof colour).</summary>
        private static void City(Transform s, Vector3 c, float w, float d, int count)
        {
            Material[] roofs = { roofRust, roofRust, roofGrey, roofGrey, roofBlue, roofRed, wallA, wallB };
            var parts = new List<CombineInstance>[roofs.Length];
            for (int i = 0; i < roofs.Length; i++) parts[i] = new List<CombineInstance>();
            Mesh cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            for (int i = 0; i < count; i++)
            {
                float x = Random.Range(-w / 2f, w / 2f), z = Random.Range(-d / 2f, d / 2f);
                float dist = z + d / 2f;
                Vector3 p = c + new Vector3(x, dist * 0.04f, z);      // the city climbs a little into the distance
                bool big = Random.value < 0.06f;
                Vector3 size = big ? new Vector3(Random.Range(10f, 22f), Random.Range(6f, 14f), Random.Range(10f, 18f)) : new Vector3(Random.Range(5f, 10f), Random.Range(3f, 5f), Random.Range(5f, 9f));
                var m = Matrix4x4.TRS(p + Vector3.up * size.y / 2f, Quaternion.Euler(0f, Random.Range(-15f, 15f), 0f), size);
                parts[Random.Range(0, roofs.Length)].Add(new CombineInstance { mesh = cube, transform = m });
            }
            // Night: lit windows and street lamps, small warm points across the city (they glow with the bloom).
            var lights = new List<CombineInstance>();
            for (int i = 0; i < count / 2; i++)
            {
                float x = Random.Range(-w / 2f, w / 2f), z = Random.Range(-d / 2f, d / 2f);
                Vector3 p = c + new Vector3(x, (z + d / 2f) * 0.04f + Random.Range(1.5f, 5f), z);
                lights.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(p, Quaternion.identity, Vector3.one * Random.Range(0.8f, 1.6f)) });
            }
            string dir = MatDir + "/Meshes";
            if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder(MatDir, "Meshes");
            {
                var lm = new Mesh { indexFormat = IndexFormat.UInt32, name = $"City_{s.name}_Lights" };
                lm.CombineMeshes(lights.ToArray(), true, true);
                string lp = $"{dir}/{lm.name}.asset"; AssetDatabase.DeleteAsset(lp); AssetDatabase.CreateAsset(lm, lp);
                var lg = new GameObject("City_Lights", typeof(MeshFilter), typeof(MeshRenderer));
                lg.transform.SetParent(s, false);
                lg.GetComponent<MeshFilter>().sharedMesh = lm;
                var lr = lg.GetComponent<MeshRenderer>(); lr.sharedMaterial = lamp; lr.shadowCastingMode = ShadowCastingMode.Off;
            }
            for (int i = 0; i < roofs.Length; i++)
            {
                var mesh = new Mesh { indexFormat = IndexFormat.UInt32, name = $"City_{s.name}_{i}" };
                mesh.CombineMeshes(parts[i].ToArray(), true, true);
                string path = $"{dir}/{mesh.name}.asset";
                AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(mesh, path);
                var go = new GameObject("City_" + i, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(s, false);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = roofs[i]; r.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        private static void Volcano(Transform s, Vector3 c, float radius, float height)
        {
            const int seg = 64, rings = 14;
            var verts = new List<Vector3>(); var tris = new List<int>();
            for (int r = 0; r <= rings; r++)
            {
                float t = r / (float)rings;
                float rad = Mathf.Lerp(radius, radius * 0.09f, Mathf.Pow(t, 0.8f));
                float y = height * (1f - Mathf.Pow(1f - t, 1.6f));
                for (int i = 0; i < seg; i++)
                {
                    float a = i / (float)seg * Mathf.PI * 2f;
                    float n = 1f + 0.06f * Mathf.PerlinNoise(i * 0.3f, r * 0.4f) - 0.03f;
                    verts.Add(new Vector3(Mathf.Cos(a) * rad * n, y, Mathf.Sin(a) * rad * n));
                }
            }
            for (int r = 0; r < rings; r++)
                for (int i = 0; i < seg; i++)
                {
                    int a = r * seg + i, b = r * seg + (i + 1) % seg, c2 = a + seg, d = b + seg;
                    tris.AddRange(new[] { a, c2, b, b, c2, d });
                }
            var mesh = new Mesh { name = "Nyiragongo" };
            mesh.SetVertices(verts); mesh.SetTriangles(tris, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            string path = MatDir + "/Meshes/Nyiragongo.asset";
            AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(mesh, path);
            var go = new GameObject("Volcano", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(s, false); go.transform.localPosition = c;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = volcano;
        }

        // ------------------------------------------------------------------ helpers

        private static GameObject Prim(PrimitiveType type, Transform parent, string name, Vector3 pos, Vector3 scale, Material m)
        {
            var g = GameObject.CreatePrimitive(type);
            g.name = name;
            Object.DestroyImmediate(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos; g.transform.localScale = scale;
            if (m != null) g.GetComponent<Renderer>().sharedMaterial = m;
            return g;
        }

        private static void Text(Transform parent, string text, Vector3 pos, float size, Color c, FontStyles style)
        {
            var go = new GameObject("Text_" + text, typeof(TextMeshPro));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var t = go.GetComponent<TextMeshPro>();
            t.text = text; t.fontSize = size * 10f; t.color = c; t.fontStyle = style; t.alignment = TextAlignmentOptions.Center;
            t.rectTransform.sizeDelta = new Vector2(3.2f, 1f);
        }

        private static Material Mat(string name, Color c, float smooth = 0.1f, Material copyFrom = null)
        {
            if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Materials", "Montage");
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = copyFrom != null ? new Material(copyFrom) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Material Town(string n) => AssetDatabase.LoadAssetAtPath<Material>($"Assets/Materials/Town/{n}.mat");

        private static void LoadAssets()
        {
            ground = Town("Ground_Town"); grass = Town("Ground_Grass") ?? ground; laterite = Town("Road_Laterite");
            rock = Town("Stone_Volcanic"); water = Town("Lake_Water"); volcano = Town("Volcano_Rock"); hills = Town("Hills_Green") ?? Town("Hills_Far");
            signWhite = Town("Sign_White"); roofRust = Town("Roof_Rust"); roofGrey = Town("Roof_Grey"); roofBlue = Town("Roof_BluePaint"); roofRed = Town("Roof_RedPaint");
            wallA = Town("Paint_Cream"); wallB = Town("Paint_Ochre");
            asphalt = Mat("Asphalt", new Color(0.22f, 0.22f, 0.23f), 0.15f, laterite);
            // The real road photo texture for the road to Goma (kivuwar download "road-04").
            var roadTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/Road/Road04_Color.jpg");
            if (roadTex != null)
            {
                if (AssetImporter.GetAtPath("Assets/Textures/Road/Road04_Color.jpg") is TextureImporter ri && ri.maxTextureSize != 2048) { ri.maxTextureSize = 2048; ri.SaveAndReimport(); }
                asphalt.SetTexture("_BaseMap", roadTex); asphalt.SetColor("_BaseColor", Color.white); asphalt.SetTextureScale("_BaseMap", new Vector2(1f, 30f));
                asphalt.SetTexture("_BumpMap", null); asphalt.DisableKeyword("_NORMALMAP");
            }
            roadPhoto = roadTex != null;
            packTrees = GraphicsUpgrade.PropPack("Trees").ToArray();
            tyreProps = GraphicsUpgrade.PropPack("Tyres").ToArray();
            white = Mat("Road_Paint", new Color(0.92f, 0.92f, 0.88f), 0.2f);
            army = Mat("Army_Green", new Color(0.25f, 0.29f, 0.18f), 0.25f);
            rust = Mat("Burnt_Rust", new Color(0.32f, 0.17f, 0.09f), 0.05f, Town("Roof_Rust"));
            tyre = Mat("Tyre_Black", new Color(0.05f, 0.05f, 0.05f), 0.2f);
            flag = FlagMaterial();
            lamp = Mat("Night_Lamp", new Color(1f, 0.78f, 0.42f), 0.1f);
            lamp.EnableKeyword("_EMISSION");
            lamp.SetColor("_EmissionColor", new Color(1f, 0.72f, 0.36f) * 6f);
            lamp.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            trees = LoadModels("Assets/Models/Vegetation", n => !n.StartsWith("Banana"));
            shacks = LoadModels("Assets/Models/Buildings", n => n.StartsWith("Shack_"));
        }

        private static GameObject[] LoadModels(string folder, System.Func<string, bool> ok) =>
            AssetDatabase.FindAssets("t:Model", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => ok(Path.GetFileNameWithoutExtension(p))).Select(p => AssetDatabase.LoadAssetAtPath<GameObject>(p)).Where(g => g != null).ToArray();

        /// <summary>The DRC flag: sky blue, a red diagonal band edged in yellow, a yellow star.</summary>
        private static Material FlagMaterial()
        {
            const int W = 96, H = 64;
            string png = MatDir + "/Flag_DRC.png";
            if (!File.Exists(png))
            {
                var tex = new Texture2D(W, H);
                Color blue = new Color(0f, 0.5f, 1f), red = new Color(0.81f, 0.06f, 0.15f), yellow = new Color(0.97f, 0.84f, 0.09f);
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        float d = (x / (float)W) * H - (H - y) * (W / (float)W) * 1f;   // distance from the diagonal (bottom-left to top-right)
                        float dist = Mathf.Abs((x / (float)W) - (y / (float)H)) * H;
                        Color c = dist < 7f ? red : dist < 10f ? yellow : blue;
                        // Star in the top left.
                        float sx = x - 16f, sy = y - (H - 16f);
                        float ang = Mathf.Atan2(sy, sx), r = Mathf.Sqrt(sx * sx + sy * sy);
                        float star = 9f * (0.55f + 0.45f * Mathf.Cos(5f * ang));
                        if (r < star && dist >= 10f) c = yellow;
                        tex.SetPixel(x, y, c);
                    }
                if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Materials", "Montage");
                File.WriteAllBytes(png, tex.EncodeToPNG());
                AssetDatabase.ImportAsset(png);
            }
            var m = Mat("Flag_DRC", Color.white, 0.1f);
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(png));
            return m;
        }
    }
}

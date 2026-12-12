using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using KivuVita.Environment;
using KivuVita.World;

namespace KivuVita.EditorTools
{
    /// <summary>
    /// Menu: KivuVita > 6. Rebuild Sake Town.
    /// Replaces the old greybox street with a denser Sake modelled on the reference photos: red laterite road
    /// with puddles and ditches, painted plaster houses with rusty hip roofs and verandas, shops with painted
    /// signs and metal doors, two-storey buildings with balconies, volcanic-stone houses and walls, kiosks,
    /// a market street, a church, banana groves and tall trees, power lines and street lamps, a river with
    /// a bridge at the south end, green hills all around and a volcano on the northern horizon.
    /// Lwano's house, the player, camera, HUD and items are kept. Everything is simple geometry (cheap on
    /// integrated graphics) and static, so Unity batches it.
    /// </summary>
    public static class SakeTownBuilder
    {
        private const string MatFolder = "Assets/Materials/Town";
        private const string MeshFolder = "Assets/Models/Generated";
        private const string GreyFolder = "Assets/Materials/Greybox";
        private const string TexFolder = "Assets/Textures/Generated";

        private const float RoadHalf = 3f;
        private const float FrontLine = 4.6f;      // distance from road centre to house fronts
        private const float StreetStart = -58f, StreetEnd = 56f;
        private const float ShoreZ = -62f;   // north bank of the river

        private static readonly string[] OldRoots = { "Environment", "Neighbourhood", "Street_Details", "Sake_Town" };

        // ------------------------------------------------------------------ entry points

        [MenuItem("KivuVita/6. Rebuild Sake Town", priority = 6)]
        public static void RebuildFromMenu()
        {
            if (GameObject.Find("Player_Lwano") == null)
            {
                EditorUtility.DisplayDialog("Sake town", "Open the Sake test scene first (KivuVita > 2 builds it).", "OK");
                return;
            }
            Build();
            if (!DayNightSetup.AddToOpenScene(out string problem)) Debug.LogWarning(problem);
            SetUpMap(GameObject.Find("Player_Lwano"));
            SoundSetup.SetUpOpenScene();   // lamps and doors were rebuilt: wire their sounds again
            WeatherSetup.AddToOpenScene();
            Debug.Log("[KivuVita] " + NpcSetup.AddToOpenScene());
            Debug.Log("[KivuVita] " + StorySetup.SetUpOpenScene());
            Debug.Log("[KivuVita] " + WeaponSetup.SetUpOpenScene());
            Debug.Log("[KivuVita] " + CombatSetup.SetUpOpenScene());
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            EditorUtility.DisplayDialog("Sake town", "Sake has been rebuilt. Lwano now starts deep in the settlement: find the main road.\nM = map.\n\n" +
                "Tip: F3 jumps the time forward if you want to see it in daylight.", "OK");
        }

        /// <summary>Builds the town around the existing Lwano house. Called by the scene builder too.</summary>
        public static void Build()
        {
            foreach (string n in OldRoots)
            {
                GameObject old = GameObject.Find(n);
                if (old != null) Object.DestroyImmediate(old);
            }
            EnsureFolder(MatFolder);
            EnsureFolder(MeshFolder);

            Random.State saved = Random.state;
            Random.InitState(1957);
            try
            {
                var m = new Mats();
                muralMats = MuralMaterials();
                shackModels = LoadShackModels();
                LoadTreeModels();
                Occupied.Clear();
                MoveLwanoHome();
                Occupy(LwanoHome, 9.5f);                                     // Lwano's compound
                Occupy(new Vector3(-22f, 0f, 23f), 11f);                     // market street
                Occupy(new Vector3(-36f, 0f, 23f), 8f);
                Occupy(new Vector3(0f, 0f, StreetEnd + 15f), 12f);          // church
                Occupy(FamilyHome + new Vector3(2f, 0f, 0f), 8f);             // family yard and house
                Occupy(JeanbeckHome + new Vector3(1.5f, 0f, 0f), 4.5f);       // Jeanbeck

                ReserveHidingPlaces();
                Transform town = new GameObject("Sake_Town").transform;
                BuildRoad(town, m);
                BuildFamilyHomes(town, m);
                BuildStreetHouses(town, m);
                BuildSettlement(town, m);
                BuildMarketStreet(town, m);
                BuildChurch(town, m);
                BuildGomaSign(town, m);
                BuildGomaRoad(town);
                BuildPowerLines(town, m);
                BuildVegetation(town, m);
                BuildHidingPlaces(town, m);
                BuildRiver(town, m);
                BuildTerrain(town);
                BuildGroundRocks(town, m);
                BuildTallGrass(town, m);
                BuildHorizon(town, m);
                BuildForestBackdrop(town);
                BuildBoundaries(town);
                RestyleLwanoHouse(m);
                TuneCameraAndFog();
            }
            finally
            {
                Random.state = saved;
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[KivuVita] Sake town rebuilt.");
        }

        // ------------------------------------------------------------------ materials

        private class Mats
        {
            public readonly Material[] Paint;
            public readonly Material[] Roofs;
            public readonly Material[] Signs;
            public readonly Material[] Fabric;
            public readonly Material[] Planks;
            public readonly Material[] Produce;
            public Material ContactShadow, Interior, Maize, GrassTall, GrassDry, Band, Rock, Wood, Road, Ditch, Puddle, Ground, Concrete, Metal, MetalBlue, Water, Sand,
                Hills, HillsFar, Volcano, Glass, Trunk, Leaves, LeavesDark, Banana, Pole, Wire, LampOn, LampOff, White, Grass;

            public Mats()
            {
                Texture2D plaster = Tex("Plaster"), metal = Tex("Metal_Corrugated"), rock = Tex("Rock_Volcanic"),
                    dirt = Tex("Dirt_Red"), soil = Tex("Ground_Soil"), wood = Tex("Wood_Planks"), concrete = Tex("Concrete_Floor");

                Paint = new[]
                {
                    M("Paint_Blue", new Color(0.32f, 0.5f, 0.7f), 0.08f, plaster, 1.5f),
                    M("Paint_Green", new Color(0.42f, 0.6f, 0.4f), 0.08f, plaster, 1.5f),
                    M("Paint_Ochre", new Color(0.83f, 0.63f, 0.33f), 0.08f, plaster, 1.5f),
                    M("Paint_Cream", new Color(0.9f, 0.84f, 0.7f), 0.08f, plaster, 1.5f),
                    M("Paint_Rose", new Color(0.78f, 0.52f, 0.47f), 0.08f, plaster, 1.5f),
                    M("Paint_White", new Color(0.9f, 0.9f, 0.86f), 0.08f, plaster, 1.5f),
                    M("Paint_Teal", new Color(0.28f, 0.58f, 0.58f), 0.08f, plaster, 1.5f),
                    M("Paint_Yellow", new Color(0.9f, 0.78f, 0.35f), 0.08f, plaster, 1.5f),
                };
                Roofs = new[]
                {
                    M("Roof_Rust", new Color(0.72f, 0.45f, 0.32f), 0.22f, metal, 2f, 0.18f),
                    M("Roof_Grey", new Color(0.75f, 0.76f, 0.78f), 0.32f, metal, 2f, 0.24f),
                    M("Roof_RedPaint", new Color(0.6f, 0.22f, 0.18f), 0.12f, metal, 2f, 0.16f),
                    M("Roof_BluePaint", new Color(0.3f, 0.4f, 0.58f), 0.12f, metal, 2f, 0.16f),
                    M("Roof_GreenPaint", new Color(0.25f, 0.42f, 0.3f), 0.12f, metal, 2f, 0.16f),
                };
                Signs = new[]
                {
                    M("Sign_Red", new Color(0.75f, 0.15f, 0.12f), 0.2f),
                    M("Sign_Yellow", new Color(0.95f, 0.8f, 0.15f), 0.2f),
                    M("Sign_Blue", new Color(0.12f, 0.3f, 0.65f), 0.2f),
                    M("Sign_White", new Color(0.92f, 0.92f, 0.9f), 0.2f),
                    M("Sign_Green", new Color(0.15f, 0.5f, 0.25f), 0.2f),
                };
                Fabric = new[]
                {
                    M("Fabric_Red", new Color(0.8f, 0.18f, 0.15f), 0.1f),
                    M("Fabric_Blue", new Color(0.15f, 0.35f, 0.75f), 0.1f),
                    M("Fabric_Yellow", new Color(0.95f, 0.75f, 0.15f), 0.1f),
                    M("Fabric_Green", new Color(0.2f, 0.55f, 0.3f), 0.1f),
                    M("Fabric_Orange", new Color(0.95f, 0.45f, 0.12f), 0.1f),
                };
                Planks = new[]
                {
                    M("Planks_Dark", new Color(0.62f, 0.5f, 0.42f), 0.08f, wood, 1f),
                    M("Planks_Grey", new Color(0.85f, 0.8f, 0.76f), 0.08f, wood, 1f),
                    M("Planks_Red", new Color(0.8f, 0.55f, 0.42f), 0.08f, wood, 1f),
                    M("Planks_Old", new Color(0.55f, 0.52f, 0.5f), 0.06f, wood, 1f),
                };
                ContactShadow = ContactShadowMaterial();
                Interior = M("Paint_Interior", new Color(0.86f, 0.82f, 0.72f), 0.08f, plaster, 1.5f);
                Maize = M("Maize_Leaves", new Color(0.45f, 0.6f, 0.22f), 0.15f);
                GrassTall = M("Grass_Tall", new Color(0.32f, 0.5f, 0.18f), 0.15f);
                GrassDry = M("Grass_Tall_Dry", new Color(0.55f, 0.52f, 0.28f), 0.12f);
                Produce = new[]
                {
                    M("Produce_Tomato", new Color(0.75f, 0.14f, 0.1f), 0.45f),
                    M("Produce_Greens", new Color(0.22f, 0.5f, 0.18f), 0.2f),
                    M("Produce_Cassava", new Color(0.55f, 0.4f, 0.28f), 0.1f),
                    M("Produce_Onion", new Color(0.7f, 0.5f, 0.55f), 0.4f),
                    M("Produce_Banana", new Color(0.88f, 0.78f, 0.2f), 0.3f),
                    M("Produce_Beans", new Color(0.45f, 0.18f, 0.12f), 0.3f),
                    M("Produce_Avocado", new Color(0.18f, 0.3f, 0.12f), 0.35f),
                };
                Band = M("Paint_DirtBand", new Color(0.38f, 0.27f, 0.21f), 0.05f, plaster, 1.5f);
                Rock = M("Stone_Volcanic", Color.white, 0.12f, rock, 1f);
                Wood = M("Wood_Weathered", new Color(0.85f, 0.8f, 0.75f), 0.12f, wood, 1f);
                Road = M("Road_Laterite", new Color(0.72f, 0.66f, 0.62f), 0.1f, dirt, 10f);   // dusty grey-brown, as in Sake
                Ditch = M("Road_Ditch", new Color(0.12f, 0.09f, 0.08f), 0.4f);
                Puddle = M("Road_Puddle", new Color(0.06f, 0.05f, 0.05f), 0.94f);
                Ground = M("Ground_Town", new Color(0.9f, 0.85f, 0.8f), 0.05f, soil, 40f);
                Grass = M("Ground_Grass", new Color(0.55f, 0.75f, 0.45f), 0.05f, soil, 20f);
                Concrete = M("Concrete_Town", Color.white, 0.15f, concrete, 2f);
                Metal = M("Metal_Door", new Color(0.55f, 0.56f, 0.58f), 0.3f, metal, 1f, 0.24f);
                MetalBlue = M("Metal_Door_Blue", new Color(0.25f, 0.4f, 0.65f), 0.18f, metal, 1f, 0.2f);
                Water = M("Lake_Water", new Color(0.04f, 0.1f, 0.12f), 0.96f);
                Sand = M("Shore_Sand", new Color(0.28f, 0.24f, 0.2f), 0.2f, soil, 15f);
                Hills = M("Hills_Green", new Color(0.36f, 0.6f, 0.3f), 0.05f, soil, 30f);
                HillsFar = M("Hills_Far", new Color(0.22f, 0.3f, 0.26f), 0.02f);
                Volcano = M("Volcano_Rock", new Color(0.55f, 0.5f, 0.48f), 0.05f, rock, 8f);
                Glass = M("Window_Dark", new Color(0.05f, 0.07f, 0.09f), 0.85f);
                Trunk = M("Tree_Bark", new Color(0.35f, 0.27f, 0.2f), 0.05f, wood, 1f);
                Leaves = M("Tree_Canopy", new Color(0.18f, 0.34f, 0.14f), 0.1f);
                LeavesDark = M("Tree_Canopy_Dark", new Color(0.12f, 0.24f, 0.11f), 0.1f);
                Banana = M("Banana_Town", new Color(0.24f, 0.45f, 0.15f), 0.18f);
                White = M("Paint_Trim", new Color(0.92f, 0.92f, 0.9f), 0.15f);
                Pole = Grey("Pole_Wood") ?? M("Pole_Town", new Color(0.24f, 0.18f, 0.13f), 0.1f);
                Wire = Grey("Wire_Black") ?? M("Wire_Town", new Color(0.03f, 0.03f, 0.03f), 0.3f);
                LampOn = Grey("Lamp_Sodium_On");
                LampOff = Grey("Lamp_Sodium_Off");
            }

            public Material Pick(Material[] set) => set[Random.Range(0, set.Length)];
        }

        private static Texture2D Tex(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexFolder}/{name}.png");
        private static Material Grey(string name) => AssetDatabase.LoadAssetAtPath<Material>($"{GreyFolder}/{name}.mat");

        // Real photo textures from ambientCG (KivuVita > 7 unpacks them into Assets/Textures/AmbientCG/<id>/).
        // Each material lists the ambientCG names it can use, best first; without them it keeps the generated texture.
        private static readonly Dictionary<string, string[]> RealTextures = new Dictionary<string, string[]>
        {
            { "Paint_", new[] { "PaintedPlaster", "Plaster" } },
            { "Paint_DirtBand", new[] { "Plaster" } },
            { "Roof_", new[] { "CorrugatedSteel", "Metal" } },
            { "Metal_Door", new[] { "CorrugatedSteel", "Metal" } },
            { "Road_Laterite", new[] { "Ground", "Dirt", "Gravel" } },
            { "Ground_Town", new[] { "Ground", "Dirt" } },
            { "Ground_Grass", new[] { "Grass" } },
            { "Hills_Green", new[] { "Grass" } },
            { "Stone_Volcanic", new[] { "Lava", "Basalt", "Rock0", "Rock", "Rocks" } },
            { "Shore_Sand", new[] { "Rocks", "Gravel", "Ground" } },
            { "Planks_", new[] { "Planks", "WoodSiding", "Wood" } },
            { "Wood_Weathered", new[] { "Planks", "Wood" } },
            { "Concrete_Town", new[] { "Concrete" } },
        };

        private const string RealTextureRoot = "Assets/Textures/AmbientCG";

        /// <summary>Finds an imported ambientCG texture set (colour + normal) for a material name.</summary>
        private static bool FindReal(string materialName, out Texture2D color, out Texture2D normal)
        {
            color = null; normal = null;
            if (!AssetDatabase.IsValidFolder(RealTextureRoot)) return false;
            string[] wanted = null;
            foreach (var pair in RealTextures)
                if (materialName == pair.Key || (pair.Key.EndsWith("_") && materialName.StartsWith(pair.Key))) { wanted = pair.Value; if (materialName == pair.Key) break; }
            if (wanted == null) return false;
            string[] folders = AssetDatabase.GetSubFolders(RealTextureRoot);
            foreach (string prefix in wanted)
                foreach (string folder in folders)
                {
                    string id = System.IO.Path.GetFileName(folder);
                    if (!id.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase)) continue;
                    if (prefix == "Rock0" || prefix == "Rock") { if (id.StartsWith("Rocks", System.StringComparison.OrdinalIgnoreCase) && prefix != "Rocks") continue; }
                    color = AssetDatabase.LoadAssetAtPath<Texture2D>($"{folder}/{id}_Color.jpg");
                    normal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{folder}/{id}_NormalGL.jpg");
                    if (normal != null)
                    {
                        var imp = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(normal)) as TextureImporter;
                        if (imp != null && imp.textureType != TextureImporterType.NormalMap)
                        {
                            imp.textureType = TextureImporterType.NormalMap;
                            imp.SaveAndReimport();
                        }
                    }
                    if (color != null) return true;
                }
            return false;
        }

        private static Material M(string name, Color color, float smoothness, Texture2D tex = null, float tiling = 1f, float metallic = 0f)
        {
            string path = $"{MatFolder}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            Texture2D normal = null;
            if (FindReal(name, out Texture2D real, out Texture2D realNormal))
            {
                // Photo textures already carry their own colour: keep paint tints, lighten the rest.
                bool painted = name.StartsWith("Paint_") || name.StartsWith("Roof_") || name.StartsWith("Planks_") || name.StartsWith("Metal_");
                if (!painted) color = Color.Lerp(color, Color.white, 0.75f);
                tex = real;
                normal = realNormal;
                tiling = Mathf.Max(0.5f, tiling * 0.5f);   // photo textures cover about 2 m per tile
            }
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);
            mat.SetTexture("_BaseMap", tex);
            mat.SetTextureScale("_BaseMap", new Vector2(tiling, tiling));
            mat.SetTexture("_BumpMap", normal);
            if (normal != null) { mat.EnableKeyword("_NORMALMAP"); mat.SetFloat("_BumpScale", 1f); }
            else mat.DisableKeyword("_NORMALMAP");
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ------------------------------------------------------------------ land and road

        private static void BuildRoad(Transform town, Mats m)
        {
            Transform road = Group("Road", town);
            // Puddles: dark, glossy patches that catch the lamp light at night.
            for (int i = 0; i < 26; i++)
            {
                float z = Random.Range(ShoreZ + 4f, StreetEnd);
                float x = Random.Range(-RoadHalf + 0.6f, RoadHalf - 0.6f);
                var p = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                p.name = "Puddle";
                p.transform.SetParent(road, false);
                p.transform.localPosition = new Vector3(x, 0.024f, z);
                p.transform.localScale = new Vector3(Random.Range(0.6f, 2.2f), 0.002f, Random.Range(0.5f, 1.6f));
                p.transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 180f), 0f);
                p.GetComponent<Renderer>().sharedMaterial = m.Puddle;
                Object.DestroyImmediate(p.GetComponent<Collider>());
                p.isStatic = true;
            }
        }

        // ------------------------------------------------------------------ houses along the street

        private static void BuildStreetHouses(Transform town, Mats m)
        {
            Transform street = Group("Street_Houses", town);
            foreach (float side in new[] { -1f, 1f })
            {
                float yaw = side < 0f ? -90f : 90f;     // fronts face the road
                float z = StreetStart;
                int index = 0;
                while (z < StreetEnd)
                {
                    // Keep space for Lwano's compound (east) and the market street (west).
                    if (side > 0f && z > -25f && z < -19f) { z = -19f; continue; }   // footpath to Lwano's home
                    if (side < 0f && z > 18f && z < 28.5f) { z = 28.5f; continue; }

                    float roll = Random.value;
                    float w = roll < 0.1f ? 2.6f : roll < 0.25f ? Random.Range(6f, 8f) : roll < 0.35f ? Random.Range(5f, 6.5f)
                        : roll < 0.43f ? Random.Range(6f, 7.5f) : 4.6f;
                    if (z + w > StreetEnd) break;
                    if (side > 0f && z < -25f && z + w > -25f) { z = -19f; continue; }
                    if (side < 0f && z < 18f && z + w > 18f) { z = 28.5f; continue; }

                    Vector3 front = new Vector3(side * (FrontLine + Random.Range(0f, 0.8f)), 0f, z + w / 2f);
                    string name = $"{(side < 0 ? "W" : "E")}_{index:00}";
                    if (roll < 0.1f) Kiosk(name, street, front, yaw, m);
                    else if (roll < 0.25f) Shop(name, street, front, yaw, w, m);
                    else if (roll < 0.35f) StoneHouse(name, street, front, yaw, w, m);
                    else if (roll < 0.43f) VerandaHouse(name, street, front, yaw, w, m);
                    else WoodShack(name, street, front, yaw + Random.Range(-4f, 4f), m);

                    Occupy(front + new Vector3(side * 3f, 0f, 0f), w * 0.55f + 0.5f);
                    float gap = Random.Range(0.6f, 2.6f);
                    if (gap > 1.6f && Random.value < 0.5f)
                        StoneWall(street, new Vector3(side * (FrontLine + 0.4f), 0f, z + w + gap / 2f), gap, side, m);
                    else if (gap > 1.4f && Random.value < 0.5f)
                        BananaPlant(street, new Vector3(side * (FrontLine + 2.5f), 0f, z + w + gap / 2f), m);
                    z += w + gap;
                    index++;
                }
            }
        }

        /// <summary>Local frame: origin at the middle of the front edge, local -Z faces the road, the house extends into +Z.</summary>
        private static Transform Lot(string name, Transform parent, Vector3 front, float yaw)
        {
            Transform t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = front;
            t.localRotation = Quaternion.Euler(0f, yaw, 0f);
            t.gameObject.isStatic = true;
            return t;
        }

        /// <summary>The typical Sake house: weathered plank walls on a stone base, a framed door and window,
        /// a corrugated gable roof (often weighed down with stones), tarp patches, a lean-to, things by the door.</summary>
        private static Transform WoodShack(string name, Transform parent, Vector3 front, float yaw, Mats m)
        {
            Transform t = Lot("Shack_" + name, parent, front, yaw);
            if (PlaceShackModel(t, m, out float mw, out float md))
            {
                GroundShadow(t, new Vector3(0f, 0f, md / 2f), mw, md, m);
                if (Random.value < 0.5f)
                    Box("Jerrycan", t, new Vector3(Random.Range(-mw / 3f, mw / 3f), 0.2f, -0.45f), new Vector3(0.3f, 0.4f, 0.18f), m.Pick(m.Fabric), false);
                if (Random.value < 0.3f)
                    Cylinder("Basin", t, new Vector3(Random.Range(-mw / 3f, mw / 3f), 0.08f, -0.6f), new Vector3(0.5f, 0.08f, 0.5f), m.Fabric[Random.Range(0, 3)]);
                return t;
            }
            float w = Random.Range(3.6f, 5.2f), d = Random.Range(3.2f, 4.6f), h = Random.Range(2.2f, 2.6f);
            Material planks = m.Pick(m.Planks);
            Material trim = m.Pick(m.Planks);
            WBox("Walls", t, new Vector3(0f, h / 2f, d / 2f), new Vector3(w, h, d), planks);
            WBox("Sill", t, new Vector3(0f, 0.12f, d / 2f), new Vector3(w + 0.08f, 0.24f, d + 0.08f), m.Rock, false);
            GroundShadow(t, new Vector3(0f, 0f, d / 2f), w, d, m);
            // Corner posts and a top plate along the eaves.
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { 0f, 1f })
                    Box("Post", t, new Vector3(sx * (w / 2f + 0.02f), h / 2f, sz * d - 0.02f + sz * 0.04f), new Vector3(0.1f, h, 0.1f), m.Trunk, false);
            Box("Top_Plate", t, new Vector3(0f, h - 0.06f, -0.04f), new Vector3(w + 0.1f, 0.12f, 0.06f), trim, false);

            // Door with frame, a step stone.
            float dx = Random.Range(-w / 4f, w / 4f);
            Box("Door", t, new Vector3(dx, 0.97f, -0.03f), new Vector3(0.8f, 1.85f, 0.05f), trim, false);
            Box("Door_Frame_L", t, new Vector3(dx - 0.45f, 0.97f, -0.05f), new Vector3(0.08f, 1.95f, 0.05f), m.Trunk, false);
            Box("Door_Frame_R", t, new Vector3(dx + 0.45f, 0.97f, -0.05f), new Vector3(0.08f, 1.95f, 0.05f), m.Trunk, false);
            Box("Door_Lintel", t, new Vector3(dx, 1.97f, -0.05f), new Vector3(0.98f, 0.08f, 0.05f), m.Trunk, false);
            Sphere("Step_Stone", t, new Vector3(dx, 0.05f, -0.45f), new Vector3(0.7f, 0.16f, 0.45f), m.Rock);

            // Window: dark opening, frame, a shutter left half open.
            if (Random.value < 0.75f)
            {
                float wx = dx > 0f ? -w / 4f - 0.2f : w / 4f + 0.2f;
                Box("Window", t, new Vector3(wx, 1.45f, -0.03f), new Vector3(0.6f, 0.5f, 0.04f), m.Glass, false);
                Box("Window_Frame", t, new Vector3(wx, 1.45f, -0.05f), new Vector3(0.7f, 0.6f, 0.02f), m.Trunk, false);
                GameObject shutter = Box("Shutter", t, new Vector3(wx + 0.3f, 1.45f, -0.28f), new Vector3(0.04f, 0.55f, 0.5f), trim, false);
                shutter.transform.localRotation = Quaternion.Euler(0f, Random.Range(-35f, 10f), 0f);
            }
            // Patches: a piece of tin, or a tarp nailed over a gap.
            if (Random.value < 0.35f)
                Box("Tin_Patch", t, new Vector3(Random.Range(-w / 3f, w / 3f), Random.Range(0.6f, 1.6f), -0.04f), new Vector3(0.7f, 0.5f, 0.02f), m.Metal, false);
            if (Random.value < 0.35f)
            {
                float side = Random.value < 0.5f ? -1f : 1f;
                Box("Tarp_Patch", t, new Vector3(side * (w / 2f + 0.03f), Random.Range(0.8f, 1.5f), Random.Range(0.8f, d - 0.8f)), new Vector3(0.02f, Random.Range(0.8f, 1.4f), Random.Range(1f, 1.8f)), Random.value < 0.7f ? m.Fabric[1] : m.Fabric[4], false);
            }

            // Roof: corrugated sheets, fascia boards, and stones holding the sheets down.
            Material roof = Random.value < 0.6f ? m.Roofs[1] : Random.value < 0.6f ? m.Roofs[0] : m.Pick(m.Roofs);
            float rh = Random.Range(0.7f, 1.1f), rw = w + 0.5f, rd = d + 0.6f;
            GableRoof(t, new Vector3(0f, h, d / 2f), rw, rd, rh, roof);
            foreach (float sz in new[] { -1f, 1f })
                Box("Fascia", t, new Vector3(0f, h - 0.04f, d / 2f + sz * rd / 2f), new Vector3(rw, 0.1f, 0.03f), trim, false);
            if (Random.value < 0.55f)
            {
                int stones = Random.Range(2, 6);
                for (int i = 0; i < stones; i++)
                {
                    float sz = Random.Range(-0.85f, 0.85f) * rd / 2f;
                    float y = h + rh * (1f - Mathf.Abs(sz) / (rd / 2f)) + 0.08f;
                    Sphere("Roof_Stone", t, new Vector3(Random.Range(-rw / 2.3f, rw / 2.3f), y, d / 2f + sz), new Vector3(0.3f, 0.18f, 0.26f), m.Rock);
                }
            }

            // A lean-to cooking shelter on one side.
            if (Random.value < 0.3f)
            {
                float side = Random.value < 0.5f ? -1f : 1f;
                float lx = side * (w / 2f + 0.9f);
                GameObject sheet = Box("LeanTo_Roof", t, new Vector3(lx, h - 0.35f, d / 2f), new Vector3(1.9f, 0.04f, d * 0.8f), m.Roofs[Random.Range(0, 2)], false);
                sheet.transform.localRotation = Quaternion.Euler(0f, 0f, side * -12f);
                Box("LeanTo_Post", t, new Vector3(lx + side * 0.8f, (h - 0.6f) / 2f, d / 2f - d * 0.35f), new Vector3(0.08f, h - 0.6f, 0.08f), m.Trunk, false);
                Box("LeanTo_Post", t, new Vector3(lx + side * 0.8f, (h - 0.6f) / 2f, d / 2f + d * 0.35f), new Vector3(0.08f, h - 0.6f, 0.08f), m.Trunk, false);
                Cylinder("Cooking_Pot", t, new Vector3(lx, 0.15f, d / 2f), new Vector3(0.35f, 0.15f, 0.35f), m.Metal);
            }
            // Things by the door: a jerrycan, a basin, a firewood pile.
            if (Random.value < 0.5f)
                Box("Jerrycan", t, new Vector3(dx + 0.8f, 0.2f, -0.3f), new Vector3(0.3f, 0.4f, 0.18f), m.Pick(m.Fabric), false);
            if (Random.value < 0.3f)
                Cylinder("Basin", t, new Vector3(dx - 0.9f, 0.08f, -0.4f), new Vector3(0.5f, 0.08f, 0.5f), m.Fabric[Random.Range(0, 3)]);
            if (Random.value < 0.3f)
                for (int i = 0; i < 5; i++)
                {
                    GameObject log = Cylinder("Firewood", t, new Vector3(-w / 2f + 0.5f, 0.08f + (i / 3) * 0.12f, d + 0.25f + (i % 3) * 0.13f), new Vector3(0.1f, 0.5f, 0.1f), m.Trunk);
                    log.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                    Object.DestroyImmediate(log.GetComponent<Collider>());
                }
            return t;
        }

        // Typical hand-painted French signs on Congolese shops.
        private static readonly string[] ShopNames =
        {
            "ALIMENTATION", "PHARMACIE", "BOUTIQUE", "SALON DE COIFFURE", "DÉPÔT", "QUINCAILLERIE",
            "MAMAN ESPOIR", "ETS. BAHATI", "CABINE", "RESTAURANT", "TÉLÉPHONIE", "COUTURE", "GRÂCE DIVINE"
        };

        private static void SignText(Transform parent, Vector3 localPos, float width, string text, Color color)
        {
            var go = new GameObject("Sign_Text");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            var tmp = go.AddComponent<TMPro.TextMeshPro>();
            tmp.text = text;
            tmp.fontSize = 3.2f;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 1f;
            tmp.fontSizeMax = 4f;
            tmp.color = color;
            tmp.alignment = TMPro.TextAlignmentOptions.Center;
            tmp.fontStyle = TMPro.FontStyles.Bold;
            tmp.rectTransform.sizeDelta = new Vector2(width, 0.5f);
            // Text faces local -Z (the street): TextMeshPro faces -Z by default.
        }

        /// <summary>Box with UVs in metres, so textures keep their real size on walls of any size (planks, stones, plaster).</summary>
        private static GameObject WBox(string name, Transform parent, Vector3 pos, Vector3 size, Material mat, bool collider = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.AddComponent<MeshFilter>().sharedMesh = WorldUvBox(size);
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            if (collider) go.AddComponent<BoxCollider>().size = size;
            go.isStatic = true;
            return go;
        }

        private static Mesh WorldUvBox(Vector3 size)
        {
            Vector3 s = new Vector3(Mathf.Round(size.x * 10f) / 10f, Mathf.Round(size.y * 10f) / 10f, Mathf.Round(size.z * 10f) / 10f);
            string key = $"WBox_{s.x:0.0}x{s.y:0.0}x{s.z:0.0}";
            Mesh cached = LoadMesh(key);
            if (cached != null) return cached;
            Vector3 h = size / 2f;
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            // Each face: origin, axis U, axis V (U x V points outward in Unity's winding).
            void Face(Vector3 c, Vector3 u, Vector3 v)
            {
                int k = verts.Count;
                verts.Add(c - u - v); verts.Add(c - u + v); verts.Add(c + u + v); verts.Add(c + u - v);
                float lu = u.magnitude * 2f, lv = v.magnitude * 2f;
                uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(0f, lv)); uvs.Add(new Vector2(lu, lv)); uvs.Add(new Vector2(lu, 0f));
                tris.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
            }
            Face(new Vector3(0, 0, -h.z), new Vector3(h.x, 0, 0), new Vector3(0, h.y, 0));    // front (-Z)
            Face(new Vector3(0, 0, h.z), new Vector3(-h.x, 0, 0), new Vector3(0, h.y, 0));    // back
            Face(new Vector3(-h.x, 0, 0), new Vector3(0, 0, -h.z), new Vector3(0, h.y, 0));   // left
            Face(new Vector3(h.x, 0, 0), new Vector3(0, 0, h.z), new Vector3(0, h.y, 0));     // right
            Face(new Vector3(0, h.y, 0), new Vector3(h.x, 0, 0), new Vector3(0, 0, h.z));     // top
            Face(new Vector3(0, -h.y, 0), new Vector3(h.x, 0, 0), new Vector3(0, 0, -h.z));   // bottom
            var mesh = new Mesh { name = key };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return SaveMesh(mesh, key);
        }

        /// <summary>Soft dark patch on the ground around a building: cheap "contact shadow" that sits it in the earth.</summary>
        private static void GroundShadow(Transform t, Vector3 centre, float w, float d, Mats m)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "Ground_Shadow";
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(t, false);
            go.transform.localPosition = new Vector3(centre.x, 0.03f, centre.z);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = new Vector3(w + 1.6f, d + 1.6f, 1f);
            go.GetComponent<Renderer>().sharedMaterial = m.ContactShadow;
            go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.isStatic = true;
        }

        private static Material ContactShadowMaterial()
        {
            const string path = MatFolder + "/Contact_Shadow.mat";
            string texPath = TexFolder + "/Contact_Shadow.png";
            if (!System.IO.File.Exists(texPath))
            {
                const int s = 128;
                var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
                var px = new Color[s * s];
                for (int y = 0; y < s; y++)
                    for (int x = 0; x < s; x++)
                    {
                        float ex = Mathf.Abs(x / (s - 1f) - 0.5f) * 2f, ey = Mathf.Abs(y / (s - 1f) - 0.5f) * 2f;
                        float e = Mathf.Max(ex, ey);
                        float a = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1f, e));
                        px[y * s + x] = new Color(0f, 0f, 0f, a * 0.55f);
                    }
                tex.SetPixels(px);
                tex.Apply();
                System.IO.File.WriteAllBytes(texPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(texPath);
                var imp = AssetImporter.GetAtPath(texPath) as TextureImporter;
                if (imp != null) { imp.alphaIsTransparency = true; imp.wrapMode = TextureWrapMode.Clamp; imp.SaveAndReimport(); }
            }
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Surface", 1f);           // transparent
            mat.SetFloat("_Blend", 0f);             // alpha
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent - 50;
            mat.SetOverrideTag("RenderType", "Transparent");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>Dense clusters of plank houses behind the main street, with dirt paths and lava-stone walls.</summary>
        private static void BuildSettlement(Transform town, Mats m)
        {
            Transform settlement = Group("Settlement", town);
            int n = 0;
            foreach (float side in new[] { -1f, 1f })
            {
                for (float z = ShoreZ + 4f; z < 72f; z += Random.Range(5.8f, 7f))
                {
                    for (float x = 12f; x < 47f; x += Random.Range(6f, 7.5f))
                    {
                        float wx = side * x, wz = z + Random.Range(-1.2f, 1.2f);
                        if (!IsFree(new Vector2(wx, wz), 2.8f)) continue;                             // compound, market, church
                        if (DistanceToPaths(new Vector2(wx, wz)) < 3.0f) continue;                   // keep the footpaths open
                        if (side < 0f && wz > 14f && wz < 32f && x < 44f) continue;                  // market street
                        if (Mathf.Abs(wx) < 10f && wz > StreetEnd) continue;                          // church
                        if (Random.value < 0.18f)
                        {
                            if (Random.value < 0.5f) StoneWall(settlement, new Vector3(wx, 0f, wz), Random.Range(3f, 6f), side, m);
                            else if (Random.value < 0.5f) BananaPlant(settlement, new Vector3(wx, 0f, wz), m);
                            continue;
                        }
                        float yaw = (side < 0f ? -90f : 90f) + (Random.value < 0.3f ? 90f * Random.Range(-1, 3) : 0f) + Random.Range(-12f, 12f);
                        WoodShack($"S{n++:000}", settlement, new Vector3(wx, 0f, wz), yaw, m);
                        Occupy(new Vector3(wx, 0f, wz), 3.2f);
                    }
                }
            }

            // Fill pass: any open ground left between the rows gets houses too, so there are no empty gaps.
            for (int tries = 0; tries < 4000; tries++)
            {
                float wx = Random.Range(8f, 48f) * (Random.value < 0.5f ? -1f : 1f);
                float wz = Random.Range(ShoreZ + 5f, 72f);
                Vector2 p = new Vector2(wx, wz);
                if (Mathf.Abs(wx) < FrontLine + 4f) continue;                                // behind the street-front houses
                if (!IsFree(p, 3.0f) || DistanceToPaths(p) < 3.0f) continue;
                if (Mathf.Abs(wx) < 10f && wz > StreetEnd) continue;                         // church
                float side = Mathf.Sign(wx);
                float yaw = (side < 0f ? -90f : 90f) + 90f * Random.Range(-1, 3) + Random.Range(-12f, 12f);
                WoodShack($"F{n++:000}", settlement, new Vector3(wx, 0f, wz), yaw, m);
                Occupy(new Vector3(wx, 0f, wz), 3.2f);
            }
        }

        private static void GableRoof(Transform parent, Vector3 centre, float w, float d, float height, Material mat)
        {
            var go = new GameObject("Gable_Roof");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = centre;
            go.AddComponent<MeshFilter>().sharedMesh = GableRoofMesh(w, d, height);
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            go.isStatic = true;
        }

        /// <summary>Two roof slopes meeting at a ridge along X, plus the triangular gable ends.</summary>
        private static Mesh GableRoofMesh(float w, float d, float height)
        {
            string key = $"GableRoof2_{w:0.0}x{d:0.0}x{height:0.0}";
            Mesh cached = LoadMesh(key);
            if (cached != null) return cached;
            float hw = w / 2f, hd = d / 2f;
            Vector3 a = new Vector3(-hw, 0f, -hd), b = new Vector3(hw, 0f, -hd), c = new Vector3(hw, 0f, hd), e = new Vector3(-hw, 0f, hd);
            Vector3 r1 = new Vector3(-hw, height, 0f), r2 = new Vector3(hw, height, 0f);
            Vector3[] v = { a, r1, r2, b,   c, r2, r1, e,   a, e, r1,   c, b, r2 };
            int[] tris = { 0, 1, 2, 0, 2, 3,   4, 5, 6, 4, 6, 7,   8, 9, 10,   11, 12, 13 };
            var uv = new Vector2[v.Length];
            for (int i = 0; i < 8; i++) uv[i] = new Vector2(v[i].x, Mathf.Abs(v[i].z) * 1.2f + v[i].y) * 0.5f;
            for (int i = 8; i < v.Length; i++) uv[i] = new Vector2(v[i].z, v[i].y) * 0.5f;
            var mesh = new Mesh { name = key, vertices = v, triangles = tris, uv = uv };
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return SaveMesh(mesh, key);
        }

        private static Transform VerandaHouse(string name, Transform parent, Vector3 front, float yaw, float w, Mats m)
        {
            Transform t = Lot("House_" + name, parent, front, yaw);
            float d = Random.Range(5.5f, 7.5f), h = Random.Range(2.7f, 3.1f), vd = Random.Range(1.6f, 2.2f);
            Material paint = m.Pick(m.Paint);
            Body(t, new Vector3(0f, 0f, vd), w, d, h, paint, m);
            Box("Veranda_Floor", t, new Vector3(0f, 0.12f, vd / 2f), new Vector3(w, 0.24f, vd), m.Concrete, false);
            int cols = Mathf.Max(2, Mathf.RoundToInt(w / 2.2f) + 1);
            for (int i = 0; i < cols; i++)
            {
                float x = Mathf.Lerp(-w / 2f + 0.2f, w / 2f - 0.2f, i / (float)(cols - 1));
                Box("Column", t, new Vector3(x, h / 2f, 0.2f), new Vector3(0.22f, h, 0.22f), m.White, false);
            }
            Box("Veranda_Wall", t, new Vector3(0f, 0.45f, 0.12f), new Vector3(w, 0.5f, 0.15f), paint, false);
            FrontDetails(t, vd, w, h, m, Random.value < 0.5f);
            HipRoof(t, new Vector3(0f, h, (d + vd) / 2f), w + 0.7f, d + vd + 0.6f, Random.Range(1.0f, 1.5f), m.Pick(m.Roofs));
            return t;
        }

        private static Transform Shop(string name, Transform parent, Vector3 front, float yaw, float w, Mats m)
        {
            Transform t = Lot("Shop_" + name, parent, front, yaw);
            float d = Random.Range(5f, 7f), h = Random.Range(3.1f, 3.5f);
            Material paint = m.Pick(m.Paint);
            Body(t, new Vector3(0f, 0f, 0.3f), w, d, h, paint, m);
            // Parapet with a painted sign band.
            Box("Parapet", t, new Vector3(0f, h + 0.45f, 0.3f), new Vector3(w, 0.9f, 0.18f), paint, false);
            bool painted = Mural(t, 0.3f, w, h);
            
            Material board = m.Pick(m.Signs);
            if (!painted) Box("Sign_Board", t, new Vector3(0f, h + 0.4f, 0.18f), new Vector3(w * 0.8f, 0.6f, 0.06f), board, false);
            Color ink = board.name.Contains("Yellow") || board.name.Contains("White") ? new Color(0.1f, 0.1f, 0.12f) : new Color(0.97f, 0.95f, 0.88f);
            if (!painted) SignText(t, new Vector3(0f, h + 0.4f, 0.14f), w * 0.75f, ShopNames[Random.Range(0, ShopNames.Length)], ink);
            // Metal roller doors.
            int doors = w > 6.5f ? 2 : 1;
            Material door = Random.value < 0.5f ? m.Metal : m.MetalBlue;
            for (int i = 0; i < doors; i++)
            {
                float x = doors == 1 ? 0f : (i == 0 ? -w / 4f : w / 4f);
                Box("Roller_Door", t, new Vector3(x, 1.25f, 0.18f), new Vector3(Mathf.Min(2.6f, w / doors - 0.6f), 2.5f, 0.06f), door, false);
            }
            // Corrugated awning on two poles.
            float aw = Random.Range(1.4f, 2.0f);
            GameObject awning = Box("Awning", t, new Vector3(0f, 2.75f, -aw / 2f + 0.3f), new Vector3(w, 0.05f, aw), m.Pick(m.Roofs), false);
            awning.transform.localRotation = Quaternion.Euler(-10f, 0f, 0f);
            Box("Awning_Pole_L", t, new Vector3(-w / 2f + 0.2f, 1.25f, -aw + 0.4f), new Vector3(0.08f, 2.5f, 0.08f), m.Wood, false);
            Box("Awning_Pole_R", t, new Vector3(w / 2f - 0.2f, 1.25f, -aw + 0.4f), new Vector3(0.08f, 2.5f, 0.08f), m.Wood, false);
            Box("Roof_Flat", t, new Vector3(0f, h + 0.05f, 0.3f + d / 2f), new Vector3(w + 0.2f, 0.08f, d + 0.2f), m.Pick(m.Roofs), false);
            return t;
        }

        private static Transform TwoStorey(string name, Transform parent, Vector3 front, float yaw, float w, Mats m)
        {
            Transform t = Lot("Building_" + name, parent, front, yaw);
            float d = Random.Range(7f, 9f), h = 6.2f;
            Material paint = m.Pick(m.Paint);
            Body(t, new Vector3(0f, 0f, 1.4f), w, d, h, paint, m);
            // Ground floor shopfront and upper windows.
            Box("Ground_Door", t, new Vector3(0f, 1.2f, 1.36f), new Vector3(2.2f, 2.4f, 0.06f), Random.value < 0.5f ? m.Metal : m.Wood, false);
            for (int i = -1; i <= 1; i += 2)
            {
                Box("Window_Low", t, new Vector3(i * w / 3.2f, 1.5f, 1.36f), new Vector3(1.1f, 1.1f, 0.05f), m.Glass, false);
                Box("Window_Up", t, new Vector3(i * w / 3.2f, 4.5f, 1.36f), new Vector3(1.1f, 1.4f, 0.05f), m.Glass, false);
            }
            Box("Window_Up_Mid", t, new Vector3(0f, 4.5f, 1.36f), new Vector3(1.1f, 1.4f, 0.05f), m.Glass, false);
            // Balcony on columns with a railing.
            Box("Balcony", t, new Vector3(0f, 3.1f, 0.7f), new Vector3(w, 0.18f, 1.4f), m.Concrete, false);
            Box("Rail_Top", t, new Vector3(0f, 4.05f, 0.05f), new Vector3(w, 0.06f, 0.06f), m.White, false);
            for (float x = -w / 2f + 0.15f; x <= w / 2f; x += 0.35f)
                Box("Baluster", t, new Vector3(x, 3.6f, 0.05f), new Vector3(0.05f, 0.9f, 0.05f), m.White, false);
            for (int i = 0; i < 3; i++)
                Box("Column", t, new Vector3(Mathf.Lerp(-w / 2f + 0.2f, w / 2f - 0.2f, i / 2f), 1.5f, 0.1f), new Vector3(0.25f, 3f, 0.25f), m.White, false);
            Box("Floor_Line", t, new Vector3(0f, 3.1f, 1.34f + d / 2f), new Vector3(w + 0.04f, 0.15f, d + 0.04f), m.White, false);
            HipRoof(t, new Vector3(0f, h, 1.4f + d / 2f), w + 0.6f, d + 0.6f, 1.4f, m.Pick(m.Roofs));
            return t;
        }

        private static Transform StoneHouse(string name, Transform parent, Vector3 front, float yaw, float w, Mats m)
        {
            Transform t = Lot("Stone_" + name, parent, front, yaw);
            float d = Random.Range(4.5f, 6f), h = Random.Range(2.4f, 2.7f);
            WBox("Walls", t, new Vector3(0f, h / 2f, 0.5f + d / 2f), new Vector3(w, h, d), m.Rock);
            GroundShadow(t, new Vector3(0f, 0f, 0.5f + d / 2f), w, d, m);
            Box("Door", t, new Vector3(0f, 1f, 0.47f), new Vector3(0.95f, 2f, 0.06f), m.Wood, false);
            Box("Window", t, new Vector3(w / 4f + 0.3f, 1.4f, 0.47f), new Vector3(0.7f, 0.7f, 0.05f), m.Wood, false);
            HipRoof(t, new Vector3(0f, h, 0.5f + d / 2f), w + 0.6f, d + 0.6f, 1.1f, m.Roofs[0]);
            return t;
        }

        private static Transform Kiosk(string name, Transform parent, Vector3 front, float yaw, Mats m)
        {
            Transform t = Lot("Kiosk_" + name, parent, front, yaw);
            Material paint = m.Pick(m.Signs);
            WBox("Kiosk_Body", t, new Vector3(0f, 1.1f, 1.2f), new Vector3(2.2f, 2.2f, 1.8f), paint);
            GroundShadow(t, new Vector3(0f, 0f, 1.2f), 2.2f, 1.8f, m);
            if (Random.value < 0.5f) Mural(t, 0.3f, 2.2f, 1.0f);
            Box("Counter", t, new Vector3(0f, 1f, 0.27f), new Vector3(2.2f, 0.08f, 0.35f), m.Wood, false);
            Box("Hatch", t, new Vector3(0f, 1.55f, 0.29f), new Vector3(1.6f, 0.9f, 0.04f), m.Glass, false);
            GameObject tarp = Box("Tarp", t, new Vector3(0f, 2.35f, 0.8f), new Vector3(2.8f, 0.04f, 2.8f), m.Pick(m.Fabric), false);
            tarp.transform.localRotation = Quaternion.Euler(-8f, 0f, 0f);
            return t;
        }

        /// <summary>Main walls (one collider), the dirty lower band, and door and windows on the front wall.</summary>
        private static void Body(Transform t, Vector3 frontLeft, float w, float d, float h, Material paint, Mats m)
        {
            Vector3 centre = frontLeft + new Vector3(0f, h / 2f, d / 2f);
            WBox("Walls", t, centre, new Vector3(w, h, d), paint);
            GroundShadow(t, new Vector3(centre.x, 0f, centre.z), w, d, m);
            Box("Dirt_Band", t, new Vector3(centre.x, 0.3f, centre.z), new Vector3(w + 0.03f, 0.6f, d + 0.03f), m.Band, false);
        }

        private static void FrontDetails(Transform t, float wallZ, float w, float h, Mats m, bool blueDoor)
        {
            float z = wallZ - 0.03f;
            Box("Door", t, new Vector3(0f, 1.05f, z), new Vector3(1.0f, 2.1f, 0.06f), blueDoor ? m.MetalBlue : m.Wood, false);
            if (w > 4.5f)
            {
                for (int i = -1; i <= 1; i += 2)
                {
                    float x = i * (w / 4f + 0.35f);
                    Box("Window", t, new Vector3(x, 1.5f, z), new Vector3(1.0f, 1.0f, 0.05f), m.Glass, false);
                    Box("Window_Bars", t, new Vector3(x, 1.5f, z - 0.03f), new Vector3(1.04f, 0.05f, 0.03f), m.White, false);
                    Box("Shutter", t, new Vector3(x - 0.75f, 1.5f, z - 0.02f), new Vector3(0.45f, 1.0f, 0.04f), m.Wood, false);
                }
            }
        }

        private static void StoneWall(Transform parent, Vector3 centre, float length, float side, Mats m)
        {
            GameObject wall = Box("Stone_Wall", parent, centre + new Vector3(side * 2.5f, 0.6f, 0f), new Vector3(5f, 1.2f, Mathf.Max(0.4f, length - 0.2f)), m.Rock);
            wall.transform.localScale = new Vector3(0.45f, 1.2f, Mathf.Max(0.4f, length - 0.2f));
            wall.transform.localPosition = centre + new Vector3(0f, 0.6f, 0f);
        }

        // ------------------------------------------------------------------ market street and church

        private static void BuildMarketStreet(Transform town, Mats m)
        {
            Transform market = Group("Market_Street", town);
            // Side street heading west at z = 23.
            for (int i = 0; i < 10; i++)
            {
                float x = -7f - i * 3.2f;
                foreach (float s in new[] { -1f, 1f })
                {
                    if (Random.value < 0.2f) continue;
                    Vector3 p = new Vector3(x + Random.Range(-0.4f, 0.4f), 0f, 23.2f + s * 3.4f);
                    Transform stall = Group("Stall", market);
                    stall.localPosition = p;
                    stall.localRotation = Quaternion.Euler(0f, s > 0f ? 180f : 0f, 0f);
                    Box("Table", stall, new Vector3(0f, 0.8f, 0f), new Vector3(2.2f, 0.08f, 1.1f), m.Wood);
                    foreach (float lx in new[] { -1f, 1f })
                        foreach (float lz in new[] { -1f, 1f })
                            Box("Leg", stall, new Vector3(lx * 1f, 0.4f, lz * 0.45f), new Vector3(0.07f, 0.8f, 0.07f), m.Wood, false);
                    if (Random.value < 0.55f)
                    {
                        Umbrella(stall, new Vector3(0f, 0f, 0.1f), m.Pick(m.Fabric), m);
                    }
                    else
                    {
                        GameObject tarp = Box("Tarp", stall, new Vector3(0f, 2.2f, 0f), new Vector3(2.8f, 0.03f, 2.2f), m.Pick(m.Fabric), false);
                        tarp.transform.localRotation = Quaternion.Euler(10f, 0f, 0f);
                        Box("Tarp_Pole", stall, new Vector3(-1.3f, 1.1f, -1f), new Vector3(0.06f, 2.2f, 0.06f), m.Wood, false);
                        Box("Tarp_Pole", stall, new Vector3(1.3f, 1.1f, -1f), new Vector3(0.06f, 2.2f, 0.06f), m.Wood, false);
                    }
                    // Goods on the table.
                    for (int g = 0; g < 4; g++) ProducePile(stall, new Vector3(-0.75f + g * 0.5f, 0.84f, Random.Range(-0.2f, 0.2f)), m);
                    // Crates and sacks left behind.
                    if (Random.value < 0.6f) Box("Crate", stall, new Vector3(Random.Range(-1f, 1f), 0.2f, 0.9f), new Vector3(0.5f, 0.4f, 0.4f), m.Wood);
                    if (Random.value < 0.4f) Box("Sack", stall, new Vector3(Random.Range(-1f, 1f), 0.3f, -0.8f), new Vector3(0.45f, 0.6f, 0.35f), m.Band);
                }
            }
            // Sellers on the ground along the market street and at the junction with the main road.
            for (int i = 0; i < 9; i++)
            {
                float gx = -8f - i * 3.6f + Random.Range(-0.6f, 0.6f);
                float gz = 23.2f + (i % 2 == 0 ? -1.6f : 1.6f);
                GroundSeller(market, new Vector3(gx, 0f, gz), i % 2 == 0 ? 0f : 180f, m);
            }
            GroundSeller(market, new Vector3(-4.2f, 0f, 19.5f), -90f, m);
            GroundSeller(market, new Vector3(-4.2f, 0f, 27f), -90f, m);
            // Shops closing the market street at both sides.
            for (int i = 0; i < 4; i++)
            {
                float w = Random.Range(5f, 7f);
                Shop($"Market_N{i}", market, new Vector3(-10f - i * 7.5f, 0f, 29.5f), 180f, w, m);
                if (i < 3) VerandaHouse($"Market_S{i}", market, new Vector3(-12f - i * 8f, 0f, 16.8f), 0f, w, m);
            }
        }

        private static void Umbrella(Transform parent, Vector3 pos, Material fabric, Mats m)
        {
            Box("Umbrella_Pole", parent, pos + new Vector3(0f, 1.25f, 0f), new Vector3(0.05f, 2.5f, 0.05f), m.Wood, false);
            var go = new GameObject("Umbrella");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos + new Vector3(0f, 2.3f, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = ConeMesh("Umbrella", 1.5f, 0.45f, 12);
            go.AddComponent<MeshRenderer>().sharedMaterial = fabric;
            go.isStatic = true;
        }

        private static void BuildGomaSign(Transform town, Mats m)
        {
            Transform t = Lot("Sign_Goma", Group("Goma_Road", town), new Vector3(GomaRoadX + 3.2f, 0f, 60f), -90f);
            Box("Post_A", t, new Vector3(-0.7f, 1.1f, 0f), new Vector3(0.1f, 2.2f, 0.1f), m.Trunk, false);
            Box("Post_B", t, new Vector3(0.7f, 1.1f, 0f), new Vector3(0.1f, 2.2f, 0.1f), m.Trunk, false);
            Box("Board", t, new Vector3(0f, 1.9f, 0f), new Vector3(1.9f, 0.55f, 0.05f), m.White, false);
            SignText(t, new Vector3(0f, 1.9f, -0.04f), 1.8f, "GOMA  23 km", new Color(0.1f, 0.1f, 0.1f));
        }

        private static void BuildChurch(Transform town, Mats m)
        {
            Transform t = Lot("Church", Group("Church_Grounds", town), new Vector3(0f, 0f, StreetEnd + 7f), 0f);
            const float w = 10f, d = 16f, h = 7f;
            Material walls = m.Paint[3];
            Box("Steps", t, new Vector3(0f, 0.15f, 0.5f), new Vector3(5f, 0.3f, 1.2f), m.Concrete);
            WBox("Nave", t, new Vector3(0f, h / 2f, 1f + d / 2f), new Vector3(w, h, d), walls);
            GroundShadow(t, new Vector3(0f, 0f, 1f + d / 2f), w, d, m);
            Box("Dirt_Band", t, new Vector3(0f, 0.3f, 1f + d / 2f), new Vector3(w + 0.03f, 0.6f, d + 0.03f), m.Band, false);
            HipRoof(t, new Vector3(0f, h, 1f + d / 2f), w + 0.8f, d + 0.8f, 3.2f, m.Roofs[2]);
            // Bell tower.
            WBox("Tower", t, new Vector3(0f, 6.5f, 0.2f), new Vector3(3.2f, 13f, 3.2f), m.Paint[5]);
            Box("Tower_Opening", t, new Vector3(0f, 10.5f, -1.42f), new Vector3(1.2f, 1.8f, 0.05f), m.Glass, false);
            HipRoof(t, new Vector3(0f, 13f, 0.2f), 3.8f, 3.8f, 3f, m.Roofs[2]);
            Box("Cross_V", t, new Vector3(0f, 17f, 0.2f), new Vector3(0.15f, 1.6f, 0.15f), m.White, false);
            Box("Cross_H", t, new Vector3(0f, 17.3f, 0.2f), new Vector3(0.9f, 0.15f, 0.15f), m.White, false);
            Box("Church_Door", t, new Vector3(0f, 1.5f, -1.42f), new Vector3(1.4f, 2.8f, 0.06f), m.Wood, false);
            for (int i = 0; i < 4; i++)
            {
                float z = 3.5f + i * 3.5f;
                foreach (float s in new[] { -1f, 1f })
                    Box("Church_Window", t, new Vector3(s * (w / 2f + 0.02f), 3.6f, z), new Vector3(0.05f, 2.4f, 0.9f), m.Glass, false);
            }
        }

        // ------------------------------------------------------------------ power lines and lamps

        private static void BuildPowerLines(Transform town, Mats m)
        {
            Transform lines = Group("Power_Lines", town);
            const float x = -(RoadHalf + 0.9f);
            const float h = 7f;
            int i = 0;
            Transform previous = null;
            for (float z = StreetStart; z <= StreetEnd; z += 16f, i++)
            {
                Transform pole = Group($"Pole_{i:00}", lines);
                pole.localPosition = new Vector3(x, 0f, z);
                Box("Post", pole, new Vector3(0f, h / 2f, 0f), new Vector3(0.22f, h, 0.22f), m.Pole);
                Box("Crossarm", pole, new Vector3(0f, h - 0.4f, 0f), new Vector3(1.6f, 0.1f, 0.1f), m.Pole, false);
                if (previous != null)
                {
                    foreach (float o in new[] { -0.7f, 0f, 0.7f })
                        Box("Wire", lines, new Vector3(x + o, h - 0.55f, z - 8f), new Vector3(0.025f, 0.025f, 16f), m.Wire, false);
                }
                previous = pole;

                // Lamps: most work, one is dead, some flicker on the unstable supply.
                bool dead = i == 2 || i == 6;
                Box("Lamp_Arm", pole, new Vector3(0.75f, h - 1.2f, 0f), new Vector3(1.5f, 0.08f, 0.08f), m.Pole, false);
                Box("Lamp_Head", pole, new Vector3(1.5f, h - 1.28f, 0f), new Vector3(0.4f, 0.12f, 0.22f), dead ? m.LampOff : m.LampOn, false);
                if (dead) continue;
                var lampGo = new GameObject("Street_Light");
                lampGo.transform.SetParent(pole, false);
                lampGo.transform.localPosition = new Vector3(1.5f, h - 1.5f, 0f);
                Light lamp = lampGo.AddComponent<Light>();
                lamp.type = LightType.Point;
                lamp.color = new Color(1f, 0.62f, 0.3f);
                lamp.intensity = 3f;
                lamp.range = 15f;
                lamp.shadows = LightShadows.None;
                if (i % 3 == 1) lampGo.AddComponent<FlickeringLight>();
            }
            // Service wires dropping to houses.
            for (float z = StreetStart + 8f; z < StreetEnd; z += 16f)
            {
                GameObject drop = Box("Service_Wire", lines, new Vector3(0.6f, 5.6f, z), new Vector3(9.6f, 0.02f, 0.02f), m.Wire, false);
                drop.transform.localRotation = Quaternion.Euler(0f, 0f, -8f);
            }
        }

        // ------------------------------------------------------------------ family and Jeanbeck

        /// <summary>The family's veranda house with a yard (charcoal stove, bench) and Jeanbeck's plank house next door.</summary>
        private static void BuildFamilyHomes(Transform town, Mats m)
        {
            Transform fam = Group("Family_Homes", town);
            Transform house = VerandaHouse("Family", fam, FamilyHome, 90f, 7.5f, m);
            house.name = "House_Family";
            JeanbeckHouse(fam, m);

            // Yard in front (west) of the family house: Maman cooks on a charcoal stove in the evening.
            Transform yard = Group("Family_Yard", fam);
            Vector3 stove = FamilyHome + new Vector3(-2.4f, 0f, -2.2f);
            Cylinder("Brasero", yard, stove + new Vector3(0f, 0.22f, 0f), new Vector3(0.42f, 0.22f, 0.42f), m.Metal);
            GameObject pot = Cylinder("Pot", yard, stove + new Vector3(0f, 0.58f, 0f), new Vector3(0.34f, 0.13f, 0.34f), m.Metal);
            Object.DestroyImmediate(pot.GetComponent<Collider>());
            GameObject embers = Sphere("Embers", yard, stove + new Vector3(0f, 0.42f, 0f), new Vector3(0.3f, 0.06f, 0.3f), m.LampOn);
            var glow = new GameObject("Stove_Glow").AddComponent<Light>();
            glow.transform.SetParent(yard, false);
            glow.transform.position = stove + new Vector3(0f, 0.6f, 0f);
            glow.type = LightType.Point;
            glow.color = new Color(1f, 0.5f, 0.2f);
            glow.range = 3.5f;
            glow.intensity = 1.4f;
            glow.shadows = LightShadows.None;
            glow.gameObject.AddComponent<KivuVita.Environment.FlickeringLight>();
            Box("Bench", yard, FamilyHome + new Vector3(-1.6f, 0.22f, 2.6f), new Vector3(0.4f, 0.44f, 2f), m.Wood);
            Box("Stool", yard, stove + new Vector3(0.9f, 0.15f, 0.4f), new Vector3(0.35f, 0.3f, 0.35f), m.Wood);
            Cylinder("Water_Jerrycan", yard, FamilyHome + new Vector3(-0.6f, 0.2f, -3.4f), new Vector3(0.3f, 0.2f, 0.3f), m.Fabric[1]);
            Box("Washing_Line_Post_A", yard, FamilyHome + new Vector3(-4f, 0.9f, 2.8f), new Vector3(0.08f, 1.8f, 0.08f), m.Trunk, false);
            Box("Washing_Line_Post_B", yard, FamilyHome + new Vector3(-4f, 0.9f, 7f), new Vector3(0.08f, 1.8f, 0.08f), m.Trunk, false);
            Box("Washing_Line", yard, FamilyHome + new Vector3(-4f, 1.75f, 4.9f), new Vector3(0.015f, 0.015f, 4.2f), m.Wire, false);
            for (int i = 0; i < 3; i++)
                Box("Cloth", yard, FamilyHome + new Vector3(-4f, 1.4f, 3.5f + i * 1.3f), new Vector3(0.02f, 0.7f, Random.Range(0.6f, 1.0f)), m.Pick(m.Fabric), false);
        }

        /// <summary>
        /// Jeanbeck's plank house, with a real room inside: a cloth curtain in the doorway, a kerosene lamp, a table
        /// and plastic chairs, a mattress, and his home-made barbell (a pole through two paint tins full of cement).
        /// Local frame: front wall at z = 0 (door in the middle), the room runs to z = 4.5.
        /// </summary>
        private static void JeanbeckHouse(Transform parent, Mats m)
        {
            Transform t = Lot("House_Jeanbeck", parent, JeanbeckHome, 90f);
            const float W = 5f, D = 4.5f, H = 2.4f, T = 0.08f, Door = 1.0f;
            Material planks = m.Pick(m.Planks), inner = m.Interior;
            Material roof = m.Roofs.Length > 1 ? m.Roofs[1] : m.Roofs[0];
            float side = (W - Door) / 2f;
            // Walls: outside planks, a lighter painted board inside.
            void Wall(string n, Vector3 c, Vector3 size)
            {
                WBox(n, t, c, size, planks);
                Vector3 inward = new Vector3(-Mathf.Sign(c.x) * (size.x < 0.2f ? 1f : 0f), 0f, (size.z < 0.2f ? (c.z < 0.1f ? 1f : -1f) : 0f));
                WBox(n + "_In", t, c + inward * (T / 2f + 0.006f), new Vector3(size.x < 0.2f ? 0.01f : size.x - 0.02f, size.y - 0.02f, size.z < 0.2f ? 0.01f : size.z - 0.02f), inner, false);
            }
            Wall("Wall_Front_L", new Vector3(-(Door / 2f + side / 2f), H / 2f, 0f), new Vector3(side, H, T));
            Wall("Wall_Front_R", new Vector3(Door / 2f + side / 2f, H / 2f, 0f), new Vector3(side, H, T));
            WBox("Door_Lintel", t, new Vector3(0f, H - 0.2f, 0f), new Vector3(Door, 0.4f, T), planks);
            Wall("Wall_Back", new Vector3(0f, H / 2f, D), new Vector3(W, H, T));
            Wall("Wall_Left", new Vector3(-W / 2f, H / 2f, D / 2f), new Vector3(T, H, D));
            Wall("Wall_Right", new Vector3(W / 2f, H / 2f, D / 2f), new Vector3(T, H, D));
            Box("Floor", t, new Vector3(0f, 0.025f, D / 2f), new Vector3(W, 0.05f, D), m.Concrete);
            Box("Ceiling", t, new Vector3(0f, H + 0.02f, D / 2f), new Vector3(W + 0.1f, 0.04f, D + 0.1f), inner);
            GableRoof(t, new Vector3(0f, H + 0.04f, D / 2f), W + 0.7f, D + 0.8f, 0.85f, roof);
            Box("Base_Stones", t, new Vector3(0f, 0.08f, -0.06f), new Vector3(W + 0.1f, 0.16f, 0.05f), m.Rock, false);
            // A cloth curtain in the doorway (walk through it).
            GameObject curtain = Box("Door_Curtain", t, new Vector3(0f, 1.0f, -0.02f), new Vector3(Door - 0.05f, 1.95f, 0.015f), m.Fabric[2], false);
            curtain.transform.localRotation = Quaternion.Euler(4f, 0f, 0f);
            // Inside.
            Transform room = Group("Interior", t);
            room.localPosition = Vector3.zero; room.localRotation = Quaternion.identity;
            Box("Table", room, new Vector3(-0.6f, 0.38f, 2.9f), new Vector3(1.1f, 0.06f, 0.7f), m.Wood);
            foreach (Vector2 leg in new[] { new Vector2(-1.1f, 2.6f), new Vector2(-0.1f, 2.6f), new Vector2(-1.1f, 3.2f), new Vector2(-0.1f, 3.2f) })
                Box("Table_Leg", room, new Vector3(leg.x, 0.18f, leg.y), new Vector3(0.05f, 0.36f, 0.05f), m.Wood, false);
            Box("Chair_A", room, new Vector3(-1.5f, 0.22f, 2.3f), new Vector3(0.42f, 0.44f, 0.42f), m.Fabric[1]);
            Box("Chair_B", room, new Vector3(0.4f, 0.22f, 3.4f), new Vector3(0.42f, 0.44f, 0.42f), m.Fabric[0]);
            Box("Mattress", room, new Vector3(1.6f, 0.09f, 3.4f), new Vector3(1.2f, 0.18f, 1.9f), m.Fabric[3 % m.Fabric.Length]);
            Box("Blanket", room, new Vector3(1.6f, 0.19f, 3.7f), new Vector3(1.15f, 0.03f, 1.0f), m.Pick(m.Fabric), false);
            // Home-made barbell on two bricks.
            Box("Brick_A", room, new Vector3(1.3f, 0.12f, 1.2f), new Vector3(0.22f, 0.24f, 0.12f), m.Rock);
            Box("Brick_B", room, new Vector3(2.0f, 0.12f, 1.2f), new Vector3(0.22f, 0.24f, 0.12f), m.Rock);
            GameObject bar = Cylinder("Barbell_Bar", room, new Vector3(1.65f, 0.3f, 1.2f), new Vector3(0.035f, 0.75f, 0.035f), m.Metal);
            bar.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            Object.DestroyImmediate(bar.GetComponent<Collider>());
            Cylinder("Barbell_Tin_A", room, new Vector3(1.0f, 0.3f, 1.2f), new Vector3(0.28f, 0.17f, 0.28f), m.MetalBlue).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            Cylinder("Barbell_Tin_B", room, new Vector3(2.3f, 0.3f, 1.2f), new Vector3(0.28f, 0.17f, 0.28f), m.MetalBlue).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            GameObject ball = Sphere("Football", room, new Vector3(-2.1f, 0.12f, 0.6f), new Vector3(0.22f, 0.22f, 0.22f), m.White);
            Box("Poster", room, new Vector3(-0.6f, 1.55f, D - 0.06f), new Vector3(0.6f, 0.8f, 0.01f), m.Pick(m.Signs), false);
            Box("Jerrycan", room, new Vector3(-2.1f, 0.2f, 3.9f), new Vector3(0.3f, 0.4f, 0.18f), m.Fabric[1], false);
            // Kerosene lamp on the table: the warm light the scene is played in.
            Cylinder("Lamp", room, new Vector3(-0.8f, 0.52f, 2.9f), new Vector3(0.1f, 0.1f, 0.1f), m.LampOn);
            var lamp = new GameObject("Lamp_Light").AddComponent<Light>();
            lamp.transform.SetParent(room, false);
            lamp.transform.localPosition = new Vector3(-0.8f, 0.9f, 2.9f);
            lamp.type = LightType.Point;
            lamp.color = new Color(1f, 0.68f, 0.38f);
            lamp.range = 6f;
            lamp.intensity = 2.2f;
            lamp.shadows = LightShadows.None;
            lamp.gameObject.AddComponent<KivuVita.Environment.FlickeringLight>();
            GroundShadow(t, new Vector3(0f, 0f, D / 2f), W + 0.3f, D + 0.3f, m);
        }

        // ------------------------------------------------------------------ vegetation

        private static void BuildVegetation(Transform town, Mats m)
        {
            Transform veg = Group("Vegetation", town);
            // Banana groves behind the houses.
            for (int g = 0; g < 10; g++)
            {
                float side = g % 2 == 0 ? -1f : 1f;
                Vector3 c = new Vector3(side * Random.Range(13f, 30f), 0f, Random.Range(-56f, 64f));
                int n = Random.Range(3, 7);
                for (int i = 0; i < n; i++)
                {
                    Vector3 bp = c + new Vector3(Random.Range(-3f, 3f), 0f, Random.Range(-3f, 3f));
                    if (!IsFree(new Vector2(bp.x, bp.z), 1f) || DistanceToPaths(new Vector2(bp.x, bp.z)) < 1.8f) continue;
                    BananaPlant(veg, bp, m);
                    Occupy(bp, 1.2f);
                }
            }
            // Tall eucalyptus and round mango-like trees.
            for (int i = 0; i < 60; i++)
            {
                float side = Random.value < 0.5f ? -1f : 1f;
                Vector3 p = new Vector3(side * Random.Range(8f, 49f), 0f, Random.Range(ShoreZ + 2f, 78f));
                if (!IsFree(new Vector2(p.x, p.z), 2f) || DistanceToPaths(new Vector2(p.x, p.z)) < 2.5f) continue;
                Occupy(p, 1.5f);
                if (Random.value < 0.5f) Eucalyptus(veg, p, m); else RoundTree(veg, p, m);
            }
            // Dense bushes between houses: low cover the player can crouch inside.
            for (int i = 0; i < 70; i++)
            {
                Vector3 p = new Vector3(Random.Range(-48f, 48f), 0f, Random.Range(ShoreZ + 3f, 78f));
                Vector2 p2 = new Vector2(p.x, p.z);
                if (Mathf.Abs(p.x) < RoadHalf + 2f || !IsFree(p2, 1.2f) || DistanceToPaths(p2) < 1.6f) continue;
                if (PlaceTree("Shrub", veg, p, Random.Range(0.9f, 1.4f), 0.015f)) Occupy(p, 1.2f);
            }
        }

        private static void BananaPlant(Transform parent, Vector3 pos, Mats m, float scale = 1f)
        {
            if (PlaceTree("Banana", parent, pos, scale * 0.95f, 0.012f)) return;
            Transform root = Group("Banana", parent);
            root.localPosition = pos;
            root.localScale = Vector3.one * scale;
            root.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            float stem = Random.Range(1.8f, 2.6f);
            Cylinder("Stem", root, new Vector3(0f, stem / 2f, 0f), new Vector3(0.22f, stem / 2f, 0.22f), m.Banana);
            int leaves = 7;
            for (int i = 0; i < leaves; i++)
            {
                Transform pivot = Group("Leaf", root);
                pivot.localPosition = new Vector3(0f, stem - 0.1f + (i % 3) * 0.12f, 0f);
                float rise = 25f + (i % 3) * 12f;
                pivot.localRotation = Quaternion.Euler(-rise, i * (360f / leaves) + Random.Range(-15f, 15f), 0f);
                Box("Leaf_In", pivot, new Vector3(0f, 0f, 0.5f), new Vector3(0.55f, 0.02f, 1f), m.Banana, false);
                Transform bend = Group("Bend", pivot);
                bend.localPosition = new Vector3(0f, 0f, 1f);
                bend.localRotation = Quaternion.Euler(rise + 32f, 0f, 0f);
                Box("Leaf_Out", bend, new Vector3(0f, 0f, 0.55f), new Vector3(0.42f, 0.02f, 1.1f), m.Banana, false);
            }
        }

        private static void Eucalyptus(Transform parent, Vector3 pos, Mats m)
        {
            if (PlaceTree("Eucalyptus", parent, pos, 1f, 0.004f)) return;
            Transform root = Group("Eucalyptus", parent);
            root.localPosition = pos;
            float h = Random.Range(11f, 17f);
            Cylinder("Trunk", root, new Vector3(0f, h / 2f, 0f), new Vector3(0.35f, h / 2f, 0.35f), m.Trunk);
            for (int i = 0; i < 3; i++)
                Sphere("Crown", root, new Vector3(Random.Range(-0.8f, 0.8f), h - 1.5f + i * 1.2f, Random.Range(-0.8f, 0.8f)),
                    new Vector3(Random.Range(2.5f, 3.5f), Random.Range(2.5f, 3.5f), Random.Range(2.5f, 3.5f)), m.LeavesDark);
        }

        private static void RoundTree(Transform parent, Vector3 pos, Mats m)
        {
            if (PlaceTree("Mango", parent, pos, Random.Range(0.95f, 1.25f), 0.006f)) return;
            Transform root = Group("Tree", parent);
            root.localPosition = pos;
            float h = Random.Range(3.5f, 5.5f);
            Cylinder("Trunk", root, new Vector3(0f, h / 2f, 0f), new Vector3(0.45f, h / 2f, 0.45f), m.Trunk);
            float s = Random.Range(5f, 8f);
            Sphere("Crown", root, new Vector3(0f, h + s * 0.3f, 0f), new Vector3(s, s * 0.7f, s), m.Leaves);
        }

        private static void Palm(Transform parent, Vector3 pos, Mats m)
        {
            if (PlaceTree("Palm", parent, pos, 1f, 0.006f)) return;
            Transform root = Group("Palm", parent);
            root.localPosition = pos;
            float h = Random.Range(6f, 9f);
            GameObject trunk = Cylinder("Trunk", root, new Vector3(0f, h / 2f, 0f), new Vector3(0.28f, h / 2f, 0.28f), m.Trunk);
            trunk.transform.localRotation = Quaternion.Euler(Random.Range(-6f, 6f), 0f, Random.Range(-6f, 6f));
            for (int i = 0; i < 8; i++)
            {
                Transform pivot = Group("Frond", root);
                pivot.localPosition = new Vector3(0f, h, 0f);
                pivot.localRotation = Quaternion.Euler(20f + (i % 2) * 15f, i * 45f, 0f);
                Box("Frond_Leaf", pivot, new Vector3(0f, 0f, 1.4f), new Vector3(0.5f, 0.03f, 2.8f), m.Banana, false);
            }
        }

        // ------------------------------------------------------------------ lake and horizon

        private const float RiverWidth = 12f;

        /// <summary>A river across the south end of the street, with rocky banks and a bridge the road crosses.</summary>
        private static void BuildRiver(Transform town, Mats m)
        {
            Transform river = Group("River", town);
            float north = ShoreZ, south = ShoreZ - RiverWidth, mid = (north + south) / 2f;

            // Water surface (the terrain forms the channel and banks).
            GameObject water = GameObject.CreatePrimitive(PrimitiveType.Plane);
            water.name = "Water";
            water.transform.SetParent(river, false);
            water.transform.localPosition = new Vector3(0f, -0.75f, mid);
            water.transform.localScale = new Vector3(40f, 1f, (RiverWidth + 6f) / 10f);
            water.GetComponent<Renderer>().sharedMaterial = m.Water;
            Object.DestroyImmediate(water.GetComponent<Collider>());
            water.isStatic = true;
            // The bridge: concrete deck on piers, low parapets.
            Transform bridge = Group("Bridge", river);
            bridge.localPosition = new Vector3(0f, 0f, mid);
            Box("Deck", bridge, new Vector3(0f, 0.05f, 0f), new Vector3(RoadHalf * 2f + 0.6f, 0.3f, RiverWidth + 2f), m.Concrete);
            foreach (float s in new[] { -1f, 1f })
            {
                Box("Parapet", bridge, new Vector3(s * (RoadHalf + 0.25f), 0.65f, 0f), new Vector3(0.25f, 0.9f, RiverWidth + 2f), m.Concrete);
                Box("Pier", bridge, new Vector3(s * 1.8f, -0.9f, 0f), new Vector3(0.8f, 1.8f, 1.2f), m.Concrete, false);
            }
            Box("Pier_Mid", bridge, new Vector3(0f, -0.9f, 0f), new Vector3(0.8f, 1.8f, 1.2f), m.Concrete, false);

            // A canoe pulled up on the bank, and a few houses across the river.
            Transform boat = Group("Canoe", river);
            boat.localPosition = new Vector3(11f, -0.62f, RiverCentreZ(11f) + 2f);
            boat.localRotation = Quaternion.Euler(0f, 75f, -6f);
            Box("Hull", boat, Vector3.zero, new Vector3(0.9f, 0.35f, 5f), m.Wood, false);
            for (int i = 0; i < 5; i++)
            {
                float side = i % 2 == 0 ? -1f : 1f;
                Vector3 front = new Vector3(side * Random.Range(6f, 14f), 0f, south - 6f - i * 9f);
                Occupy(front + new Vector3(side * 3f, 0f, 0f), 4.5f);
                if (Random.value < 0.5f) StoneHouse($"South_{i}", river, front, side < 0f ? -90f : 90f, Random.Range(5f, 7f), m);
                else VerandaHouse($"South_{i}", river, front, side < 0f ? -90f : 90f, Random.Range(5f, 7f), m);
            }
            for (int i = 0; i < 6; i++)
            {
                float px = Random.Range(-35f, 35f);
                if (Mathf.Abs(px) < 6f) px += 12f;
                float pz = RiverCentreZ(px) + Random.Range(8.5f, 12f);
                Palm(river, new Vector3(px, GroundHeight(px, pz), pz), m);
                Occupy(new Vector3(px, 0f, pz), 1.5f);
            }
        }

        private static void BuildHorizon(Transform town, Mats m)
        {
            Transform horizon = Group("Horizon", town);
            var hills = new GameObject("Hills");
            hills.transform.SetParent(horizon, false);
            hills.transform.localPosition = new Vector3(0f, -0.5f, 20f);
            hills.AddComponent<MeshFilter>().sharedMesh = HillRingMesh("HillRing2", 95f, 260f, 72, 35f, 95f, 7);
            hills.AddComponent<MeshRenderer>().sharedMaterial = m.Hills;
            hills.isStatic = true;

            var far = new GameObject("Hills_Far");
            far.transform.SetParent(horizon, false);
            far.transform.localPosition = new Vector3(0f, -1f, 20f);
            far.AddComponent<MeshFilter>().sharedMesh = HillRingMesh("HillRingFar2", 260f, 480f, 48, 60f, 150f, 11);
            far.AddComponent<MeshRenderer>().sharedMaterial = m.HillsFar;
            far.isStatic = true;

            // The volcano on the northern horizon.
            var volcano = new GameObject("Volcano");
            volcano.transform.SetParent(horizon, false);
            volcano.transform.localPosition = new Vector3(-90f, -2f, 420f);
            volcano.AddComponent<MeshFilter>().sharedMesh = VolcanoMesh("Volcano", 230f, 26f, 190f, 64);
            volcano.AddComponent<MeshRenderer>().sharedMaterial = m.Volcano;
            volcano.isStatic = true;
        }

        private static void BuildBoundaries(Transform town)
        {
            Transform b = Group("Boundaries", town);
            // North limit with a gap where the Goma road leaves (x 8.5 - 13.5).
            Box("North", b, new Vector3(-23.25f, 2f, StreetEnd + 26f), new Vector3(63.5f, 4f, 1f), null, true, true, false);
            Box("North_East", b, new Vector3(34.25f, 2f, StreetEnd + 26f), new Vector3(41.5f, 4f, 1f), null, true, true, false);
            Box("North_Road_End", b, new Vector3(GomaRoadX, 8f, 112f), new Vector3(12f, 16f, 1f), null, true, true, false);
            // Along the river banks, leaving the bridge open; and a far southern limit across the river.
            foreach (float s in new[] { -1f, 1f })
            {
                float cx = s * (RoadHalf + 0.5f + 27.5f);
                Box("River_North", b, new Vector3(cx, 2f, ShoreZ - 0.3f), new Vector3(55f, 4f, 0.6f), null, true, true, false);
                Box("River_South", b, new Vector3(cx, 2f, ShoreZ - RiverWidth + 0.3f), new Vector3(55f, 4f, 0.6f), null, true, true, false);
            }
            Box("South", b, new Vector3(0f, 2f, -118f), new Vector3(110f, 4f, 1f), null, true, true, false);
            Box("East", b, new Vector3(52f, 2f, -5f), new Vector3(1f, 4f, 190f), null, true, true, false);
            Box("West", b, new Vector3(-52f, 2f, -5f), new Vector3(1f, 4f, 190f), null, true, true, false);
        }

        private static void RestyleLwanoHouse(Mats m)
        {
            GameObject house = GameObject.Find("House_Lwano");
            if (house == null) return;
            Transform t = house.transform;
            Material paint = m.Paint[0];
            foreach (Renderer r in house.GetComponentsInChildren<Renderer>(true))
            {
                string n = r.gameObject.name;
                if (n.StartsWith("Wall_") || n == "Gable") r.sharedMaterial = paint;
                else if (n.StartsWith("Roof_")) r.sharedMaterial = m.Roofs[0];
            }
            // The old dirt band was a solid block that covered the floor inside: remove it.
            foreach (string old in new[] { "Dirt_Band", "Exterior_Band", "Interior" })
            {
                Transform o = t.Find(old);
                if (o != null) Object.DestroyImmediate(o.gameObject);
            }

            const float w = 7f, d = 6f, h = 2.8f, wall = 0.2f, door = 1.1f;
            // Dirty band on the OUTSIDE faces only.
            Transform band = Group("Exterior_Band", t);
            float ox = w / 2f + wall / 2f + 0.01f, oz = d / 2f + wall / 2f + 0.01f;
            Box("Band_Back", band, new Vector3(0f, 0.3f, oz), new Vector3(w + wall, 0.6f, 0.02f), m.Band, false);
            Box("Band_Left", band, new Vector3(-ox, 0.3f, 0f), new Vector3(0.02f, 0.6f, d + wall), m.Band, false);
            Box("Band_Right", band, new Vector3(ox, 0.3f, 0f), new Vector3(0.02f, 0.6f, d + wall), m.Band, false);
            float seg = (w - door) / 2f;
            Box("Band_FrontL", band, new Vector3(-(door / 2f + seg / 2f), 0.3f, -oz), new Vector3(seg + wall / 2f, 0.6f, 0.02f), m.Band, false);
            Box("Band_FrontR", band, new Vector3(door / 2f + seg / 2f, 0.3f, -oz), new Vector3(seg + wall / 2f, 0.6f, 0.02f), m.Band, false);

            // Inside: lighter plaster on the inner faces, and the small things of a lived-in home.
            Transform inside = Group("Interior", t);
            Material plaster = m.Interior;
            float ix = w / 2f - wall / 2f - 0.01f, iz = d / 2f - wall / 2f - 0.01f;
            Box("Plaster_Back", inside, new Vector3(0f, h / 2f, iz), new Vector3(w - wall, h, 0.02f), plaster, false);
            Box("Plaster_Left", inside, new Vector3(-ix, h / 2f, 0f), new Vector3(0.02f, h, d - wall), plaster, false);
            Box("Plaster_Right", inside, new Vector3(ix, h / 2f, 0f), new Vector3(0.02f, h, d - wall), plaster, false);
            Box("Plaster_FrontL", inside, new Vector3(-(door / 2f + seg / 2f), h / 2f, -iz), new Vector3(seg - 0.05f, h, 0.02f), plaster, false);
            Box("Plaster_FrontR", inside, new Vector3(door / 2f + seg / 2f, h / 2f, -iz), new Vector3(seg - 0.05f, h, 0.02f), plaster, false);
            Box("Plaster_Lintel", inside, new Vector3(0f, (2.15f + h) / 2f, -iz), new Vector3(door + 0.1f, h - 2.15f, 0.02f), plaster, false);
            Box("Ceiling", inside, new Vector3(0f, h - 0.02f, 0f), new Vector3(w - wall, 0.03f, d - wall), m.Planks[1], false);
            Box("Skirting", inside, new Vector3(0f, 0.08f, iz - 0.02f), new Vector3(w - wall, 0.16f, 0.02f), m.Band, false);

            // Bed: mattress, pillow, a wrap thrown over it, mosquito net frame.
            Box("Mattress", inside, new Vector3(2.3f, 0.53f, 1.6f), new Vector3(0.95f, 0.08f, 1.95f), m.Pick(m.Fabric), false);
            Box("Pillow", inside, new Vector3(2.3f, 0.6f, 2.35f), new Vector3(0.6f, 0.1f, 0.3f), m.White, false);
            Box("Wrap", inside, new Vector3(2.3f, 0.575f, 1.2f), new Vector3(0.97f, 0.02f, 0.8f), m.Fabric[4], false);
            Box("Net_Ring", inside, new Vector3(2.3f, 2.4f, 1.6f), new Vector3(0.9f, 0.02f, 0.9f), m.White, false);
            // Shelf with pots and a basin, a cooking stove by the door, plastic chairs.
            Box("Shelf", inside, new Vector3(-3.3f, 1.4f, -0.2f), new Vector3(0.35f, 0.04f, 1.6f), m.Wood, false);
            Box("Shelf_Low", inside, new Vector3(-3.3f, 0.9f, -0.2f), new Vector3(0.35f, 0.04f, 1.6f), m.Wood, false);
            for (int i = 0; i < 3; i++)
                Cylinder("Pot", inside, new Vector3(-3.3f, 1.5f, -0.8f + i * 0.5f), new Vector3(0.22f, 0.08f, 0.22f), m.Metal);
            Cylinder("Basin", inside, new Vector3(-3.3f, 0.97f, 0.2f), new Vector3(0.4f, 0.05f, 0.4f), m.Fabric[1]);
            Cylinder("Charcoal_Stove", inside, new Vector3(-2.6f, 0.15f, -1.8f), new Vector3(0.3f, 0.15f, 0.3f), m.Metal);
            Cylinder("Cooking_Pot", inside, new Vector3(-2.6f, 0.38f, -1.8f), new Vector3(0.28f, 0.1f, 0.28f), m.Metal);
            Box("Plastic_Chair", inside, new Vector3(0.6f, 0.23f, 1.9f), new Vector3(0.45f, 0.04f, 0.45f), m.Fabric[0], false);
            Box("Plastic_Chair_Back", inside, new Vector3(0.6f, 0.5f, 2.12f), new Vector3(0.45f, 0.5f, 0.04f), m.Fabric[0], false);
            // Clothes line along the back wall, a calendar and a poster.
            Box("Line", inside, new Vector3(-0.8f, 2.0f, 2.6f), new Vector3(2.6f, 0.01f, 0.01f), m.Wire, false);
            for (int i = 0; i < 4; i++)
                Box("Clothes", inside, new Vector3(-1.8f + i * 0.65f, 1.7f, 2.6f), new Vector3(0.45f, 0.55f, 0.02f), m.Pick(m.Fabric), false);
            Box("Calendar", inside, new Vector3(ix - 0.02f, 1.6f, -1.2f), new Vector3(0.01f, 0.5f, 0.35f), m.White, false);
            Box("Poster", inside, new Vector3(ix - 0.02f, 1.7f, 0.6f), new Vector3(0.01f, 0.6f, 0.45f), m.Fabric[2], false);
            Box("Floor_Mat", inside, new Vector3(0f, 0.055f, 0.2f), new Vector3(2.2f, 0.01f, 1.5f), m.Fabric[3], false);
        }

        private static void TuneCameraAndFog()
        {
            Camera cam = Camera.main;
            if (cam != null) cam.farClipPlane = 900f;    // the volcano and hills are far away (they are low-poly)
            TimeOfDay time = Object.FindFirstObjectByType<TimeOfDay>();
            if (time != null)
            {
                var so = new SerializedObject(time);
                so.FindProperty("dayFogDensity").floatValue = 0.0022f;
                so.FindProperty("nightFogDensity").floatValue = 0.011f;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        // ------------------------------------------------------------------ meshes

        /// <summary>Four-sided hip roof. Centre at the eaves, w along X, d along Z.</summary>
        private static void HipRoof(Transform parent, Vector3 centre, float w, float d, float height, Material mat)
        {
            var go = new GameObject("Hip_Roof");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = centre;
            go.AddComponent<MeshFilter>().sharedMesh = HipRoofMesh(w, d, height);
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            go.isStatic = true;
        }

        private static Mesh HipRoofMesh(float w, float d, float height)
        {
            string key = $"HipRoof2_{w:0.0}x{d:0.0}x{height:0.0}";
            Mesh cached = LoadMesh(key);
            if (cached != null) return cached;

            float hw = w / 2f, hd = d / 2f;
            float ridge = Mathf.Max(0f, hw - hd) ;   // ridge runs along the longer side
            float ridgeZ = Mathf.Max(0f, hd - hw);
            Vector3 a = new Vector3(-hw, 0f, -hd), b = new Vector3(hw, 0f, -hd), c = new Vector3(hw, 0f, hd), e = new Vector3(-hw, 0f, hd);
            Vector3 r1 = new Vector3(-ridge, height, -ridgeZ), r2 = new Vector3(ridge, height, ridgeZ);
            var verts = new List<Vector3>();
            var tris = new List<int>();
            void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3)
            {
                int i = verts.Count;
                verts.AddRange(new[] { p0, p1, p2, p3 });
                tris.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
            }
            // front (-Z), right (+X), back (+Z), left (-X); ridge ends shared.
            if (hw >= hd)
            {
                Quad(a, b, r2, r1);
                Quad(c, e, r1, r2);
                Quad(b, c, r2, r2);
                Quad(e, a, r1, r1);
            }
            else
            {
                Quad(a, b, r1, r1);
                Quad(b, c, r2, r1);
                Quad(c, e, r2, r2);
                Quad(e, a, r1, r2);
            }
            var mesh = new Mesh { name = key };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            // Planar UVs per face, scaled in metres so the corrugation keeps the same size.
            var uv = new Vector2[verts.Count];
            for (int i = 0; i < verts.Count; i += 4)
            {
                Vector3 n = Vector3.Cross(verts[i + 1] - verts[i], verts[i + 2] - verts[i]).normalized;
                bool alongX = Mathf.Abs(n.z) >= Mathf.Abs(n.x);
                for (int k = 0; k < 4; k++)
                {
                    Vector3 v = verts[i + k];
                    uv[i + k] = alongX ? new Vector2(v.x, v.y * 1.6f + v.z) * 0.5f : new Vector2(v.z, v.y * 1.6f + v.x) * 0.5f;
                }
            }
            mesh.uv = uv;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            // Make sure each face points outwards/upwards (flip any downward one).
            Vector3[] normals = mesh.normals;
            int[] t = mesh.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 n = Vector3.Cross(verts[t[i + 1]] - verts[t[i]], verts[t[i + 2]] - verts[t[i]]);
                if (n.y < 0f) { int tmp = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = tmp; }
            }
            mesh.triangles = t;
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            return SaveMesh(mesh, key);
        }

        private static Mesh ConeMesh(string key, float radius, float height, int segments)
        {
            Mesh cached = LoadMesh(key);
            if (cached != null) return cached;
            var verts = new List<Vector3> { new Vector3(0f, height, 0f) };
            var tris = new List<int>();
            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                verts.Add(new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
                if (i > 0) { tris.Add(0); tris.Add(i + 1); tris.Add(i); }
            }
            // Underside so it is visible from below too.
            int count = verts.Count;
            for (int i = 1; i < count; i++) verts.Add(verts[i]);
            int c = verts.Count;
            verts.Add(new Vector3(0f, 0.02f, 0f));
            for (int i = 0; i < segments; i++) { tris.Add(c); tris.Add(count + i); tris.Add(count + i + 1); }
            var mesh = new Mesh { name = key };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return SaveMesh(mesh, key);
        }

        private static Mesh HillRingMesh(string key, float inner, float outer, int segments, float minH, float maxH, int seed)
        {
            Mesh cached = LoadMesh(key);
            if (cached != null) return cached;
            const int rings = 5;
            var verts = new List<Vector3>();
            var uv = new List<Vector2>();
            for (int r = 0; r <= rings; r++)
            {
                float t = r / (float)rings;
                float radius = Mathf.Lerp(inner, outer, t);
                for (int s = 0; s <= segments; s++)
                {
                    float a = s / (float)segments * Mathf.PI * 2f;
                    float n = Mathf.PerlinNoise(seed + Mathf.Cos(a) * 2.5f + 5f, seed + Mathf.Sin(a) * 2.5f + t * 1.7f);
                    float profile = Mathf.Sin(t * Mathf.PI);          // rises from the inner edge, falls at the outer edge
                    float y = r == 0 ? 0f : Mathf.Lerp(minH, maxH, n) * Mathf.Pow(profile, 0.7f);
                    if (r == rings) y *= 0.4f;
                    verts.Add(new Vector3(Mathf.Cos(a) * radius, y, Mathf.Sin(a) * radius));
                    uv.Add(new Vector2(s / (float)segments * 12f, t * 3f));
                }
            }
            var tris = new List<int>();
            int row = segments + 1;
            for (int r = 0; r < rings; r++)
                for (int s = 0; s < segments; s++)
                {
                    int i = r * row + s;
                    tris.AddRange(new[] { i, i + 1, i + row, i + 1, i + row + 1, i + row });   // faces up
                }
            var mesh = new Mesh { name = key };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return SaveMesh(mesh, key);
        }

        private static Mesh VolcanoMesh(string key, float baseRadius, float craterRadius, float height, int segments)
        {
            Mesh cached = LoadMesh(key);
            if (cached != null) return cached;
            float[] ringT = { 0f, 0.35f, 0.65f, 0.88f, 1f };
            var verts = new List<Vector3>();
            var uv = new List<Vector2>();
            foreach (float t in ringT)
            {
                float radius = Mathf.Lerp(baseRadius, craterRadius, Mathf.Pow(t, 0.8f));
                float y = height * Mathf.Pow(t, 1.25f);
                for (int s = 0; s <= segments; s++)
                {
                    float a = s / (float)segments * Mathf.PI * 2f;
                    float n = 1f + (Mathf.PerlinNoise(Mathf.Cos(a) * 3f + 9f, Mathf.Sin(a) * 3f + t * 4f) - 0.5f) * 0.12f;
                    verts.Add(new Vector3(Mathf.Cos(a) * radius * n, y, Mathf.Sin(a) * radius * n));
                    uv.Add(new Vector2(s / (float)segments * 8f, t * 4f));
                }
            }
            // Crater: a shallow dip inside the rim.
            for (int s = 0; s <= segments; s++)
            {
                float a = s / (float)segments * Mathf.PI * 2f;
                verts.Add(new Vector3(Mathf.Cos(a) * craterRadius * 0.6f, height - 12f, Mathf.Sin(a) * craterRadius * 0.6f));
                uv.Add(new Vector2(s / (float)segments * 8f, 4.5f));
            }
            var tris = new List<int>();
            int row = segments + 1;
            for (int r = 0; r < ringT.Length; r++)
                for (int s = 0; s < segments; s++)
                {
                    int i = r * row + s;
                    tris.AddRange(new[] { i, i + row, i + 1, i + 1, i + row, i + row + 1 });
                }
            var mesh = new Mesh { name = key };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return SaveMesh(mesh, key);
        }

        private static Mesh LoadMesh(string key) => AssetDatabase.LoadAssetAtPath<Mesh>($"{MeshFolder}/{key}.asset");

        private static Mesh SaveMesh(Mesh mesh, string key)
        {
            string path = $"{MeshFolder}/{key}.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        // ------------------------------------------------------------------ Lwano's home, paths, occupancy

        /// <summary>Lwano's house sits deep in the settlement: he has to find his way to the main road.</summary>
        public static readonly Vector3 LwanoHome = new Vector3(-10f, 0f, -97f);     // south of the river, on its own
        /// <summary>The family house (Papa, Maman, Omari): far side of the settlement from Lwano's place.</summary>
        public static readonly Vector3 FamilyHome = new Vector3(34f, 0f, -16f);    // where Lwano used to live
        /// <summary>Jeanbeck's house, next door to the family since childhood.</summary>
        public static readonly Vector3 JeanbeckHome = new Vector3(33.5f, 0f, -24f);
        /// <summary>Where the Goma road leaves Sake: north, past the church (end of Act I).</summary>
        public static readonly Vector3 GomaRoadExit = new Vector3(GomaRoadX, 0f, 104f);
        private const float GomaRoadX = 11f;
        private const float LwanoHomeYaw = 180f;   // front door faces north, towards the river and the town

        // Footpaths through the settlement (x, z points). Only one route reaches the main road from Lwano's gate;
        // the others are dead ends or lead elsewhere.
        private static readonly Vector2[][] PathLines =
        {
            new[] { new Vector2(28f, -16f), new Vector2(21f, -16f), new Vector2(21f, -29f), new Vector2(13f, -29f), new Vector2(13f, -22f), new Vector2(4.5f, -22f) },
            new[] { new Vector2(21f, -16f), new Vector2(21f, -3f), new Vector2(31f, -1f), new Vector2(38f, 6f) },
            new[] { new Vector2(21f, -3f), new Vector2(13f, 4f), new Vector2(13f, 14f) },
            new[] { new Vector2(13f, -29f), new Vector2(13f, -45f), new Vector2(25f, -48f) },
            new[] { new Vector2(21f, -29f), new Vector2(36f, -36f), new Vector2(44f, -30f) },
            new[] { new Vector2(28f, -16f), new Vector2(40f, -20f) },
            new[] { new Vector2(-4.5f, -40f), new Vector2(-20f, -40f), new Vector2(-20f, -12f), new Vector2(-34f, -12f) },
            new[] { new Vector2(-4.5f, 6f), new Vector2(-15f, 6f), new Vector2(-15f, 13f), new Vector2(-30f, 10f) },
            new[] { new Vector2(4.5f, 40f), new Vector2(18f, 40f), new Vector2(18f, 52f), new Vector2(34f, 50f) },
            new[] { new Vector2(27f, 51f), new Vector2(34f, 42.5f) },                                      // to Jeanbeck's door
        };

        /// <summary>The hidden footpaths through the settlement (x, z points), for placing people.</summary>
        public static IEnumerable<Vector2[]> Paths => PathLines;

        private static readonly List<Vector3> Occupied = new List<Vector3>();   // x, z, radius

        private static void Occupy(Vector3 worldPos, float radius) => Occupied.Add(new Vector3(worldPos.x, worldPos.z, radius));

        private static bool IsFree(Vector2 p, float clearance)
        {
            if (InReserved(p, clearance)) return false;
            if (GomaDistance(p.x, p.y) < 4f + clearance) return false;        // keep the hidden Goma road clear
            foreach (Vector3 o in Occupied)
                if ((new Vector2(o.x, o.y) - p).sqrMagnitude < (o.z + clearance) * (o.z + clearance)) return false;
            return true;
        }

        private static float DistanceToPaths(Vector2 p)
        {
            float best = float.MaxValue;
            foreach (Vector2[] line in PathLines)
                for (int i = 0; i < line.Length - 1; i++)
                {
                    Vector2 a = line[i], b = line[i + 1];
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, b - a) / (b - a).sqrMagnitude);
                    best = Mathf.Min(best, (a + (b - a) * t - p).magnitude);
                }
            return best;
        }

        private static void BuildPaths(Transform town, Mats m)
        {
            Transform paths = Group("Footpaths", town);
            foreach (Vector2[] line in PathLines)
                for (int i = 0; i < line.Length - 1; i++)
                {
                    Vector2 a = line[i], b = line[i + 1];
                    Vector2 mid = (a + b) / 2f;
                    float len = (b - a).magnitude + 1.6f;
                    GameObject seg = Box("Path", paths, new Vector3(mid.x, 0.008f, mid.y), new Vector3(1.8f, 0.012f, len), m.Road, false);
                    seg.transform.localRotation = Quaternion.Euler(0f, Mathf.Atan2(b.x - a.x, b.y - a.y) * Mathf.Rad2Deg, 0f);
                }
        }

        /// <summary>Moves Lwano's compound (and his spawn point, the player and the exit checkpoint) to the new home.</summary>
        private static void MoveLwanoHome()
        {
            GameObject house = GameObject.Find("House_Lwano");
            if (house == null) return;
            Vector3 delta = LwanoHome - house.transform.position;
            house.transform.SetPositionAndRotation(LwanoHome, Quaternion.Euler(0f, LwanoHomeYaw, 0f));
            if (delta.sqrMagnitude < 0.01f) return;
            foreach (string name in new[] { "SpawnPoint_LwanoHouse", "Player_Lwano", "Checkpoint_LeftHouse" })
            {
                GameObject go = GameObject.Find(name);
                if (go != null) go.transform.position += delta;
            }
        }

        // ------------------------------------------------------------------ tall grass

        private static void BuildTallGrass(Transform town, Mats m)
        {
            Transform grass = Group("Tall_Grass", town);
            Mesh clump = GrassClumpMesh();
            int placed = 0;
            for (int tries = 0; tries < 12000 && placed < 1400; tries++)
            {
                Vector2 p = new Vector2(Random.Range(-58f, 58f), Random.Range(ShoreZ - RiverWidth - 22f, 86f));
                if (Mathf.Abs(p.x) < RoadHalf + 1.8f) continue;
                if (DistanceToPaths(p) < 1.4f) continue;
                if (!IsFree(p, 0.6f)) continue;
                // Only where the ground is grassy (same pattern as the terrain's grass texture).
                if (Random.value > GrassAmount(p.x, p.y) * 1.2f + 0.08f) continue;
                int n = Random.Range(2, 6);
                for (int i = 0; i < n; i++)
                {
                    var go = new GameObject("Grass");
                    go.transform.SetParent(grass, false);
                    float gx = p.x + Random.Range(-0.9f, 0.9f), gz = p.y + Random.Range(-0.9f, 0.9f);
                    float gy = GroundY(gx, gz);
                    if (gy < -0.7f) { Object.DestroyImmediate(go); continue; }       // not under the water
                    go.transform.localPosition = new Vector3(gx, gy, gz);
                    go.transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                    float s = Random.Range(0.7f, 1.35f);
                    go.transform.localScale = new Vector3(s, s * Random.Range(0.8f, 1.3f), s);
                    go.AddComponent<MeshFilter>().sharedMesh = clump;
                    go.AddComponent<MeshRenderer>().sharedMaterial = Random.value < 0.35f ? m.GrassDry : m.GrassTall;
                    go.isStatic = true;
                }
                placed++;
            }
            CombineGrassChunks(grass);
        }

        /// <summary>One clump of tall grass blades (both sides drawn), about 1.2 m tall.</summary>
        private static Mesh GrassClumpMesh()
        {
            const string key = "GrassClump";
            Mesh cached = LoadMesh(key);
            if (cached != null) return cached;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var rnd = new System.Random(5);
            for (int i = 0; i < 9; i++)
            {
                float a = (float)(rnd.NextDouble() * Mathf.PI * 2f);
                float r = (float)rnd.NextDouble() * 0.25f;
                Vector3 basePos = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                Vector3 side = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)) * 0.045f;
                float h = 0.8f + (float)rnd.NextDouble() * 0.6f;
                Vector3 lean = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (0.15f + (float)rnd.NextDouble() * 0.3f);
                int k = verts.Count;
                verts.Add(basePos - side);
                verts.Add(basePos + side);
                verts.Add(basePos + lean + Vector3.up * h);
                tris.AddRange(new[] { k, k + 2, k + 1, k, k + 1, k + 2 });   // both faces
            }
            var mesh = new Mesh { name = key };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            // Point the normals mostly up so both sides light the same.
            var normals = new Vector3[verts.Count];
            for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.up;
            mesh.normals = normals;
            mesh.RecalculateBounds();
            return SaveMesh(mesh, key);
        }

        // ------------------------------------------------------------------ the map

        private const string MapTexturePath = "Assets/Textures/Map/Sake_Map.png";
        private static readonly Vector3 MapArea = new Vector3(-62f, -96f, 180f);    // min X, min Z, size

        /// <summary>
        /// Draws the map picture from above (bright flat light, no fog) and turns it into an old paper map,
        /// then adds the map screen (M) to the scene.
        /// </summary>
        public static void SetUpMap(GameObject player)
        {
            Texture2D map = BakeMapTexture(player);
            GameObject existing = GameObject.Find("Map_UI");
            if (existing != null) Object.DestroyImmediate(existing);
            var go = new GameObject("Map_UI");
            var ui = go.AddComponent<KivuVita.UI.MapUI>();
            var so = new SerializedObject(ui);
            so.FindProperty("input").objectReferenceValue = player != null ? player.GetComponent<KivuVita.Player.PlayerInputReader>() : null;
            so.FindProperty("player").objectReferenceValue = player != null ? player.transform : null;
            so.FindProperty("mapTexture").objectReferenceValue = map;
            so.FindProperty("worldArea").vector3Value = MapArea;
            var labels = new (string key, Vector2 pos)[]
            {
                ("map.home", new Vector2(LwanoHome.x, LwanoHome.z + 8f)),
                ("map.road", new Vector2(0f, 2f)),
                ("map.market", new Vector2(-22f, 31f)),
                ("map.church", new Vector2(0f, StreetEnd + 32f)),
                ("map.river", new Vector2(-30f, ShoreZ - 10f)),
                ("map.bridge", new Vector2(12f, ShoreZ - 6f)),
                ("map.farm", new Vector2(MaizeField.center.x, MaizeField.yMax + 4f)),
                ("map.bananas", new Vector2(BananaField.center.x, BananaField.yMax + 3f)),
                ("map.bigtree", new Vector2(BigTrees[0].x, BigTrees[0].y + 11f)),
                ("map.family", new Vector2(FamilyHome.x + 3f, FamilyHome.z + 9f)),
            };
            SerializedProperty arr = so.FindProperty("labels");
            arr.arraySize = labels.Length;
            for (int i = 0; i < labels.Length; i++)
            {
                SerializedProperty e = arr.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("key").stringValue = labels[i].key;
                e.FindPropertyRelative("world").vector2Value = labels[i].pos;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Texture2D BakeMapTexture(GameObject player)
        {
            const int size = 1024;
            EnsureFolder("Assets/Textures/Map");
            var px = new Color[size * size];

            // Paper: the ambientCG paper texture if present, otherwise generated fibres; warm, slightly stained.
            Texture2D paperTex = null;
            if (FindRealByPrefixes(new[] { "Paper" }, out Texture2D paper, out _))
            {
                var imp = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(paper)) as TextureImporter;
                if (imp != null && !imp.isReadable) { imp.isReadable = true; imp.SaveAndReimport(); }
                paperTex = paper;
            }
            Color paperTint = new Color(0.93f, 0.85f, 0.68f);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float fib = paperTex != null ? paperTex.GetPixelBilinear(x / 512f, y / 512f).grayscale / 0.87f : 0.97f + Mathf.PerlinNoise(x * 0.3f, y * 0.02f) * 0.05f;
                    float stain = Mathf.PerlinNoise(x * 0.006f + 3f, y * 0.006f + 8f);
                    px[y * size + x] = paperTint * fib * (0.92f + 0.1f * stain);
                }

            Vector2 ToPx(float wx, float wz) => new Vector2((wx - MapArea.x) / MapArea.z * size, (wz - MapArea.y) / MapArea.z * size);
            Vector2 ToWorld(int x, int y) => new Vector2(MapArea.x + (x + 0.5f) / size * MapArea.z, MapArea.y + (y + 0.5f) / size * MapArea.z);
            void Ink(int x, int y, Color c, float a)
            {
                if (x < 0 || y < 0 || x >= size || y >= size) return;
                int i = y * size + x;
                px[i] = Color.Lerp(px[i], c, a);
            }

            Color brown = new Color(0.32f, 0.22f, 0.13f), dark = new Color(0.18f, 0.12f, 0.07f), green = new Color(0.4f, 0.5f, 0.25f),
                water = new Color(0.38f, 0.5f, 0.58f), road = new Color(0.8f, 0.68f, 0.5f), red = new Color(0.65f, 0.1f, 0.06f);

            // Ground: green wash on grassy land, hachures on the rising hills, river and roads.
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    Vector2 w = ToWorld(x, y);
                    float g = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.4f, 0.65f, Noise(w.x, w.y, 0.06f, 21f)));
                    Ink(x, y, green, g * 0.12f);
                    float h = GroundHeight(w.x, w.y);
                    if (h > 1.2f && (x + y * 2) % 9 < 1) Ink(x, y, brown, Mathf.Clamp01(h / 14f) * 0.55f);
                    float d = Mathf.Abs(w.y - RiverCentreZ(w.x));
                    if (d < 4.6f) Ink(x, y, water, 0.75f);
                    else if (d < 5.4f) Ink(x, y, dark, 0.6f);
                    float r = RoadAmount(w.x, w.y);
                    if (r > 0.55f) Ink(x, y, road, 0.7f);
                    else if (r > 0.35f) Ink(x, y, brown, 0.55f);
                }

            void FillRect(Rect r, Color c, float a, bool outline)
            {
                Vector2 a0 = ToPx(r.xMin, r.yMin), a1 = ToPx(r.xMax, r.yMax);
                for (int y = Mathf.FloorToInt(a0.y); y <= Mathf.CeilToInt(a1.y); y++)
                    for (int x = Mathf.FloorToInt(a0.x); x <= Mathf.CeilToInt(a1.x); x++)
                    {
                        bool edge = x <= a0.x + 1 || x >= a1.x - 1 || y <= a0.y + 1 || y >= a1.y - 1;
                        if (outline && !edge) continue;
                        Ink(x, y, c, a);
                    }
            }
            void Circle(float wx, float wz, float radius, Color c, float a, bool ring)
            {
                Vector2 p = ToPx(wx, wz);
                float rp = radius / MapArea.z * size;
                for (int y = Mathf.FloorToInt(p.y - rp - 2); y <= p.y + rp + 2; y++)
                    for (int x = Mathf.FloorToInt(p.x - rp - 2); x <= p.x + rp + 2; x++)
                    {
                        float dd = Vector2.Distance(new Vector2(x, y), p);
                        if (ring ? Mathf.Abs(dd - rp) < 1.2f : dd <= rp) Ink(x, y, c, a);
                    }
            }

            // Fields and trees (hiding places).
            for (float x = MaizeField.xMin; x < MaizeField.xMax; x += 1.8f)
                FillRect(Rect.MinMaxRect(x, MaizeField.yMin, x + 0.4f, MaizeField.yMax), green, 0.8f, false);
            FillRect(MaizeField, dark, 0.7f, true);
            for (float x = CassavaPatch.xMin + 1f; x < CassavaPatch.xMax; x += 2f)
                for (float z = CassavaPatch.yMin + 1f; z < CassavaPatch.yMax; z += 2f) Circle(x, z, 0.4f, green, 0.9f, false);
            for (float x = BananaField.xMin + 1f; x < BananaField.xMax; x += 2.3f)
                for (float z = BananaField.yMin + 1f; z < BananaField.yMax; z += 2.1f) Circle(x, z, 0.8f, green, 0.85f, true);
            foreach (Vector2 b in BigTrees) { Circle(b.x, b.y, 8f, green, 0.35f, false); Circle(b.x, b.y, 8f, dark, 0.8f, true); }

            // Buildings: every wall block in the town, drawn as ink squares.
            var sake = GameObject.Find("Sake_Town");
            if (sake != null)
                foreach (Renderer rend in sake.GetComponentsInChildren<Renderer>())
                {
                    string n = rend.gameObject.name;
                    if (n != "Walls" && n != "Kiosk_Body" && n != "Nave" && n != "Tower") continue;
                    Bounds bb = rend.bounds;
                    FillRect(Rect.MinMaxRect(bb.min.x, bb.min.z, bb.max.x, bb.max.z), dark, 0.78f, false);
                }
            GameObject home = GameObject.Find("House_Lwano");
            if (home != null)
            {
                Bounds hb = new Bounds(home.transform.position, Vector3.zero);
                foreach (Renderer rend in home.GetComponentsInChildren<Renderer>()) if (rend.gameObject.name.StartsWith("Wall_")) hb.Encapsulate(rend.bounds);
                FillRect(Rect.MinMaxRect(hb.min.x, hb.min.z, hb.max.x, hb.max.z), dark, 0.78f, false);
                FillRect(Rect.MinMaxRect(hb.min.x - 2.5f, hb.min.z - 2.5f, hb.max.x + 2.5f, hb.max.z + 2.5f), red, 0.95f, true);
                FillRect(Rect.MinMaxRect(hb.min.x - 2.2f, hb.min.z - 2.2f, hb.max.x + 2.2f, hb.max.z + 2.2f), red, 0.95f, true);
            }
            // Bridge and church cross.
            FillRect(Rect.MinMaxRect(-RoadHalf - 0.5f, ShoreZ - RiverWidth - 1f, RoadHalf + 0.5f, ShoreZ + 1f), brown, 0.85f, false);
            FillRect(Rect.MinMaxRect(-0.5f, StreetEnd + 20f, 0.5f, StreetEnd + 28f), red, 0.9f, false);
            FillRect(Rect.MinMaxRect(-2.5f, StreetEnd + 25f, 2.5f, StreetEnd + 26f), red, 0.9f, false);

            // North arrow, frame, darkened edges.
            Vector2 n0 = new Vector2(size - 70, size - 140);
            for (int y = 0; y < 70; y++)
                for (int x = -14; x <= 14; x++)
                    if (Mathf.Abs(x) <= (70 - y) * 0.2f) Ink((int)n0.x + x, (int)n0.y + y, dark, 0.85f);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    bool frame = (x > 14 && x < 19) || (y > 14 && y < 19) || (x > size - 19 && x < size - 14) || (y > size - 19 && y < size - 14);
                    if (frame) Ink(x, y, dark, 0.8f);
                    float ex = Mathf.Abs(x / (float)size - 0.5f) * 2f, ey = Mathf.Abs(y / (float)size - 0.5f) * 2f;
                    int i = y * size + x;
                    px[i] *= 1f - Mathf.Clamp01(Mathf.Max(ex, ey) - 0.86f) / 0.14f * 0.3f;
                    px[i].a = 1f;
                }

            var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
            tex.SetPixels(px);
            tex.Apply();
            System.IO.File.WriteAllBytes(MapTexturePath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(MapTexturePath, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(MapTexturePath) as TextureImporter;
            if (importer != null)
            {
                importer.mipmapEnabled = false;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(MapTexturePath);
        }

        // ------------------------------------------------------------------ terrain: mixed natural ground

        private const string TerrainFolder = "Assets/Terrain";
        private static readonly Vector3 TerrainOrigin = new Vector3(-100f, -3f, -130f);
        private static readonly Vector3 TerrainSize = new Vector3(200f, 30f, 240f);
        private static Terrain terrain;

        private static float RiverCentreZ(float x) => ShoreZ - RiverWidth / 2f + 3f * Mathf.Sin(x / 25f);

        private static float Noise(float x, float z, float scale, float seed) => Mathf.PerlinNoise(x * scale + seed, z * scale + seed * 0.37f);

        /// <summary>World height of the ground: flat town, a river channel with soft banks, rising land beyond the town.</summary>
        private static float GroundHeight(float x, float z)
        {
            float y = 0f;
            float d = Mathf.Abs(z - RiverCentreZ(x));
            y -= 1.7f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(3.2f, 7.6f, d)));
            float r = Mathf.Max(Mathf.Max((Mathf.Abs(x) - 55f) / 40f, (z - 84f) / 22f), (-z - 104f) / 22f);
            if (r > 0f) y += 14f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(r)) * (0.6f + 0.4f * Noise(x, z, 0.03f, 7f)) * (1f - 0.7f * GomaRoad(x, z));
            // Very gentle unevenness away from the road and houses.
            if (Mathf.Abs(x) > 8f && d > 8f) y += (Noise(x, z, 0.08f, 3f) - 0.5f) * 0.12f;
            return y;
        }

        private static float RoadAmount(float x, float z)
        {
            float edge = RoadHalf + 0.2f + Noise(x, z, 0.25f, 11f) * 1.3f;
            float main = 0f;
            bool alongMain = z > ShoreZ - RiverWidth - 30f && z < StreetEnd + 10f;
            if (alongMain) main = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(edge - 1.2f, edge, Mathf.Abs(x + 0.4f * Mathf.Sin(z / 9f))));
            float market = 0f;
            if (x < -2f && x > -42f) market = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.6f, 2.6f + Noise(x, z, 0.3f, 4f), Mathf.Abs(z - 23.2f)));
            float church = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(4f, 7f, Vector2.Distance(new Vector2(x, z), new Vector2(0f, StreetEnd + 6f))));
            return Mathf.Max(main, Mathf.Max(market, church));
        }

        /// <summary>The Goma road: from the end of the main street, past the church's east side, up the hill (0-1).</summary>
        private static float GomaDistance(float x, float z)
        {
            if (z < 50f) return 999f;
            if (z < 62f) { Vector2 a = new Vector2(3f, 54f), b = new Vector2(GomaRoadX, 62f), p = new Vector2(x, z); Vector2 ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude); return Vector2.Distance(p, a + ab * t); }
            return Mathf.Abs(x - GomaCentreX(z));
        }

        private static float GomaCentreX(float z) => GomaRoadX + 0.6f * Mathf.Sin(z / 11f);

        /// <summary>A wide, gentle valley where the Goma road will climb the hill (no trench).</summary>
        private static float GomaRoad(float x, float z) => 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(3.5f, 18f, GomaDistance(x, z)));

        /// <summary>
        /// The Goma road itself: an asphalt strip on the ground, hidden (with a blocked gap in the north limit)
        /// until the objective "Leave Sake" starts; the story then switches it on.
        /// </summary>
        private static void BuildGomaRoad(Transform town)
        {
            Transform g = Group("Goma_Road", town);
            var pts = new List<Vector2> { new Vector2(0f, 50f), new Vector2(3f, 54f) };
            for (float z = 58f; z <= 110f; z += 2f) pts.Add(new Vector2(z < 62f ? Mathf.Lerp(3f, GomaRoadX, (z - 54f) / 8f) : GomaCentreX(z), z));
            var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
            float len = 0f;
            for (int i = 0; i < pts.Count; i++)
            {
                Vector2 dir = (i < pts.Count - 1 ? pts[i + 1] - pts[i] : pts[i] - pts[i - 1]).normalized;
                Vector2 side = new Vector2(dir.y, -dir.x) * 3f;
                if (i > 0) len += Vector2.Distance(pts[i], pts[i - 1]);
                foreach (int k in new[] { -1, 1 })
                {
                    Vector2 q = pts[i] + side * k;
                    verts.Add(new Vector3(q.x, GroundHeight(q.x, q.y) + 0.05f, q.y));
                    uvs.Add(new Vector2(k < 0 ? 0f : 1f, len / 6f));
                }
                if (i > 0) { int b = verts.Count - 4; tris.AddRange(new[] { b, b + 2, b + 1, b + 1, b + 2, b + 3 }); }
            }
            var mesh = new Mesh { name = "Goma_Road" };
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, "Assets/Materials/Town/Goma_Road_Mesh.asset");
            var road = new GameObject("Asphalt");
            road.transform.SetParent(g, false);
            road.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Town/Goma_Asphalt.mat");
            if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, "Assets/Materials/Town/Goma_Asphalt.mat"); }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/Road/Road04_Color.jpg");
            mat.SetTexture("_BaseMap", tex); mat.SetColor("_BaseColor", tex != null ? Color.white : new Color(0.22f, 0.22f, 0.23f)); mat.SetFloat("_Smoothness", 0.25f);
            road.AddComponent<MeshRenderer>().sharedMaterial = mat;
            road.SetActive(false);
            // While hidden: an invisible wall across the gap in the north limit.
            var gate = new GameObject("Gate");
            gate.transform.SetParent(g, false);
            gate.transform.position = new Vector3(GomaRoadX, 2f, StreetEnd + 26f);
            gate.AddComponent<BoxCollider>().size = new Vector3(6f, 4f, 1f);
        }

        /// <summary>How much tall grass / grass ground there is at a point (0-1).</summary>
        private static float GrassAmount(float x, float z)
        {
            float g = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.36f, 0.64f, Noise(x, z, 0.06f, 21f)));
            float outskirts = Mathf.Max(Mathf.InverseLerp(30f, 50f, Mathf.Abs(x)), Mathf.InverseLerp(64f, 84f, z));
            g = Mathf.Max(g, outskirts * 0.9f);
            float d = Mathf.Abs(z - RiverCentreZ(x));
            if (d > 7.6f && d < 13f) g = Mathf.Max(g, 0.7f);                    // grassy strip above the banks
            if (MaizeField.Contains(new Vector2(x, z)) || CassavaPatch.Contains(new Vector2(x, z))) g = 0.15f;   // tilled earth
            return Mathf.Clamp01(g * (1f - RoadAmount(x, z)) * (1f - Trampled(x, z)));
        }

        private static float StoneAmount(float x, float z)
        {
            float s = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.58f, 0.8f, Noise(x, z, 0.11f, 47f)));
            float d = Mathf.Abs(z - RiverCentreZ(x));
            if (d < 7.6f) s = Mathf.Max(s, 0.85f);                               // pebbly river banks and bed
            return s * (1f - RoadAmount(x, z));
        }

        /// <summary>Bare, trodden ground around houses and along the routes people walk.</summary>
        private static float Trampled(float x, float z)
        {
            var p = new Vector2(x, z);
            float t = 0f;
            foreach (Vector3 o in Occupied)
            {
                float d = (new Vector2(o.x, o.y) - p).magnitude - o.z;
                if (d < 2.5f) t = Mathf.Max(t, 1f - d / 2.5f);
            }
            float walk = DistanceToPaths(p);
            t = Mathf.Max(t, (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 2.2f + Noise(x, z, 0.4f, 9f) * 1.5f, walk))) * 0.85f);
            return Mathf.Clamp01(t);
        }

        private static void BuildTerrain(Transform town)
        {
            EnsureFolder(TerrainFolder);
            const int hRes = 257, aRes = 512;
            string dataPath = $"{TerrainFolder}/Sake_Terrain.asset";
            AssetDatabase.DeleteAsset(dataPath);
            var data = new TerrainData { heightmapResolution = hRes, alphamapResolution = aRes, baseMapResolution = 512 };
            data.size = TerrainSize;

            var heights = new float[hRes, hRes];
            for (int iz = 0; iz < hRes; iz++)
                for (int ix = 0; ix < hRes; ix++)
                {
                    float x = TerrainOrigin.x + ix / (float)(hRes - 1) * TerrainSize.x;
                    float z = TerrainOrigin.z + iz / (float)(hRes - 1) * TerrainSize.z;
                    heights[iz, ix] = Mathf.Clamp01((GroundHeight(x, z) - TerrainOrigin.y) / TerrainSize.y);
                }
            data.SetHeights(0, 0, heights);

            data.terrainLayers = new[]
            {
                Layer("Soil", new[] { "Ground", "Dirt", "Soil" }, "Ground_Soil", new Color(0.75f, 0.68f, 0.6f), 4f),
                Layer("Stones", new[] { "Rocks", "Gravel", "Pebbles" }, "Rock_Volcanic", Color.white, 3f),
                Layer("Grass", new[] { "Grass" }, "Ground_Soil", new Color(0.55f, 0.85f, 0.4f), 4f),
                Layer("Road", new[] { "Gravel", "Sand", "Ground", "Dirt" }, "Dirt_Red", new Color(0.78f, 0.72f, 0.66f), 5f),
            };

            var alpha = new float[aRes, aRes, 4];
            for (int iz = 0; iz < aRes; iz++)
                for (int ix = 0; ix < aRes; ix++)
                {
                    float x = TerrainOrigin.x + (ix + 0.5f) / aRes * TerrainSize.x;
                    float z = TerrainOrigin.z + (iz + 0.5f) / aRes * TerrainSize.z;
                    float road = RoadAmount(x, z);
                    float grass = GrassAmount(x, z);
                    float stone = StoneAmount(x, z) * (1f - grass * 0.6f);
                    float sandy = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.62f, 0.85f, Noise(x, z, 0.05f, 90f))) * 0.7f;  // dusty sand patches
                    float soil = 0.35f + Trampled(x, z) * 0.8f;
                    float rest = 1f - road;
                    float sum = soil + stone + grass + sandy + 0.0001f;
                    alpha[iz, ix, 0] = soil / sum * rest;
                    alpha[iz, ix, 1] = stone / sum * rest;
                    alpha[iz, ix, 2] = grass / sum * rest;
                    alpha[iz, ix, 3] = sandy / sum * rest + road;
                }
            AssetDatabase.CreateAsset(data, dataPath);
            data.SetAlphamaps(0, 0, alpha);
            EditorUtility.SetDirty(data);

            GameObject go = Terrain.CreateTerrainGameObject(data);
            go.name = "Ground_Terrain";
            go.transform.SetParent(town, false);
            go.transform.position = TerrainOrigin;
            go.isStatic = true;
            terrain = go.GetComponent<Terrain>();
            terrain.heightmapPixelError = 8f;      // cheaper on integrated graphics
            terrain.basemapDistance = 70f;
            terrain.drawInstanced = true;
            terrain.drawTreesAndFoliage = false;
        }

        private static TerrainLayer Layer(string name, string[] realPrefixes, string generated, Color tint, float tile)
        {
            string path = $"{TerrainFolder}/Layer_{name}.terrainlayer";
            AssetDatabase.DeleteAsset(path);
            var layer = new TerrainLayer();
            if (FindRealByPrefixes(realPrefixes, out Texture2D real, out Texture2D normal))
            {
                layer.diffuseTexture = real;
                layer.normalMapTexture = normal;
                layer.diffuseRemapMax = Color.Lerp(tint, Color.white, 0.7f);
                layer.tileSize = new Vector2(tile * 0.6f, tile * 0.6f);
            }
            else
            {
                layer.diffuseTexture = Tex(generated);
                layer.diffuseRemapMax = tint;
                layer.tileSize = new Vector2(tile, tile);
            }
            layer.diffuseRemapMin = Color.black;
            AssetDatabase.CreateAsset(layer, path);
            return layer;
        }

        private static bool FindRealByPrefixes(string[] prefixes, out Texture2D color, out Texture2D normal)
        {
            color = null; normal = null;
            if (!AssetDatabase.IsValidFolder(RealTextureRoot)) return false;
            string[] folders = AssetDatabase.GetSubFolders(RealTextureRoot);
            foreach (string prefix in prefixes)
                foreach (string folder in folders)
                {
                    string id = System.IO.Path.GetFileName(folder);
                    if (!id.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase)) continue;
                    color = AssetDatabase.LoadAssetAtPath<Texture2D>($"{folder}/{id}_Color.jpg");
                    normal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{folder}/{id}_NormalGL.jpg");
                    if (normal != null)
                    {
                        var imp = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(normal)) as TextureImporter;
                        if (imp != null && imp.textureType != TextureImporterType.NormalMap) { imp.textureType = TextureImporterType.NormalMap; imp.SaveAndReimport(); }
                    }
                    if (color != null) return true;
                }
            return false;
        }

        private static float GroundY(float x, float z) => terrain != null ? terrain.SampleHeight(new Vector3(x, 0f, z)) + terrain.transform.position.y : GroundHeight(x, z);

        /// <summary>Loose rocks on stony ground and along the river.</summary>
        private static void BuildGroundRocks(Transform town, Mats m)
        {
            Transform rocks = Group("Ground_Rocks", town);
            int placed = 0;
            for (int tries = 0; tries < 3000 && placed < 160; tries++)
            {
                float x = Random.Range(-60f, 60f), z = Random.Range(ShoreZ - RiverWidth - 25f, 80f);
                if (RoadAmount(x, z) > 0.1f || !IsFree(new Vector2(x, z), 0.8f)) continue;
                if (Random.value > StoneAmount(x, z)) continue;
                Rock(rocks, new Vector3(x, GroundY(x, z), z), Random.Range(0.25f, 1.1f), m);
                placed++;
            }
        }

        // ------------------------------------------------------------------ places to hide

        private static readonly List<Rect> Reserved = new List<Rect>();
        private static readonly Rect BananaField = Rect.MinMaxRect(39f, -2f, 49f, 24f);
        private static readonly Rect MaizeField = Rect.MinMaxRect(-49f, -54f, -30f, -32f);
        private static readonly Rect CassavaPatch = Rect.MinMaxRect(-49f, -29f, -37f, -21f);
        private static readonly Vector2[] BigTrees = { new Vector2(-38f, 50f), new Vector2(27f, -50f), new Vector2(44f, 40f) };

        private static bool InReserved(Vector2 p, float margin)
        {
            foreach (Rect r in Reserved)
                if (p.x > r.xMin - margin && p.x < r.xMax + margin && p.y > r.yMin - margin && p.y < r.yMax + margin) return true;
            return false;
        }

        private static void ReserveHidingPlaces()
        {
            Reserved.Clear();
            Reserved.Add(BananaField);
            Reserved.Add(MaizeField);
            Reserved.Add(CassavaPatch);
            Reserved.Add(Rect.MinMaxRect(-29f, -46f, -20f, -38f));    // farm hut yard
            foreach (Vector2 b in BigTrees) Occupy(new Vector3(b.x, 0f, b.y), 7f);
        }

        private static void BuildHidingPlaces(Transform town, Mats m)
        {
            Transform hide = Group("Hiding_Places", town);

            // Big, old shade trees with wide roots and a low, dense canopy.
            foreach (Vector2 b in BigTrees) BigTree(hide, new Vector3(b.x, 0f, b.y), m);

            // A banana plantation: rows of tall plants, close together.
            Transform bananas = Group("Banana_Plantation", hide);
            for (float x = BananaField.xMin + 1f; x < BananaField.xMax; x += 2.3f)
                for (float z = BananaField.yMin + 1f; z < BananaField.yMax; z += 2.1f)
                    if (Random.value < 0.9f) BananaPlant(bananas, new Vector3(x + Random.Range(-0.4f, 0.4f), 0f, z + Random.Range(-0.4f, 0.4f)), m, Random.Range(1.15f, 1.5f));

            // A maize field (rows of tall stalks you can crouch in), a cassava patch, a fence and a farm hut.
            Transform farm = Group("Farm", hide);
            Mesh row = MaizeRowMesh();
            for (float x = MaizeField.xMin + 0.6f; x < MaizeField.xMax; x += 0.9f)
            {
                var go = new GameObject("Maize_Row");
                go.transform.SetParent(farm, false);
                go.transform.localPosition = new Vector3(x, 0f, MaizeField.yMin + 0.5f);
                go.transform.localScale = new Vector3(1f, Random.Range(0.9f, 1.1f), (MaizeField.height - 1f) / 20f);
                go.AddComponent<MeshFilter>().sharedMesh = row;
                go.AddComponent<MeshRenderer>().sharedMaterial = m.Maize;
                go.isStatic = true;
            }
            Mesh cassava = CassavaMesh();
            for (float x = CassavaPatch.xMin + 0.7f; x < CassavaPatch.xMax; x += 1.3f)
                for (float z = CassavaPatch.yMin + 0.7f; z < CassavaPatch.yMax; z += 1.3f)
                {
                    var go = new GameObject("Cassava");
                    go.transform.SetParent(farm, false);
                    go.transform.localPosition = new Vector3(x + Random.Range(-0.2f, 0.2f), 0f, z + Random.Range(-0.2f, 0.2f));
                    go.transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                    go.transform.localScale = Vector3.one * Random.Range(0.8f, 1.2f);
                    go.AddComponent<MeshFilter>().sharedMesh = cassava;
                    go.AddComponent<MeshRenderer>().sharedMaterial = m.Banana;
                    go.isStatic = true;
                }
            // Fence posts around the maize, with a gap on the east side.
            Rect f = MaizeField;
            for (float x = f.xMin; x <= f.xMax; x += 2.5f)
            {
                Box("Fence_Post", farm, new Vector3(x, 0.6f, f.yMin - 0.6f), new Vector3(0.1f, 1.2f, 0.1f), m.Trunk, false);
                Box("Fence_Post", farm, new Vector3(x, 0.6f, f.yMax + 0.6f), new Vector3(0.1f, 1.2f, 0.1f), m.Trunk, false);
            }
            for (float z = f.yMin; z <= f.yMax; z += 2.5f)
                Box("Fence_Post", farm, new Vector3(f.xMin - 0.6f, 0.6f, z), new Vector3(0.1f, 1.2f, 0.1f), m.Trunk, false);
            Box("Fence_Rail_S", farm, new Vector3(f.center.x, 0.9f, f.yMin - 0.6f), new Vector3(f.width, 0.05f, 0.05f), m.Trunk, false);
            Box("Fence_Rail_N", farm, new Vector3(f.center.x, 0.9f, f.yMax + 0.6f), new Vector3(f.width, 0.05f, 0.05f), m.Trunk, false);
            Box("Fence_Rail_W", farm, new Vector3(f.xMin - 0.6f, 0.9f, f.center.y), new Vector3(0.05f, 0.05f, f.height), m.Trunk, false);
            WoodShack("Farm_Hut", farm, new Vector3(-24f, 0f, -42f), -90f, m);
            Box("Hoe_Handle", farm, new Vector3(-22.5f, 0.6f, -39.5f), new Vector3(0.04f, 1.2f, 0.04f), m.Wood, false).transform.localRotation = Quaternion.Euler(0f, 0f, 20f);
            Cylinder("Water_Drum", farm, new Vector3(-22.6f, 0.45f, -45f), new Vector3(0.6f, 0.45f, 0.6f), m.Fabric[1]);
        }

        private static void BigTree(Transform parent, Vector3 pos, Mats m)
        {
            if (PlaceTree("Ficus", parent, pos, 1f, 0.003f)) return;
            Transform root = Group("Big_Tree", parent);
            root.localPosition = pos;
            Cylinder("Trunk", root, new Vector3(0f, 3.5f, 0f), new Vector3(2.2f, 3.5f, 2.2f), m.Trunk);
            for (int i = 0; i < 6; i++)
            {
                GameObject rootFin = Box("Root", root, Vector3.zero, new Vector3(0.35f, 1.1f, 3f), m.Trunk);
                rootFin.transform.localRotation = Quaternion.Euler(-14f, i * 60f + Random.Range(-10f, 10f), 0f);
                rootFin.transform.localPosition = rootFin.transform.localRotation * new Vector3(0f, 0.35f, 1.6f);
            }
            for (int i = 0; i < 4; i++)
            {
                GameObject branch = Cylinder("Branch", root, Vector3.zero, new Vector3(0.7f, 2.6f, 0.7f), m.Trunk);
                branch.transform.localRotation = Quaternion.Euler(50f, i * 90f + 30f, 0f);
                branch.transform.localPosition = new Vector3(0f, 6.8f, 0f) + branch.transform.localRotation * new Vector3(0f, 2f, 0f);
                Object.DestroyImmediate(branch.GetComponent<Collider>());
            }
            for (int i = 0; i < 7; i++)
            {
                float a = i / 7f * Mathf.PI * 2f;
                float r = i == 0 ? 0f : 4.5f;
                Sphere("Canopy", root, new Vector3(Mathf.Cos(a) * r, 9f + Random.Range(-0.8f, 1.2f), Mathf.Sin(a) * r),
                    new Vector3(Random.Range(7f, 9f), Random.Range(4f, 5.5f), Random.Range(7f, 9f)), i % 2 == 0 ? m.LeavesDark : m.Leaves);
            }
        }

        /// <summary>A row of 20 maize stalks, one metre apart, each with leaves; drawn from both sides.</summary>
        private static Mesh MaizeRowMesh()
        {
            const string key = "MaizeRow";
            Mesh cached = LoadMesh(key);
            if (cached != null) return cached;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var rnd = new System.Random(11);
            void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                int k = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c);
                tris.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 1 });
            }
            for (int i = 0; i < 20; i++)
            {
                Vector3 p = new Vector3((float)(rnd.NextDouble() - 0.5) * 0.2f, 0f, i + (float)rnd.NextDouble() * 0.3f);
                float h = 1.9f + (float)rnd.NextDouble() * 0.6f;
                Vector3 s1 = new Vector3(0.03f, 0f, 0f), s2 = new Vector3(0f, 0f, 0.03f);
                Tri(p - s1, p + s1, p + Vector3.up * h);
                Tri(p - s2, p + s2, p + Vector3.up * h);
                for (int l = 0; l < 6; l++)
                {
                    float y = 0.5f + l * (h - 0.6f) / 6f;
                    float a = (float)(rnd.NextDouble() * Mathf.PI * 2f);
                    Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    Vector3 side = new Vector3(-dir.z, 0f, dir.x) * 0.05f;
                    Vector3 basePt = p + Vector3.up * y;
                    Vector3 mid = basePt + dir * 0.45f + Vector3.up * 0.2f;
                    Vector3 tip = basePt + dir * 0.9f - Vector3.up * 0.1f;
                    Tri(basePt - side, basePt + side, mid);
                    Tri(mid - side, mid + side, tip);
                }
            }
            var mesh = new Mesh { name = key };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            var normals = new Vector3[verts.Count];
            for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.up;
            mesh.normals = normals;
            mesh.RecalculateBounds();
            return SaveMesh(mesh, key);
        }

        /// <summary>A cassava bush: thin stems with star-shaped leaf clusters, about 1.3 m tall.</summary>
        private static Mesh CassavaMesh()
        {
            const string key = "Cassava";
            Mesh cached = LoadMesh(key);
            if (cached != null) return cached;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var rnd = new System.Random(17);
            void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                int k = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c);
                tris.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 1 });
            }
            for (int s = 0; s < 4; s++)
            {
                Vector3 top = new Vector3((float)(rnd.NextDouble() - 0.5) * 0.5f, 1.0f + (float)rnd.NextDouble() * 0.4f, (float)(rnd.NextDouble() - 0.5) * 0.5f);
                Tri(new Vector3(-0.02f, 0f, 0f), new Vector3(0.02f, 0f, 0f), top);
                for (int l = 0; l < 7; l++)
                {
                    float a = l / 7f * Mathf.PI * 2f;
                    Vector3 dir = new Vector3(Mathf.Cos(a), -0.25f, Mathf.Sin(a));
                    Vector3 side = new Vector3(-dir.z, 0f, dir.x) * 0.06f;
                    Tri(top - side, top + side, top + dir * 0.35f);
                }
            }
            var mesh = new Mesh { name = key };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            var normals = new Vector3[verts.Count];
            for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.up;
            mesh.normals = normals;
            mesh.RecalculateBounds();
            return SaveMesh(mesh, key);
        }

        // ------------------------------------------------------------------ grass in light chunks

        /// <summary>Merges grass clumps into one mesh per 12 m square, so hundreds of clumps cost a few draw calls.</summary>
        private static void CombineGrassChunks(Transform grassRoot)
        {
            var cells = new Dictionary<Vector2Int, (List<CombineInstance> green, List<CombineInstance> dry)>();
            Material greenMat = null, dryMat = null;
            foreach (MeshRenderer r in grassRoot.GetComponentsInChildren<MeshRenderer>())
            {
                var key = new Vector2Int(Mathf.FloorToInt(r.transform.position.x / 12f), Mathf.FloorToInt(r.transform.position.z / 12f));
                if (!cells.TryGetValue(key, out var lists)) cells[key] = lists = (new List<CombineInstance>(), new List<CombineInstance>());
                var ci = new CombineInstance { mesh = r.GetComponent<MeshFilter>().sharedMesh, transform = r.transform.localToWorldMatrix };
                if (r.sharedMaterial.name.Contains("Dry")) { lists.dry.Add(ci); dryMat = r.sharedMaterial; }
                else { lists.green.Add(ci); greenMat = r.sharedMaterial; }
            }
            for (int i = grassRoot.childCount - 1; i >= 0; i--) Object.DestroyImmediate(grassRoot.GetChild(i).gameObject);
            foreach (var cell in cells)
            {
                foreach (var (list, mat, tag) in new[] { (cell.Value.green, greenMat, "G"), (cell.Value.dry, dryMat, "D") })
                {
                    if (list.Count == 0) continue;
                    string key = $"GrassChunk_{cell.Key.x}_{cell.Key.y}_{tag}";
                    var mesh = new Mesh { name = key, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                    mesh.CombineMeshes(list.ToArray(), true, true);
                    var go = new GameObject("Grass_Chunk");
                    go.transform.SetParent(grassRoot, false);
                    go.AddComponent<MeshFilter>().sharedMesh = SaveMesh(mesh, key);
                    go.AddComponent<MeshRenderer>().sharedMaterial = mat;
                    go.isStatic = true;
                }
            }
        }

        // ------------------------------------------------------------------ murals, produce, forest backdrop

        private static Material[] muralMats;

        /// <summary>Hand-painted shop fronts (Assets/Textures/Murals): salon, pharmacie, alimentation, cabine, restaurant...</summary>
        private static Material[] MuralMaterials()
        {
            var list = new List<Material>();
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Textures/Murals" }))
            {
                string texPath = AssetDatabase.GUIDToAssetPath(guid);
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
                if (tex == null) continue;
                Material mat = M(System.IO.Path.GetFileNameWithoutExtension(texPath), Color.white, 0.1f, tex, 1f);
                list.Add(mat);
            }
            return list.ToArray();
        }

        /// <summary>Paints the whole front wall of a building with a mural (local -Z face at frontZ).</summary>
        private static bool Mural(Transform t, float frontZ, float w, float h)
        {
            if (muralMats == null || muralMats.Length == 0) return false;
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "Mural";
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(t, false);
            go.transform.localPosition = new Vector3(0f, h / 2f, frontZ - 0.015f);
            go.transform.localScale = new Vector3(w - 0.02f, h - 0.02f, 1f);
            go.GetComponent<Renderer>().sharedMaterial = muralMats[Random.Range(0, muralMats.Length)];
            go.isStatic = true;
            return true;
        }

        /// <summary>A heap of produce: one squashed sphere per pile, coloured like the goods.</summary>
        private static void ProducePile(Transform parent, Vector3 pos, Mats m)
        {
            Material mat = m.Pick(m.Produce);
            Sphere("Produce", parent, pos + new Vector3(0f, 0.06f, 0f), new Vector3(Random.Range(0.3f, 0.5f), Random.Range(0.12f, 0.2f), Random.Range(0.25f, 0.4f)), mat);
            for (int i = 0; i < 3; i++)
                Sphere("Produce_Top", parent, pos + new Vector3(Random.Range(-0.12f, 0.12f), 0.15f, Random.Range(-0.1f, 0.1f)), Vector3.one * Random.Range(0.08f, 0.12f), mat);
        }

        /// <summary>Women selling on the ground: a cloth, piles of produce, basins, a sack.</summary>
        private static void GroundSeller(Transform parent, Vector3 pos, float yaw, Mats m)
        {
            Transform t = Group("Ground_Seller", parent);
            t.localPosition = pos;
            t.localRotation = Quaternion.Euler(0f, yaw, 0f);
            Box("Cloth", t, new Vector3(0f, 0.01f, 0f), new Vector3(1.6f, 0.01f, 1.1f), m.Pick(m.Fabric), false);
            for (int i = 0; i < 4; i++) ProducePile(t, new Vector3(-0.55f + i * 0.37f, 0.01f, Random.Range(-0.2f, 0.2f)), m);
            Cylinder("Basin", t, new Vector3(0.95f, 0.1f, 0.3f), new Vector3(0.55f, 0.1f, 0.55f), m.Pick(m.Fabric));
            if (Random.value < 0.6f) Box("Sack", t, new Vector3(-1f, 0.3f, 0.45f), new Vector3(0.45f, 0.6f, 0.35f), m.Band);
            if (Random.value < 0.5f) Cylinder("Bucket", t, new Vector3(0.9f, 0.18f, -0.4f), new Vector3(0.3f, 0.18f, 0.3f), m.Pick(m.Fabric));
        }

        /// <summary>A forest-covered ridge photo all around the horizon, behind the near hills.</summary>
        private static void BuildForestBackdrop(Transform town)
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/Backdrop/Backdrop006.png");
            if (tex == null) return;
            var imp = AssetImporter.GetAtPath("Assets/Textures/Backdrop/Backdrop006.png") as TextureImporter;
            if (imp != null && (!imp.alphaIsTransparency || imp.wrapMode != TextureWrapMode.Clamp))
            {
                imp.alphaIsTransparency = true;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.SaveAndReimport();
            }
            Material mat = M("Forest_Backdrop", new Color(0.8f, 0.85f, 0.8f), 0.02f, tex, 1f);
            mat.SetFloat("_AlphaClip", 1f);
            mat.SetFloat("_Cutoff", 0.45f);
            mat.EnableKeyword("_ALPHATEST_ON");
            mat.SetFloat("_Cull", 0f);
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            EditorUtility.SetDirty(mat);

            Transform ring = Group("Forest_Backdrop", town);
            const int count = 12;
            const float radius = 255f;
            float width = 2f * Mathf.PI * radius / count * 1.08f;
            float height = width / 6f;
            for (int i = 0; i < count; i++)
            {
                float a = (i + 0.5f) / count * Mathf.PI * 2f;
                Vector3 dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                q.name = "Backdrop";
                Object.DestroyImmediate(q.GetComponent<Collider>());
                q.transform.SetParent(ring, false);
                q.transform.localPosition = new Vector3(0f, 0f, 20f) + dir * radius + Vector3.up * (height / 2f + 4f);
                q.transform.localRotation = Quaternion.LookRotation(dir);
                q.transform.localScale = new Vector3(i % 2 == 0 ? width : -width, height, 1f);
                var r = q.GetComponent<Renderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                q.isStatic = true;
            }
        }

        // ------------------------------------------------------------------ modelled houses (Blender)

        private static GameObject[] shackModels;

        /// <summary>Detailed plank houses exported from Blender (Assets/Models/Buildings/Shack_*.fbx), if present.</summary>
        private static GameObject[] LoadShackModels()
        {
            var list = new List<GameObject>();
            foreach (string guid in AssetDatabase.FindAssets("Shack_ t:Model", new[] { "Assets/Models/Buildings" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var imp = AssetImporter.GetAtPath(path) as ModelImporter;
                if (imp != null && (imp.importAnimation || imp.animationType != ModelImporterAnimationType.None || imp.addCollider))
                {
                    imp.importAnimation = false;
                    imp.animationType = ModelImporterAnimationType.None;
                    imp.addCollider = false;
                    imp.SaveAndReimport();
                }
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go != null) list.Add(go);
            }
            return list.ToArray();
        }

        /// <summary>
        /// Puts a modelled plank house on the lot: its own materials swapped for the town's (random plank tint and
        /// roof), a box collider from its COL helper, and a simple low-detail copy shown from far away (LOD).
        /// </summary>
        private static bool PlaceShackModel(Transform t, Mats m, out float w, out float d)
        {
            w = d = 0f;
            if (shackModels == null || shackModels.Length == 0) return false;
            GameObject model = shackModels[Random.Range(0, shackModels.Length)];
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model, t);
            // Keep the model's own import rotation/scale (Blender Z-up -> Unity Y-up is stored on the root).
            Quaternion baseRot = model.transform.localRotation;
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = baseRot;
            inst.transform.localScale = model.transform.localScale;

            // Make sure the door faces the street (local -Z of the lot).
            Transform door = FindChild(inst.transform, "Door");
            Renderer doorR = door != null ? door.GetComponent<Renderer>() : null;
            if (doorR != null && t.InverseTransformPoint(doorR.bounds.center).z > 0.5f)
                inst.transform.localRotation = Quaternion.Euler(0f, 180f, 0f) * baseRot;

            Material planks = m.Pick(m.Planks), trim = m.Pick(m.Planks);
            Material roof = Random.value < 0.6f ? m.Roofs[1] : Random.value < 0.6f ? m.Roofs[0] : m.Pick(m.Roofs);
            var lod0 = new List<Renderer>();
            Bounds colBounds = default;
            bool hasCol = false;
            foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (r.gameObject.name == "COL")
                {
                    colBounds = r.bounds;
                    hasCol = true;
                    r.enabled = false;
                    continue;
                }
                Material[] mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    string n = mats[i] != null ? mats[i].name : "";
                    mats[i] = n.StartsWith("Planks") ? planks : n.StartsWith("Trim") ? trim : n.StartsWith("Roof") ? roof
                        : n.StartsWith("Stone") ? m.Rock : n.StartsWith("Dark") ? m.Glass : planks;
                }
                r.sharedMaterials = mats;
                r.gameObject.isStatic = true;
                lod0.Add(r);
            }
            if (!hasCol) colBounds = lod0.Count > 0 ? lod0[0].bounds : new Bounds(t.position, Vector3.one);
            Vector3 c = t.InverseTransformPoint(colBounds.center);
            Vector3 size = t.InverseTransformVector(colBounds.size);
            size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
            BoxCollider col = t.gameObject.AddComponent<BoxCollider>();
            col.center = c;
            col.size = size;
            w = size.x; d = size.z;

            // Far-away version: one box and a plain roof, same materials.
            Transform far = Group("LOD1", t);
            GameObject box = WBox("Walls_Far", far, new Vector3(c.x, size.y / 2f, c.z), new Vector3(size.x, size.y, size.z), planks, false);
            GableRoof(far, new Vector3(c.x, size.y, c.z), size.x + 0.6f, size.z + 0.7f, 0.9f, roof);
            var lod1 = new List<Renderer>(far.GetComponentsInChildren<Renderer>());
            LODGroup group = t.gameObject.AddComponent<LODGroup>();
            group.SetLODs(new[]
            {
                new LOD(0.09f, lod0.ToArray()),
                new LOD(0.012f, lod1.ToArray()),
            });
            group.RecalculateBounds();
            return true;
        }

        private static Transform FindChild(Transform root, string name)
        {
            foreach (Transform c in root.GetComponentsInChildren<Transform>(true))
                if (c.name == name) return c;
            return null;
        }

        // ------------------------------------------------------------------ modelled trees (Blender)

        private const string VegFolder = "Assets/Models/Vegetation";
        private const string TreeTexFolder = "Assets/Textures/Trees";
        private static Dictionary<string, List<GameObject>> treeModels;

        private static readonly string[] LeafTextures =
            { "Leaves_Broad", "Leaves_Ficus", "Leaves_Eucalyptus", "Banana_Leaf", "Banana_Leaf_B", "Banana_Leaf_Dead", "Palm_Frond" };

        /// <summary>Texture import settings, materials and material remaps for the tree models; then groups them by kind.</summary>
        private static void LoadTreeModels()
        {
            treeModels = new Dictionary<string, List<GameObject>>();
            if (!AssetDatabase.IsValidFolder(VegFolder)) return;
            string matFolder = "Assets/Materials/Trees";
            if (!AssetDatabase.IsValidFolder(matFolder))
            {
                if (!AssetDatabase.IsValidFolder("Assets/Materials")) AssetDatabase.CreateFolder("Assets", "Materials");
                AssetDatabase.CreateFolder("Assets/Materials", "Trees");
            }

            var mats = new Dictionary<string, Material>();
            Material Make(string name)
            {
                string path = $"{matFolder}/{name}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null)
                {
                    mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                    AssetDatabase.CreateAsset(mat, path);
                }
                bool leaf = System.Array.IndexOf(LeafTextures, name) >= 0;
                Texture2D tex = TreeTexture(name, leaf, false);
                Texture2D nrm = TreeTexture(name + "_N", false, true);
                mat.SetTexture("_BaseMap", tex);
                Color c = name == "Banana_Fruit" ? new Color(0.26f, 0.42f, 0.1f) : name == "Banana_Bud" ? new Color(0.3f, 0.06f, 0.13f) : Color.white;
                mat.SetColor("_BaseColor", c);
                mat.SetFloat("_Smoothness", leaf ? 0.22f : name.StartsWith("Banana_F") ? 0.35f : 0.08f);
                mat.SetFloat("_Metallic", 0f);
                if (nrm != null)
                {
                    mat.SetTexture("_BumpMap", nrm);
                    mat.SetFloat("_BumpScale", 1f);
                    mat.EnableKeyword("_NORMALMAP");
                }
                if (leaf)
                {
                    mat.SetFloat("_AlphaClip", 1f);
                    mat.SetFloat("_Cutoff", 0.45f);
                    mat.EnableKeyword("_ALPHATEST_ON");
                    mat.SetFloat("_Cull", 0f);                 // both sides
                    mat.doubleSidedGI = true;
                    mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
                    mat.SetOverrideTag("RenderType", "TransparentCutout");
                }
                EditorUtility.SetDirty(mat);
                return mat;
            }

            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { VegFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var imp = AssetImporter.GetAtPath(path) as ModelImporter;
                if (imp == null) continue;
                bool changed = false;
                if (imp.importAnimation || imp.animationType != ModelImporterAnimationType.None)
                {
                    imp.importAnimation = false; imp.animationType = ModelImporterAnimationType.None; changed = true;
                }
                if (imp.importNormals != ModelImporterNormals.Import) { imp.importNormals = ModelImporterNormals.Import; changed = true; }
                foreach (var src in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    if (!(src is Material sm)) continue;
                    if (!mats.TryGetValue(sm.name, out Material target)) mats[sm.name] = target = Make(sm.name);
                    var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), sm.name);
                    if (!imp.GetExternalObjectMap().TryGetValue(id, out Object cur) || cur != target)
                    {
                        imp.AddRemap(id, target); changed = true;
                    }
                }
                if (changed) imp.SaveAndReimport();
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go == null) continue;
                string kind = go.name.Split('_')[0];        // Mango, Ficus, Eucalyptus, Shrub, Palm, Banana
                if (!treeModels.TryGetValue(kind, out var list)) treeModels[kind] = list = new List<GameObject>();
                list.Add(go);
            }
            AssetDatabase.SaveAssets();
        }

        /// <summary>Loads a tree texture, fixing its import settings (alpha coverage mipmaps for leaves, normal maps).</summary>
        private static Texture2D TreeTexture(string name, bool leaf, bool normal)
        {
            string path = $"{TreeTexFolder}/{name}.png";
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) return null;
            bool changed = false;
            if (normal && imp.textureType != TextureImporterType.NormalMap) { imp.textureType = TextureImporterType.NormalMap; changed = true; }
            if (leaf && (!imp.alphaIsTransparency || !imp.mipMapsPreserveCoverage))
            {
                imp.alphaIsTransparency = true;
                imp.mipMapsPreserveCoverage = true;            // crowns stay full at a distance
                imp.alphaTestReferenceValue = 0.45f;
                changed = true;
            }
            if (!leaf && !normal && imp.wrapMode != TextureWrapMode.Repeat) { imp.wrapMode = TextureWrapMode.Repeat; changed = true; }
            if (leaf && imp.wrapMode != TextureWrapMode.Clamp) { imp.wrapMode = TextureWrapMode.Clamp; changed = true; }
            if (imp.maxTextureSize != 1024) { imp.maxTextureSize = 1024; changed = true; }
            if (changed) imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>
        /// Places a random tree model of the given kind on the ground at pos: random turn, collider on the trunk from its
        /// COL helper, and a LOD group that drops it when it gets tiny on screen. False when no model of that kind exists.
        /// </summary>
        private static bool PlaceTree(string kind, Transform parent, Vector3 pos, float scale = 1f, float cull = 0.008f)
        {
            if (treeModels == null || !treeModels.TryGetValue(kind, out var list) || list.Count == 0) return false;
            GameObject model = list[Random.Range(0, list.Count)];
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
            Transform t = inst.transform;
            float y = Mathf.Max(pos.y, GroundHeight(pos.x, pos.z)) - 0.05f;
            t.localPosition = new Vector3(pos.x, y, pos.z);
            t.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * model.transform.localRotation;
            t.localScale = model.transform.localScale * scale * Random.Range(0.9f, 1.1f);

            var renderers = new List<Renderer>();
            foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (r.gameObject.name.EndsWith("_COL") || r.gameObject.name == "COL")
                {
                    // Trunk collider: a capsule the size of the helper cylinder.
                    Bounds b = r.bounds;
                    var cap = inst.AddComponent<CapsuleCollider>();
                    Vector3 lc = t.InverseTransformPoint(b.center);
                    float sx = Mathf.Abs(t.lossyScale.x);
                    cap.center = lc;
                    cap.radius = Mathf.Max(0.05f, b.extents.x / sx);
                    cap.height = b.size.y / Mathf.Abs(t.lossyScale.y);
                    cap.direction = 1;
                    r.enabled = false;
                    r.gameObject.SetActive(false);
                    continue;
                }
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                renderers.Add(r);
            }
            foreach (Transform c in inst.GetComponentsInChildren<Transform>(true)) c.gameObject.isStatic = true;
            var lod = inst.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(cull, renderers.ToArray()) });
            lod.RecalculateBounds();
            return true;
        }

        // ------------------------------------------------------------------ small helpers

        private static void Rock(Transform parent, Vector3 pos, float s, Mats m)
        {
            GameObject r = Sphere("Rock", parent, pos + new Vector3(0f, s * 0.25f, 0f), new Vector3(s * 1.3f, s * 0.7f, s), m.Rock);
            r.transform.localRotation = Quaternion.Euler(Random.Range(-15f, 15f), Random.Range(0f, 360f), Random.Range(-15f, 15f));
        }

        private static Transform Group(string name, Transform parent)
        {
            Transform t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.gameObject.isStatic = true;
            return t;
        }

        private static GameObject Box(string name, Transform parent, Vector3 pos, Vector3 size, Material mat,
            bool collider = true, bool isStatic = true, bool visible = true)
            => Primitive(PrimitiveType.Cube, name, parent, pos, size, mat, collider, isStatic, visible);

        private static GameObject Sphere(string name, Transform parent, Vector3 pos, Vector3 size, Material mat)
            => Primitive(PrimitiveType.Sphere, name, parent, pos, size, mat, false, true, true);

        private static GameObject Cylinder(string name, Transform parent, Vector3 pos, Vector3 size, Material mat)
            => Primitive(PrimitiveType.Cylinder, name, parent, pos, size, mat, true, true, true);

        private static GameObject Primitive(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 size, Material mat,
            bool collider, bool isStatic, bool visible)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            if (!visible)
            {
                Object.DestroyImmediate(go.GetComponent<MeshRenderer>());
                Object.DestroyImmediate(go.GetComponent<MeshFilter>());
            }
            else if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            go.isStatic = isStatic;
            return go;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}

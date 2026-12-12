using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using KivuVita.Dialogue;
using KivuVita.Items;
using KivuVita.NPC;
using KivuVita.Story;

namespace KivuVita.EditorTools
{
    /// <summary>
    /// Menu: KivuVita > 11. Set Up Story (Act I evening). Adds the story systems to the open scene (objectives,
    /// dialogue, the evening director), gives the family and Jeanbeck their conversations, creates Omari's bracelet,
    /// and places the zones: family yard, Lwano's house. Run it after 10. Add NPCs (the town rebuild runs it too).
    /// </summary>
    public static class StorySetup
    {
        [MenuItem("KivuVita/11. Set Up Story (Act I evening)", priority = 11)]
        public static void SetUpFromMenu()
        {
            if (Application.isPlaying) { EditorUtility.DisplayDialog("Story", "Stop play mode first.", "OK"); return; }
            string report = SetUpOpenScene();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            EditorUtility.DisplayDialog("Story", report, "OK");
        }

        public static string SetUpOpenScene()
        {
            GameObject story = GameObject.Find("Story");
            if (story != null) Object.DestroyImmediate(story);
            story = new GameObject("Story");
            story.AddComponent<ObjectiveManager>();
            story.AddComponent<DialogueRunner>();
            story.AddComponent<ActOneEvening>();
            story.AddComponent<ActOneNight>();

            MakeBracelet();
            int bridges = WoodBridges();
            Debug.Log("[KivuVita] " + ClearBridgeEnds());
            Debug.Log("[KivuVita] " + MoveBananasHome());
            Debug.Log("[KivuVita] " + HidingGrass());
            Debug.Log("[KivuVita] " + MontageSetup.BuildEndOfActOne());
            if (bridges > 0) Debug.Log($"[KivuVita] Wooden bridge: {bridges}");

            int talkers = 0;
            // E on them outside the scenes: a line in passing (the scenes themselves start by walking up).
            talkers += Give("Omari", "omari", "seen:act1_omari?act1_omari_after", "act1_omari_before");
            talkers += Give("Jeanbeck", "jeanbeck", "seen:act1_omari?act1_jeanbeck_after", "act1_jeanbeck_before");
            talkers += Give("Papa", "papa", "seen:act1_yard?act1_papa_after");
            talkers += Give("Maman", "maman", "seen:act1_yard?act1_maman_after");

            // Scene: walking into the family yard (Maman, then Papa). Lwano is placed between them.
            Vector3 home = SakeTownBuilder.FamilyHome, jb = SakeTownBuilder.JeanbeckHome;
            ObjectiveZone yard = Zone(story.transform, "Zone_Family_Yard", home + new Vector3(-3.5f, 1.5f, 1f), new Vector3(8f, 4f, 9f),
                 "find_family", "", "act1_yard");
            yard.PlacePlayer(home + new Vector3(-3.3f, 0f, -0.4f), home + new Vector3(-1.5f, 0f, -0.6f));
            // Scene: Omari and Jeanbeck in front of Jeanbeck's house.
            // Scene: inside Jeanbeck's house, as soon as Lwano steps through the curtain.
            ObjectiveZone boys = Zone(story.transform, "Zone_Omari_Jeanbeck", jb + new Vector3(2.4f, 1.2f, 0f), new Vector3(4.2f, 2.4f, 4.8f),
                 "join_omari", "", "act1_omari");
            boys.PlacePlayer(jb + new Vector3(1.0f, 0.05f, 0.1f), jb + new Vector3(2.5f, 0f, 0.05f));
            // Back inside his own house: time for bed.
            GameObject lwanoHouse = GameObject.Find("House_Lwano");
            if (lwanoHouse != null)
            {
                Transform bed = Furnish(lwanoHouse.transform);
                if (bed != null && bed.GetComponent<BedSleep>() == null) bed.gameObject.AddComponent<BedSleep>();
                if (lwanoHouse.GetComponent<KivuVita.UI.HouseLabels>() == null) lwanoHouse.AddComponent<KivuVita.UI.HouseLabels>();
                Zone(story.transform, "Zone_Lwano_Home", lwanoHouse.transform.TransformPoint(new Vector3(0f, 1.5f, 0f)), new Vector3(5f, 3f, 5f),
                     "go_home", "objective:sleep@Bed_Lwano", null);
            }

            // The night: back at the family yard at 2 a.m. (Papa and Maman panic, Omari is taken).
            Zone(story.transform, "Zone_Family_Night", home + new Vector3(-3.5f, 1.5f, 1f), new Vector3(10f, 4f, 11f),
                 "reach_family", "event:family_arrive", null);       // ActOneNight plays the whole scene

            // The end of Act I: the Goma road, past the church.
            Vector3 exit = SakeTownBuilder.GomaRoadExit;
            if (Physics.Raycast(exit + Vector3.up * 60f, Vector3.down, out RaycastHit hit, 120f)) exit = hit.point;
            Zone(story.transform, "Exit_Goma", exit + Vector3.up * 1.5f, new Vector3(10f, 4f, 6f), "leave_sake", "", "act1_exit");

            return $"Story systems added. {talkers} characters can hold a conversation.\n\n" +
                   "New game: 18:00, objective \"Go to your family's house\". Walking into the yard plays the scene with Maman and Papa; " +
                   "walking up to Jeanbeck's house plays the scene with Omari and Jeanbeck (the bracelet). Then \"Go back home\".\n\n" +
                   "Hold Tab to see the objective marker. M = map (red circle).";
        }

        // ------------------------------------------------------------------ Lwano's room

        /// <summary>
        /// Real furniture in Lwano's house instead of plain blocks: a wooden bed with mattress, pillow and a wax-print
        /// blanket, a chair with a backrest and a table on legs. Returns the bed (Bed_Lwano), where L puts him to sleep.
        /// </summary>
        private static Transform Furnish(Transform house)
        {
            Material M(string n, Color fallback)
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Materials/Town/{n}.mat");
                if (m != null) return m;
                m = new Material(Shader.Find("Universal Render Pipeline/Lit")); m.color = fallback;
                AssetDatabase.CreateAsset(m, $"Assets/Materials/Town/{n}.mat");      // saved, so the scene keeps it
                return m;
            }
            Material wood = M("Wood_Weathered", new Color(0.45f, 0.3f, 0.2f)), dark = M("Planks_Dark", new Color(0.3f, 0.2f, 0.14f));
            Material sheet = M("Paint_White", new Color(0.9f, 0.9f, 0.86f)), wax = M("Fabric_Orange", new Color(0.85f, 0.45f, 0.15f)), wax2 = M("Fabric_Blue", new Color(0.2f, 0.35f, 0.7f));

            // Where the old blocks stood.
            Vector3 bedAt = new Vector3(2.3f, 0f, 1.6f), chairAt = new Vector3(-2.2f, 0f, 1.0f), tableAt = new Vector3(-2.2f, 0f, 1.8f);
            foreach (string old in new[] { "Bed", "Bed_Lwano", "Stool", "Chair", "Table" })
            {
                Transform t = house.Find(old);
                if (t == null) continue;
                if (old == "Bed" || old == "Bed_Lwano") bedAt = new Vector3(t.localPosition.x, 0f, t.localPosition.z);
                if (old == "Stool" || old == "Chair") chairAt = new Vector3(t.localPosition.x, 0f, t.localPosition.z);
                if (old == "Table") tableAt = new Vector3(t.localPosition.x, 0f, t.localPosition.z);
                Object.DestroyImmediate(t.gameObject);
            }

            // Bed: 1 x 2 m, along the house's Z. Its own materials (the town's paint colours change with every rebuild).
            Material bedWood = BedMat("Bed_Wood", new Color(0.62f, 0.5f, 0.4f), "Wood075", 0.12f);
            Material bedDark = BedMat("Bed_Wood_Dark", new Color(0.34f, 0.26f, 0.2f), "Wood075", 0.1f);
            Material foam = BedMat("Bed_Mattress", new Color(0.3f, 0.33f, 0.38f), null, 0.05f);
            Material cotton = BedMat("Bed_Sheet", new Color(0.8f, 0.79f, 0.76f), null, 0.04f);
            Material cloth = BedMat("Bed_Blanket", new Color(0.4f, 0.09f, 0.08f), null, 0.04f);
            Material cloth2 = BedMat("Bed_Blanket_Fold", new Color(0.12f, 0.11f, 0.11f), null, 0.04f);
            var bed = new GameObject("Bed_Lwano").transform;
            bed.SetParent(house, false); bed.localPosition = bedAt; bed.localRotation = Quaternion.identity;
            var col = bed.gameObject.AddComponent<BoxCollider>(); col.center = new Vector3(0f, 0.25f, 0f); col.size = new Vector3(1.05f, 0.5f, 2.05f);
            foreach (float x in new[] { -0.46f, 0.46f }) foreach (float z in new[] { -0.96f, 0.96f })
                Part(bed, "Leg", new Vector3(x, 0.15f, z), new Vector3(0.08f, 0.3f, 0.08f), bedDark);
            Part(bed, "Rail_L", new Vector3(-0.48f, 0.27f, 0f), new Vector3(0.05f, 0.1f, 2f), bedWood);
            Part(bed, "Rail_R", new Vector3(0.48f, 0.27f, 0f), new Vector3(0.05f, 0.1f, 2f), bedWood);
            for (int i = 0; i < 7; i++) Part(bed, "Slat", new Vector3(0f, 0.3f, -0.84f + i * 0.28f), new Vector3(0.92f, 0.02f, 0.09f), bedDark);
            Part(bed, "Headboard", new Vector3(0f, 0.5f, 0.99f), new Vector3(1.02f, 0.5f, 0.04f), bedWood);
            Part(bed, "Headboard_Top", new Vector3(0f, 0.76f, 0.99f), new Vector3(1.06f, 0.04f, 0.06f), bedDark);
            Part(bed, "Footboard", new Vector3(0f, 0.34f, -0.99f), new Vector3(1.02f, 0.18f, 0.04f), bedWood);
            Part(bed, "Mattress", new Vector3(0f, 0.37f, 0f), new Vector3(0.9f, 0.13f, 1.9f), foam);
            Part(bed, "Sheet", new Vector3(0f, 0.437f, 0.05f), new Vector3(0.91f, 0.006f, 1.8f), cotton);
            Part(bed, "Pillow", new Vector3(0f, 0.48f, 0.72f), new Vector3(0.55f, 0.08f, 0.3f), cotton);
            Part(bed, "Blanket", new Vector3(0f, 0.448f, -0.4f), new Vector3(0.93f, 0.02f, 1.05f), cloth);
            Part(bed, "Blanket_Hang", new Vector3(0.47f, 0.37f, -0.4f), new Vector3(0.015f, 0.16f, 1.05f), cloth);
            Part(bed, "Blanket_Fold", new Vector3(0f, 0.465f, 0.14f), new Vector3(0.93f, 0.035f, 0.16f), cloth2);

            // Chair with a backrest, facing the table.
            var chair = new GameObject("Chair").transform;
            chair.SetParent(house, false); chair.localPosition = chairAt; chair.localRotation = Quaternion.identity;
            var cc = chair.gameObject.AddComponent<BoxCollider>(); cc.center = new Vector3(0f, 0.45f, 0f); cc.size = new Vector3(0.45f, 0.9f, 0.45f);
            foreach (float x in new[] { -0.18f, 0.18f }) foreach (float z in new[] { -0.18f, 0.18f })
                Part(chair, "Leg", new Vector3(x, 0.22f, z), new Vector3(0.04f, 0.44f, 0.04f), dark);
            Part(chair, "Seat", new Vector3(0f, 0.46f, 0f), new Vector3(0.44f, 0.04f, 0.44f), wood);
            Part(chair, "Back", new Vector3(0f, 0.72f, -0.2f), new Vector3(0.44f, 0.46f, 0.04f), wood);

            // Table on four legs.
            var table = new GameObject("Table").transform;
            table.SetParent(house, false); table.localPosition = tableAt; table.localRotation = Quaternion.identity;
            var tc = table.gameObject.AddComponent<BoxCollider>(); tc.center = new Vector3(0f, 0.38f, 0f); tc.size = new Vector3(1f, 0.76f, 0.6f);
            Part(table, "Top", new Vector3(0f, 0.74f, 0f), new Vector3(1f, 0.04f, 0.6f), wood);
            foreach (float x in new[] { -0.45f, 0.45f }) foreach (float z in new[] { -0.25f, 0.25f })
                Part(table, "Leg", new Vector3(x, 0.36f, z), new Vector3(0.05f, 0.72f, 0.05f), dark);
            // The old radio on the table (the night scene is filmed on it).
            var radio = new GameObject("Radio_Lwano").transform;
            radio.SetParent(table, false); radio.localPosition = new Vector3(0.22f, 0.76f, 0.05f); radio.localRotation = Quaternion.Euler(0f, 160f, 0f);
            Material black = M("Window_Dark", new Color(0.06f, 0.06f, 0.06f)), dial = M("Sign_Yellow", new Color(0.95f, 0.8f, 0.3f));
            Part(radio, "Body", new Vector3(0f, 0.08f, 0f), new Vector3(0.3f, 0.16f, 0.1f), dark);
            Part(radio, "Speaker", new Vector3(-0.06f, 0.08f, 0.051f), new Vector3(0.13f, 0.12f, 0.005f), black);
            Part(radio, "Dial", new Vector3(0.09f, 0.1f, 0.051f), new Vector3(0.08f, 0.04f, 0.005f), dial);
            Part(radio, "Knob", new Vector3(0.09f, 0.04f, 0.055f), new Vector3(0.03f, 0.03f, 0.02f), black);
            var ant = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Object.DestroyImmediate(ant.GetComponent<Collider>());
            ant.name = "Antenna"; ant.transform.SetParent(radio, false); ant.transform.localPosition = new Vector3(0.12f, 0.33f, -0.02f);
            ant.transform.localRotation = Quaternion.Euler(0f, 0f, -18f); ant.transform.localScale = new Vector3(0.006f, 0.18f, 0.006f);
            ant.GetComponent<Renderer>().sharedMaterial = black;
            return bed;
        }

        /// <summary>A material that belongs to one piece of furniture: created once, its colour reset every time.</summary>
        private static Material BedMat(string name, Color color, string woodSet, float smooth)
        {
            string path = $"Assets/Materials/Town/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            Texture2D tex = woodSet != null ? AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Textures/AmbientCG/{woodSet}/{woodSet}_Color.jpg") : null;
            Texture2D nrm = woodSet != null ? AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Textures/AmbientCG/{woodSet}/{woodSet}_NormalGL.jpg") : null;
            m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", color);
            if (nrm != null) { m.SetTexture("_BumpMap", nrm); m.EnableKeyword("_NORMALMAP"); }
            m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", 0f);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>
        /// The river bridge in wood: plank deck on two beams, posts and rails, log pilings. The old concrete pieces
        /// keep their colliders (you still walk on the same deck) but are no longer drawn.
        /// </summary>
        public static int WoodBridges()
        {
            int n = 0;
            Material plank = BedMat("Bridge_Planks", new Color(0.7f, 0.6f, 0.5f), "Wood075", 0.1f);
            Material beam = BedMat("Bridge_Beams", new Color(0.36f, 0.28f, 0.22f), "Wood075", 0.08f);
            // Collect the bridges first: rebuilding destroys objects that a live list would still visit.
            var bridges = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(t => t != null && t.name == "Bridge" && t.Find("Deck") != null).ToList();
            foreach (Transform b in bridges)
            {
                if (b == null) continue;
                Transform old = b.Find("Wood"); if (old != null) Object.DestroyImmediate(old.gameObject);
                Transform deck = b.Find("Deck");
                float w = deck.localScale.x, len = deck.localScale.z, top = deck.localPosition.y + deck.localScale.y / 2f;
                foreach (Transform c in b) { var r = c.GetComponent<MeshRenderer>(); if (r != null) r.enabled = false; }
                var wood = new GameObject("Wood").transform; wood.SetParent(b, false);
                var rnd = new System.Random(7);
                float F() => (float)rnd.NextDouble() - 0.5f;
                // Planks across, a little uneven, small gaps.
                int count = Mathf.RoundToInt(len / 0.3f);
                for (int i = 0; i < count; i++)
                {
                    float z = -len / 2f + 0.15f + i * (len - 0.3f) / Mathf.Max(1, count - 1);
                    var p = Cube(wood, "Plank", new Vector3(F() * 0.06f, top - 0.04f + F() * 0.012f, z), new Vector3(w - Mathf.Abs(F()) * 0.25f, 0.06f, 0.26f), plank);
                    p.localRotation = Quaternion.Euler(F() * 1.2f, F() * 1.5f, F() * 0.8f);
                }
                // Beams under the planks.
                foreach (float x in new[] { -w / 2f + 0.45f, w / 2f - 0.45f })
                    Cube(wood, "Beam", new Vector3(x, top - 0.22f, 0f), new Vector3(0.28f, 0.3f, len + 0.4f), beam);
                // Posts and two rails each side.
                foreach (float s in new[] { -1f, 1f })
                {
                    float x = s * (w / 2f - 0.08f);
                    for (float z = -len / 2f + 0.1f; z <= len / 2f; z += 1.8f)
                        Cube(wood, "Post", new Vector3(x, top + 0.5f, z), new Vector3(0.12f, 1.05f, 0.12f), beam);
                    Cube(wood, "Rail_Top", new Vector3(x, top + 0.98f, 0f), new Vector3(0.09f, 0.09f, len), plank);
                    Cube(wood, "Rail_Mid", new Vector3(x, top + 0.52f, 0f), new Vector3(0.06f, 0.07f, len), plank);
                }
                // Log pilings where the piers were.
                foreach (Transform c in b)
                {
                    if (!c.name.StartsWith("Pier")) continue;
                    foreach (float dz in new[] { -0.35f, 0.35f })
                    {
                        var log = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                        Object.DestroyImmediate(log.GetComponent<Collider>());
                        log.name = "Piling"; log.transform.SetParent(wood, false);
                        log.transform.localPosition = new Vector3(c.localPosition.x, top - 1.4f, c.localPosition.z + dz);
                        log.transform.localScale = new Vector3(0.3f, 1.25f, 0.3f);
                        log.GetComponent<Renderer>().sharedMaterial = beam; log.isStatic = true;
                    }
                }
                n++;
            }
            return n;
        }

        private static Transform Cube(Transform parent, string name, Vector3 pos, Vector3 size, Material m)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = name; g.transform.SetParent(parent, false); g.transform.localPosition = pos; g.transform.localScale = size;
            Object.DestroyImmediate(g.GetComponent<Collider>());
            g.GetComponent<Renderer>().sharedMaterial = m; g.isStatic = true;
            return g.transform;
        }

        /// <summary>
        /// The banana plantation moves next to Lwano's house: the first free spot around it (checked against
        /// houses and walls), each plant set on the ground there. Its old place becomes the tall-grass hiding spot.
        /// </summary>
        public static string MoveBananasHome()
        {
            Transform field = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(t => t.name == "Banana_Plantation");
            if (field == null) return "No banana plantation.";
            Vector3 home = SakeTownBuilder.LwanoHome;
            if (field.childCount == 0) return "Banana plantation is empty.";
            Bounds b = new Bounds(field.GetChild(0).position, Vector3.zero);
            foreach (Transform c in field) b.Encapsulate(c.position);
            if (Vector3.Distance(new Vector3(b.center.x, 0f, b.center.z), home) < 30f) return "Bananas already next to Lwano's house.";
            Physics.SyncTransforms();
            Terrain terrain = Terrain.activeTerrain;
            Vector3 size = b.size + new Vector3(2f, 0f, 2f);
            Vector3[] offsets = { new Vector3(-15f, 0f, 0f), new Vector3(15f, 0f, 0f), new Vector3(-15f, 0f, 9f), new Vector3(15f, 0f, 9f), new Vector3(-15f, 0f, -9f), new Vector3(15f, 0f, -9f),
                                  new Vector3(0f, 0f, 16f), new Vector3(-22f, 0f, 0f), new Vector3(22f, 0f, 0f), new Vector3(-22f, 0f, 12f), new Vector3(22f, 0f, 12f) };
            foreach (bool turn in new[] { false, true })
                foreach (Vector3 off in offsets)
                {
                    Vector3 c = home + off;
                    Vector3 half = turn ? new Vector3(size.z, 3f, size.x) / 2f : new Vector3(size.x, 3f, size.z) / 2f;
                    float gy = terrain != null ? terrain.SampleHeight(c) + terrain.transform.position.y : 0f;
                    bool blocked = Physics.OverlapBox(new Vector3(c.x, gy + 2f, c.z), half, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)
                        .Any(col => !(col is TerrainCollider) && !col.transform.IsChildOf(field));
                    if (blocked) continue;
                    if (c.z - half.z < -116f || Mathf.Abs(c.x) > 58f) continue;      // inside the town limits
                    foreach (Transform plant in field)
                    {
                        Vector3 rel = plant.position - b.center; rel.y = 0f;
                        if (turn) rel = new Vector3(rel.z, 0f, -rel.x);
                        Vector3 p = c + rel;
                        p.y = terrain != null ? terrain.SampleHeight(p) + terrain.transform.position.y : 0f;
                        plant.position = p;
                    }
                    EditorUtility.SetDirty(field.gameObject);
                    return $"Banana plantation moved next to Lwano's house ({c.x:0}, {c.z:0}).";
                }
            return "No free spot for the bananas next to Lwano's house: left where they were.";
        }

        /// <summary>Thick tall grass where the opening is filmed (and where Lwano comes back after the letter).</summary>
        public static string HidingGrass()
        {
            GameObject old = GameObject.Find("Hiding_Grass"); if (old != null) Object.DestroyImmediate(old);
            Mesh clump = AssetDatabase.FindAssets("GrassClump t:Mesh").Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<Mesh>).FirstOrDefault(m => m != null);
            Material green = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Town/Grass_Tall.mat");
            Material dry = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Town/Grass_Tall_Dry.mat") ?? green;
            if (clump == null || green == null) return "No tall grass mesh: run KivuVita > 6 once.";
            var root = new GameObject("Hiding_Grass").transform;
            Terrain terrain = Terrain.activeTerrain;
            Vector3 c = KivuVita.Story.ColdOpen.HidePoint;
            var rnd = new System.Random(44);
            int n = 0;
            for (int i = 0; i < 260; i++)
            {
                float a = (float)(rnd.NextDouble() * Mathf.PI * 2f), r = Mathf.Sqrt((float)rnd.NextDouble()) * 7.5f;
                Vector3 p = c + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r * 1.4f);
                p.y = terrain != null ? terrain.SampleHeight(p) + terrain.transform.position.y : 0f;
                var g = new GameObject("Grass");
                g.transform.SetParent(root, false);
                g.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, (float)rnd.NextDouble() * 360f, 0f));
                float s = 1.3f + (float)rnd.NextDouble() * 0.6f;                 // taller than town grass: hides a crouched man
                g.transform.localScale = new Vector3(s, s * (1f + (float)rnd.NextDouble() * 0.3f), s);
                g.AddComponent<MeshFilter>().sharedMesh = clump;
                g.AddComponent<MeshRenderer>().sharedMaterial = rnd.NextDouble() < 0.3 ? dry : green;
                g.isStatic = true;
                n++;
            }
            return $"Tall grass hiding place: {n} clumps.";
        }

        /// <summary>
        /// One house only: the one standing most squarely in line with the road just past the end of the bridge
        /// (it made the road look blocked). The first version switched off every house near the bridge: those
        /// are switched back on here. Story houses and the church are never touched.
        /// </summary>
        public static string ClearBridgeEnds()
        {
            Transform bridge = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(t => t.name == "Bridge" && t.Find("Deck") != null);
            if (bridge == null) return "No bridge.";
            Transform deck = bridge.Find("Deck");
            Vector3 c = deck.position; float halfLen = deck.lossyScale.z / 2f, halfW = deck.lossyScale.x / 2f + 1.2f;
            string[] keep = { "House_Family", "House_Lwano", "House_Jeanbeck", "Church" };
            Transform town = GameObject.Find("Sake_Town")?.transform;
            if (town == null) return "No town.";
            int restored = 0;
            Transform best = null; float bestScore = float.MaxValue;
            foreach (Transform group in town)
                foreach (Transform h in group)
                {
                    if (keep.Any(k => h.name.StartsWith(k)) || h == bridge || bridge.IsChildOf(h) || h.name.EndsWith("__replaced")) continue;
                    if (h.name.EndsWith("__off_bridge")) h.name = h.name.Replace("__off_bridge", "");
                    var rs = h.GetComponentsInChildren<Renderer>(true);
                    if (rs.Length == 0) continue;
                    Bounds b = rs[0].bounds; foreach (Renderer r in rs) b.Encapsulate(r.bounds);
                    if (b.size.y < 2f || b.size.x > 16f || b.size.z > 16f || b.size.x < 2.5f || b.size.z < 2.5f) continue;
                    string ln = h.name.ToLowerInvariant();
                    if (new[] { "pole", "line", "lamp", "sign", "tree", "wall", "fence", "bridge", "canoe", "palm", "banana" }.Any(ln.Contains)) continue;
                    float zNear = Mathf.Max(b.min.z - (c.z + halfLen), (c.z - halfLen) - b.max.z);
                    bool nearBridge = zNear > -0.5f && zNear < 30f && Mathf.Abs(b.center.x - c.x) < 25f;
                    if (nearBridge && !h.gameObject.activeSelf) { h.gameObject.SetActive(true); restored++; }   // undo the first version
                    bool onLine = b.max.x > c.x - halfW && b.min.x < c.x + halfW;
                    if (!nearBridge || !onLine) continue;
                    float score = zNear + Mathf.Abs(b.center.x - c.x) * 2f;          // closest to the end of the bridge and to the road's centre line
                    if (score < bestScore) { bestScore = score; best = h; }
                }
            if (best == null) return $"Houses put back: {restored}. Nothing stands in line with the bridge.";
            best.gameObject.SetActive(false);
            best.name += "__off_bridge";
            return $"Houses put back: {restored}. Removed one house in line with the bridge: {best.name.Replace("__off_bridge", "")}.";
        }

        private static void Part(Transform parent, string name, Vector3 pos, Vector3 size, Material m)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = name; g.transform.SetParent(parent, false); g.transform.localPosition = pos; g.transform.localScale = size;
            Object.DestroyImmediate(g.GetComponent<Collider>());
            g.GetComponent<Renderer>().sharedMaterial = m;
            g.isStatic = true;
        }

        private static int Give(string who, string speaker, params string[] dialogues)
        {
            // By component, not GameObject.Find: the character models have children with the same name.
            StoryCharacter c = Object.FindObjectsByType<StoryCharacter>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(x => x.name == who);
            if (c == null) return 0;
            c.SetDialogues(speaker, dialogues);
            EditorUtility.SetDirty(c);
            return 1;
        }

        private static ObjectiveZone Zone(Transform parent, string name, Vector3 centre, Vector3 size, string objective, string run, string dialogue)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = centre;
            BoxCollider b = go.AddComponent<BoxCollider>();
            b.isTrigger = true;
            b.size = size;
            ObjectiveZone z = go.AddComponent<ObjectiveZone>();
            z.Setup(objective, true, run, dialogue);
            return z;
        }

        private static void MakeBracelet()
        {
            const string path = "Assets/Resources/Items/Item_omari_bracelet.asset";
            if (AssetDatabase.LoadAssetAtPath<ItemDefinition>(path) != null) return;
            var item = ScriptableObject.CreateInstance<ItemDefinition>();
            item.id = "omari_bracelet";
            item.nameKey = "item.omari_bracelet.name";
            item.descriptionKey = "item.omari_bracelet.desc";
            item.maxStack = 1;
            item.placeholderColor = new Color(0.35f, 0.22f, 0.12f);
            item.placeholderSize = new Vector3(0.07f, 0.01f, 0.07f);
            AssetDatabase.CreateAsset(item, path);
            AssetDatabase.SaveAssets();
        }
    }
}

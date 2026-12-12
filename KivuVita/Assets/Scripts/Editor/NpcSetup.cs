using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using KivuVita.NPC;

namespace KivuVita.EditorTools
{
    /// <summary>
    /// Menu: KivuVita > 10. Add NPCs. Imports the people made in Blender (Assets/Models/Characters/NPC), bakes the
    /// walkable area (NavMesh), and puts them in Sake: Papa and Maman in the family yard, Omari and Jeanbeck
    /// chatting in front of Jeanbeck's house, and townsfolk on the road, at the market, the church and the paths.
    /// Safe to run again (the town rebuild runs it too).
    /// </summary>
    public static class NpcSetup
    {
        private const string Folder = "Assets/Models/Characters/NPC";
        private const string LwanoController = "Assets/Models/Characters/Lwano/Lwano.controller";
        private const string NpcControllerPath = Folder + "/NPC.controller";

        private static readonly string[] Townsfolk = { "Man_A", "Man_B", "Man_C", "Man_D", "Woman_A", "Woman_B", "Woman_C", "Woman_D" };
        private static readonly string[] TownLines = { "talk.town.1", "talk.town.2", "talk.town.3", "talk.town.4", "talk.town.5", "talk.town.6" };
        private static readonly Color[] Pagne =
        {
            new Color(1f, 0.82f, 0.35f), new Color(1f, 0.55f, 0.3f), new Color(0.85f, 0.3f, 0.28f), new Color(0.45f, 0.6f, 1f),
            new Color(0.45f, 0.85f, 0.5f), new Color(0.75f, 0.5f, 0.95f), new Color(1f, 1f, 1f), new Color(0.6f, 0.6f, 0.6f),
        };

        [MenuItem("KivuVita/10. Add NPCs", priority = 10)]
        public static void AddFromMenu()
        {
            if (Application.isPlaying)
            {
                EditorUtility.DisplayDialog("NPCs", "Stop play mode first.", "OK");
                return;
            }
            string report = AddToOpenScene();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            EditorUtility.DisplayDialog("NPCs", report, "OK");
        }

        public static string AddToOpenScene()
        {
            Dictionary<string, GameObject> models = LoadModels();
            if (models.Count == 0) return "No NPC models yet. Run build_npcs.py in Blender first (it writes " + Folder + ").";
            AnimatorController controller = BuildController();
            if (controller == null) return "Lwano.controller is missing: run KivuVita > 4 (animations) first.";
            ReadLocomotionSpeeds(controller);

            GameObject old = GameObject.Find("NPCs");
            if (old != null) Object.DestroyImmediate(old);
            string nav = BakeNavMesh();

            var root = new GameObject("NPCs");
            NpcPopulation pop = root.AddComponent<NpcPopulation>();
            var crowd = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Audio/Events" })
                .Select(g => AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(c => c != null && c.name.StartsWith("Crowd")).ToArray();
            var pso = new SerializedObject(pop);
            SerializedProperty ps = pso.FindProperty("panicSounds");
            ps.arraySize = crowd.Length;
            for (int i = 0; i < crowd.Length; i++) ps.GetArrayElementAtIndex(i).objectReferenceValue = crowd[i];
            pso.ApplyModifiedPropertiesWithoutUndo();

            Random.State saved = Random.state;
            Random.InitState(2024);
            int count = 0;
            try
            {
                count += PlaceFamily(root.transform, models, controller);
                count += PlaceTownsfolk(root.transform, models, controller);
            }
            finally { Random.state = saved; }

            string combat = CombatSetup.SetUpOpenScene();
            return $"{count} people placed in Sake. {nav}\n{combat.Split('\n')[0]}\n\nPapa and Maman are in the family yard (north-east, see the map), " +
                   "Omari and Jeanbeck in front of Jeanbeck's house.\nE = talk. F10 = alarm (everyone runs), Shift+F10 = calm down.";
        }

        // ------------------------------------------------------------------ people

        private static int PlaceFamily(Transform root, Dictionary<string, GameObject> models, AnimatorController ctrl)
        {
            Transform fam = new GameObject("Family").transform;
            fam.SetParent(root, false);
            Vector3 home = SakeTownBuilder.FamilyHome, jb = SakeTownBuilder.JeanbeckHome;
            int n = 0;
            GameObject papa = Story("Papa", fam, models, ctrl, home + new Vector3(-1.4f, 0f, 1.4f), 270f, "npc.papa", "talk.papa.1", "talk.papa.2");
            GameObject maman = Story("Maman", fam, models, ctrl, home + new Vector3(-1.7f, 0f, -2.7f), 250f, "npc.maman", "talk.maman.1", "talk.maman.2");
            // Inside Jeanbeck's house (front wall at x = jb.x, the room runs east).
            GameObject omari = Story("Omari", fam, models, ctrl, jb + new Vector3(2.7f, 0f, 1.0f), 200f, "npc.omari", "talk.omari.1", "talk.omari.2");
            GameObject jean = Story("Jeanbeck", fam, models, ctrl, jb + new Vector3(2.3f, 0f, -0.9f), 340f, "npc.jeanbeck", "talk.jeanbeck.1", "talk.jeanbeck.2");
            if (papa != null) { Tint(papa, Color.white, new Color(0.55f, 0.55f, 0.55f), Color.white); n++; }   // grey hair
            if (maman != null) { Tint(maman, new Color(1f, 0.72f, 0.3f), Color.white, Color.white); n++; }
            if (omari != null) n++;
            if (jean != null) n++;
            if (omari != null && jean != null)
            {
                SetField(omari.GetComponent<NpcAgent>(), "faceTarget", jean.transform);
                SetField(jean.GetComponent<NpcAgent>(), "faceTarget", omari.transform);
            }
            return n;
        }

        private static GameObject Story(string who, Transform parent, Dictionary<string, GameObject> models, AnimatorController ctrl,
                                        Vector3 pos, float yaw, string nameKey, params string[] lines)
        {
            if (!models.TryGetValue(who, out GameObject model)) return null;
            GameObject go = MakeNpc(who, model, ctrl, pos, yaw, parent, NpcRole.Story, 0f, false, false);
            go.AddComponent<StoryCharacter>().Setup(nameKey, lines, false);
            return go;
        }

        private static int PlaceTownsfolk(Transform root, Dictionary<string, GameObject> models, AnimatorController ctrl)
        {
            Transform town = new GameObject("Townsfolk").transform;
            town.SetParent(root, false);
            var pool = Townsfolk.Where(models.ContainsKey).ToList();
            if (pool.Count == 0) return 0;
            int n = 0;
            GameObject Person(Vector3 p, float yaw, NpcRole role, float radius)
            {
                if (!GroundSpot(p, out p)) return null;
                string m = pool[Random.Range(0, pool.Count)];
                GameObject go = MakeNpc($"{m}_{n:000}", models[m], ctrl, p, yaw, town, role, radius, true, Random.value < 0.75f);
                go.AddComponent<StoryCharacter>().Setup("", TownLines, true);
                Color hair = Random.value < 0.2f ? new Color(0.5f, 0.5f, 0.5f) : Color.white;
                Tint(go, Pagne[Random.Range(0, Pagne.Length)], hair, Random.value < 0.5f ? Color.white : new Color(0.4f, 0.35f, 0.3f));
                n++;
                return go;
            }
            void Pair(Vector3 s)
            {
                float yaw = Random.Range(0f, 360f);
                Vector3 off = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 0.65f;
                GameObject a = Person(s - off, yaw, NpcRole.Idler, 0f);
                GameObject b = Person(s + off, yaw + 180f, NpcRole.Idler, 0f);
                if (a == null || b == null) return;
                SetField(a.GetComponent<NpcAgent>(), "faceTarget", b.transform);
                SetField(b.GetComponent<NpcAgent>(), "faceTarget", a.transform);
            }
            List<Vector2[]> paths = SakeTownBuilder.Paths.ToList();
            Vector3 OnPath()
            {
                Vector2[] line = paths[Random.Range(0, paths.Count)];
                int i = Random.Range(0, line.Length - 1);
                Vector2 q = Vector2.Lerp(line[i], line[i + 1], Random.value);
                return new Vector3(q.x, 0f, q.y);
            }
            float church = 56f + 3f;

            // 18 walking up and down the main road.
            for (int i = 0; i < 18; i++)
                Person(new Vector3(Random.Range(-2.4f, 2.4f), 0f, Mathf.Lerp(-52f, 52f, (i + Random.value) / 18f)), Random.Range(0f, 360f), NpcRole.Wanderer, 25f);
            // Market: 8 sellers in a ring at the stalls, 10 shoppers.
            for (int i = 0; i < 8; i++)
            {
                float a = i / 8f * Mathf.PI * 2f;
                Vector3 p = new Vector3(-22f + Mathf.Cos(a) * Random.Range(5f, 7f), 0f, 23f + Mathf.Sin(a) * Random.Range(5f, 7f));
                Person(p, Mathf.Atan2(-22f - p.x, 23f - p.z) * Mathf.Rad2Deg, NpcRole.Vendor, 0f);   // facing the middle
            }
            for (int i = 0; i < 10; i++)
                Person(new Vector3(-22f + Random.Range(-4f, 4f), 0f, 23f + Random.Range(-4f, 4f)), Random.Range(0f, 360f), NpcRole.Wanderer, 9f);
            // 14 walking the footpaths between the houses.
            for (int i = 0; i < 14; i++) Person(OnPath(), Random.Range(0f, 360f), NpcRole.Wanderer, 14f);
            // 12 pairs chatting: on the paths, at the roadside and at the church.
            for (int i = 0; i < 6; i++) Pair(OnPath());
            for (int i = 0; i < 4; i++) Pair(new Vector3((Random.value < 0.5f ? -1f : 1f) * 3.8f, 0f, Random.Range(-50f, 50f)));
            Pair(new Vector3(-3f, 0f, church)); Pair(new Vector3(3f, 0f, church));
            // 20 people in front of their houses, looking out.
            var lots = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)
                .Where(t => (t.name.StartsWith("Shack_") || t.name.StartsWith("House_") || t.name.StartsWith("Stone_") || t.name.StartsWith("Building_"))
                            && t.name != "House_Family" && t.name != "House_Jeanbeck" && t.name != "House_Lwano" && !t.name.Contains("Farm"))
                .OrderBy(_ => Random.value).Take(20).ToList();
            foreach (Transform lot in lots)
                Person(lot.position - lot.forward * 1.3f + lot.right * Random.Range(-1f, 1f), lot.eulerAngles.y + 180f, NpcRole.Idler, 0f);
            // 6 more around the church.
            for (int i = 0; i < 6; i++)
                Person(new Vector3(Random.Range(-6f, 6f), 0f, church + Random.Range(-1f, 2f)), Random.Range(-30f, 30f) + 180f, i < 3 ? NpcRole.Idler : NpcRole.Wanderer, 8f);
            return n;
        }

        /// <summary>The walkable ground at (x, z): never a roof, wall top or stall.</summary>
        private static bool GroundSpot(Vector3 p, out Vector3 result)
        {
            Terrain t = Terrain.activeTerrain;
            float ground = t != null ? t.SampleHeight(p) + t.transform.position.y : 0f;
            result = new Vector3(p.x, ground, p.z);
            for (int i = 0; i < 6; i++)
            {
                Vector3 q = result + (i == 0 ? Vector3.zero : new Vector3(Random.Range(-2f, 2f), 0f, Random.Range(-2f, 2f)));
                if (NavMesh.SamplePosition(q + Vector3.up * 0.3f, out NavMeshHit hit, 1.5f, NavMesh.AllAreas) && hit.position.y < ground + 0.6f)
                {
                    result = hit.position; return true;
                }
            }
            return false;
        }

        private static GameObject MakeNpc(string name, GameObject model, AnimatorController ctrl, Vector3 pos, float yaw, Transform parent,
                                          NpcRole role, float wanderRadius, bool reactsToAlarm, bool goesInside)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            GroundSpot(pos, out pos);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));

            var body = (GameObject)PrefabUtility.InstantiatePrefab(model, go.transform);
            body.transform.localPosition = Vector3.zero;
            body.transform.localRotation = Quaternion.identity;
            Animator anim = body.GetComponent<Animator>();
            if (anim == null) anim = body.AddComponent<Animator>();
            anim.runtimeAnimatorController = ctrl;
            anim.applyRootMotion = false;
            bool story = role == NpcRole.Story;
            anim.cullingMode = story ? AnimatorCullingMode.CullUpdateTransforms : AnimatorCullingMode.CullCompletely;
            body.AddComponent<NpcLook>();
            var renderers = new List<Renderer>();
            foreach (SkinnedMeshRenderer r in body.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                r.updateWhenOffscreen = false;
                bool small = r.name.Contains("eyebrow") || r.name.Contains("eyelash") || r.name.Contains("low-poly");
                r.shadowCastingMode = small ? ShadowCastingMode.Off : ShadowCastingMode.On;
                renderers.Add(r);
            }
            // Drawn only while big enough on screen (and the animation stops with it).
            LODGroup lod = body.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(story ? 0.012f : 0.025f, renderers.ToArray()) });
            lod.RecalculateBounds();

            NavMeshAgent agent = go.AddComponent<NavMeshAgent>();
            agent.radius = 0.3f;
            agent.height = 1.8f;
            agent.speed = 1.25f;
            agent.angularSpeed = 360f;
            agent.acceleration = 8f;
            agent.stoppingDistance = 0.3f;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
            agent.avoidancePriority = Random.Range(40, 60);

            CapsuleCollider col = go.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 0.9f, 0f);
            col.height = 1.8f;
            col.radius = 0.3f;

            NpcAgent npc = go.AddComponent<NpcAgent>();
            go.AddComponent<NpcHealth>();
            var so = new SerializedObject(npc);
            so.FindProperty("role").enumValueIndex = (int)role;
            so.FindProperty("wanderRadius").floatValue = Mathf.Max(wanderRadius, 1f);
            so.FindProperty("reactsToAlarm").boolValue = reactsToAlarm;
            so.FindProperty("goesInsideAtNight").boolValue = goesInside;
            so.FindProperty("walkSpeed").floatValue = walkClipSpeed;
            so.FindProperty("runSpeed").floatValue = runClipSpeed;
            so.FindProperty("pace").floatValue = story ? 1f : Random.Range(0.9f, 1.06f);
            so.ApplyModifiedPropertiesWithoutUndo();
            return go;
        }

        private static void Tint(GameObject go, Color clothes, Color hair, Color shoes)
        {
            NpcAppearance a = go.GetComponent<NpcAppearance>();
            if (a == null) a = go.AddComponent<NpcAppearance>();
            a.Set(clothes, hair, shoes);
            EditorUtility.SetDirty(a);
        }

        private static void SetField(Object target, string field, Object value)
        {
            if (target == null) return;
            var so = new SerializedObject(target);
            so.FindProperty(field).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ------------------------------------------------------------------ walking speeds

        private static float walkClipSpeed = 1.5f, runClipSpeed = 3.6f;

        /// <summary>The speeds Lwano's walk and run animations were set up for: moving at these, the feet don't slide.</summary>
        private static void ReadLocomotionSpeeds(AnimatorController c)
        {
            foreach (ChildAnimatorState cs in c.layers[0].stateMachine.states)
            {
                if (cs.state.name != "Locomotion" || !(cs.state.motion is BlendTree tree)) continue;
                ChildMotion[] kids = tree.children.OrderBy(k => k.threshold).ToArray();
                if (kids.Length >= 2) walkClipSpeed = kids[1].threshold;
                if (kids.Length >= 3) runClipSpeed = kids[2].threshold;
            }
        }

        // ------------------------------------------------------------------ navmesh

        /// <summary>Houses, walls, stalls and other tall things block the way but are never walked on (no people on roofs).</summary>
        private static int MarkBuildingsNotWalkable()
        {
            int notWalkable = NavMesh.GetAreaFromName("Not Walkable");
            Terrain t = Terrain.activeTerrain;
            int count = 0;
            foreach (Collider c in Object.FindObjectsByType<Collider>(FindObjectsSortMode.None))
            {
                if (c is TerrainCollider || c.isTrigger) continue;
                Bounds b = c.bounds;
                float ground = t != null ? t.SampleHeight(b.center) + t.transform.position.y : 0f;
                if (b.max.y - ground < 1.0f || b.size.y < 0.5f) continue;
                NavMeshModifier mod = c.GetComponent<NavMeshModifier>();
                if (mod == null) mod = c.gameObject.AddComponent<NavMeshModifier>();
                mod.overrideArea = true;
                mod.area = notWalkable;
                count++;
            }
            return count;
        }

        private static string BakeNavMesh()
        {
            GameObject nav = GameObject.Find("Navigation");
            if (nav == null) nav = new GameObject("Navigation");
            NavMeshSurface surf = nav.GetComponent<NavMeshSurface>();
            if (surf == null) surf = nav.AddComponent<NavMeshSurface>();
            surf.collectObjects = CollectObjects.Volume;
            surf.center = new Vector3(0f, 10f, 12f);
            surf.size = new Vector3(130f, 60f, 175f);
            surf.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surf.layerMask = ~(1 << 2);

            // The player and the weather are not part of the ground.
            var hidden = new List<GameObject>();
            foreach (string n in new[] { "Player_Lwano", "Weather" })
            {
                GameObject g = GameObject.Find(n);
                if (g != null && g.activeSelf) { g.SetActive(false); hidden.Add(g); }
            }
            int blocked = MarkBuildingsNotWalkable();
            try { surf.BuildNavMesh(); }
            finally { foreach (GameObject g in hidden) g.SetActive(true); }

            if (surf.navMeshData == null) return "NavMesh bake failed.";
            Scene scene = SceneManager.GetActiveScene();
            string dir = Path.Combine(Path.GetDirectoryName(scene.path) ?? "Assets", scene.name).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder(Path.GetDirectoryName(dir).Replace('\\', '/'), Path.GetFileName(dir));
            string path = dir + "/NavMesh-Sake.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(surf.navMeshData, path);
            EditorUtility.SetDirty(surf);
            return $"Walkable area baked ({blocked} buildings and objects kept off it).";
        }

        // ------------------------------------------------------------------ models and materials

        private static AnimatorController BuildController()
        {
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(LwanoController) == null) return null;
            AssetDatabase.DeleteAsset(NpcControllerPath);
            if (!AssetDatabase.CopyAsset(LwanoController, NpcControllerPath)) return null;
            var c = AssetDatabase.LoadAssetAtPath<AnimatorController>(NpcControllerPath);
            AnimatorControllerLayer[] layers = c.layers;
            layers[0].iKPass = true;     // head turns towards Lwano
            c.layers = layers;
            EditorUtility.SetDirty(c);
            AssetDatabase.SaveAssets();
            return c;
        }

        private static Dictionary<string, GameObject> LoadModels()
        {
            var result = new Dictionary<string, GameObject>();
            if (!AssetDatabase.IsValidFolder(Folder)) return result;
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { Folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetDirectoryName(path).Replace('\\', '/') != Folder) continue;
                string name = Path.GetFileNameWithoutExtension(path);
                var imp = AssetImporter.GetAtPath(path) as ModelImporter;
                if (imp == null) continue;

                // A rebuilt model (different file size) gets fresh textures in a new folder.
                long size = new FileInfo(path).Length;
                string texDir = $"{Folder}/Textures/{name}_{size % 100000}";
                if (!AssetDatabase.IsValidFolder(texDir))
                {
                    if (!AssetDatabase.IsValidFolder(Folder + "/Textures")) AssetDatabase.CreateFolder(Folder, "Textures");
                    AssetDatabase.CreateFolder(Folder + "/Textures", Path.GetFileName(texDir));
                    imp.ExtractTextures(texDir);
                    AssetDatabase.Refresh();
                    imp = (ModelImporter)AssetImporter.GetAtPath(path);
                }
                bool changed = false;
                if (imp.animationType != ModelImporterAnimationType.Human || imp.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
                {
                    imp.animationType = ModelImporterAnimationType.Human;
                    imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                    changed = true;
                }
                if (imp.importAnimation) { imp.importAnimation = false; changed = true; }
                if (imp.materialLocation != ModelImporterMaterialLocation.External)
                {
                    imp.materialLocation = ModelImporterMaterialLocation.External;
                    imp.materialName = ModelImporterMaterialName.BasedOnModelNameAndMaterialName;
                    imp.materialSearch = ModelImporterMaterialSearch.Local;
                    changed = true;
                }
                if (changed) imp.SaveAndReimport();
                HumanDescription hd = imp.humanDescription;
                if (hd.human != null && hd.human.Length > 0 && Mathf.Abs(hd.feetSpacing - 0.12f) > 0.001f)
                {
                    hd.feetSpacing = 0.12f;
                    imp.humanDescription = hd;
                    imp.SaveAndReimport();
                }
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go == null) continue;
                FixMaterials(go, texDir);
                result[name] = go;
            }
            AssetDatabase.SaveAssets();
            return result;
        }

        private static readonly string[] HairWords = { "afro", "short0", "braid", "ponytail", "bob0", "hair" };

        private static void FixMaterials(GameObject model, string texDir)
        {
            var mats = new HashSet<Material>();
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
                foreach (Material m in r.sharedMaterials)
                    if (m != null && AssetDatabase.IsMainAsset(m)) mats.Add(m);
            Texture2D[] textures = AssetDatabase.FindAssets("t:Texture2D", new[] { texDir })
                .Select(g => AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(g))).Where(t => t != null).ToArray();

            foreach (Material mat in mats)
            {
                string n = mat.name.ToLowerInvariant();
                bool hair = HairWords.Any(n.Contains) && !n.Contains("eyebrow");
                bool alpha = hair || n.Contains("eyebrow") || n.Contains("eyelash");
                if (mat.HasProperty("_BaseMap") && mat.GetTexture("_BaseMap") == null)
                {
                    Texture2D tex = FindTexture(n, textures);
                    if (tex != null)
                    {
                        mat.SetTexture("_BaseMap", tex);
                        mat.SetColor("_BaseColor", Color.white);
                    }
                }
                if (alpha)
                {
                    mat.SetFloat("_AlphaClip", 1f);
                    mat.SetFloat("_Cutoff", hair ? 0.3f : 0.4f);
                    mat.SetFloat("_Cull", 0f);
                    mat.EnableKeyword("_ALPHATEST_ON");
                    mat.renderQueue = (int)RenderQueue.AlphaTest;
                }
                bool eye = n.Contains("low-poly") || n.Contains("high-poly");
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", eye ? 0.8f : hair ? 0.05f : n.Contains("suit") ? 0.1f : 0.3f);
                if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
                EditorUtility.SetDirty(mat);
            }
        }

        /// <summary>"papa.male_casualsuit03" -> male_casualsuit03_diffuse; body -> the african skin texture; and so on.</summary>
        private static Texture2D FindTexture(string materialName, Texture2D[] textures)
        {
            string[] parts = materialName.Split('.');
            string token = parts.Length > 1 ? parts[1] : parts[0];
            var tokens = new List<string>();
            if (materialName.Contains("low-poly") || materialName.Contains("high-poly")) tokens.AddRange(new[] { "_eye", "eye" });
            else if (materialName.Contains("eyebrow")) tokens.Add("eyebrow");
            else if (materialName.Contains("eyelash")) tokens.Add("eyelash");
            else if (materialName.Contains("generic") || materialName.Contains("body") || materialName.Contains("skin") || parts.Length == 1)
                tokens.AddRange(new[] { "african", "skin", "body" });
            else tokens.Add(token);

            foreach (string t in tokens)
            {
                Texture2D best = null;
                foreach (Texture2D tex in textures)
                {
                    string f = tex.name.ToLowerInvariant();
                    if (f.Contains("normal") || f.Contains("_nm") || f.Contains("bump") || f.Contains("specular") || f.Contains("ao")) continue;
                    if (t == "eye" && (f.Contains("brow") || f.Contains("lash"))) continue;
                    if (!f.Contains(t)) continue;
                    if (best == null || f.Contains("diffuse")) best = tex;
                }
                if (best != null) return best;
            }
            return null;
        }
    }
}

using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace KivuVita.EditorTools
{
    /// <summary>
    /// KivuVita > 14. Graphics Upgrade. Uses the free downloads (ambientCG / Poly Haven / Sketchfab CC models):
    ///  - real 3D props as prefabs: two rusty wrecked cars, a rusty can, a rock, a coconut palm (Assets/Prefabs/Props)
    ///  - higher-resolution photo textures on the town materials and terrain
    ///  - photo skies (HDRI) for the opening montage (night) and the chase (storm), in Resources/Sky
    ///  - places the props in the open scene: wrecks along the main street, cans, real rocks and palms
    /// Safe to run again: it rebuilds what it made and leaves everything else alone.
    /// </summary>
    public static class GraphicsUpgrade
    {
        private const string PropFolder = "Assets/Models/Props";
        private const string PrefabFolder = "Assets/Prefabs/Props";
        private const string SkyFolder = "Assets/Resources/Sky";
        private const string RootName = "Props_Upgrade";

        // Town street layout (same numbers as SakeTownBuilder).
        private const float RoadHalf = 3f, StreetStart = -58f, StreetEnd = 56f;

        private enum Fit { Length, Height, Size }
        private struct Def { public string name; public Fit fit; public float size; public bool box, obstacle; }

        private static readonly Def[] Defs =
        {
            new Def { name = "RustyCar_A", fit = Fit.Length, size = 4.6f, box = true, obstacle = true },
            new Def { name = "RustyCar_B", fit = Fit.Length, size = 5.2f, box = true, obstacle = true },
            new Def { name = "RustyCan", fit = Fit.Height, size = 0.13f },
            new Def { name = "Stone", fit = Fit.Size, size = 1f, box = true },
            new Def { name = "CoconutPalm", fit = Fit.Height, size = 9f },
            new Def { name = "Quern", fit = Fit.Size, size = 0.55f, box = true },
            new Def { name = "Vine", fit = Fit.Height, size = 2.4f },
        };

        [MenuItem("KivuVita/14. Graphics Upgrade (real props, textures, skies)")]
        public static void Menu()
        {
            string msg = Run();
            Debug.Log("[GraphicsUpgrade] " + msg);
            EditorUtility.DisplayDialog("Graphics Upgrade", msg, "OK");
        }

        /// <summary>Everything: imports, prefabs, skies, town textures, and props in the open scene.</summary>
        public static string Run()
        {
            int props = EnsureProps();
            props += GomaCars().Count;
            int skies = EnsureSkies();
            int mats = UpgradeTownTextures();
            mats += UpgradeSkin();
            mats += GreenHills();
            string variety = VaryHouses() + " " + TerrainVariety();
            string placed = PlaceInScene();
            EnsureCheatConsole();
            return $"Graphics: {props} props, {skies} skies, {mats} materials upgraded. {variety} {placed}";
        }

        /// <summary>Loads a prop prefab, building it first if needed. Null if its model was not downloaded.</summary>
        public static GameObject Prop(string name)
        {
            string path = $"{PrefabFolder}/{name}.prefab";
            var p = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (p != null) return p;
            Def d = Defs.FirstOrDefault(x => x.name == name);
            return d.name == null ? null : Build(d);
        }

        // ------------------------------------------------------------------ props

        public static int EnsureProps()
        {
            int n = 0;
            foreach (Def d in Defs) if (Build(d) != null) n++;
            return n;
        }

        // ------------------------------------------------------------------ sports car (Goma)

        private const string SportsFolder = "Assets/Models/Props/SportsCar";

        /// <summary>
        /// The Goma sports car (CC BY 4.0 model, badge and German plate removed, renamed "Carrera").
        /// Converts the .blend with Blender in the background the first time, then makes Car_Sports (drivable).
        /// </summary>
        public static GameObject SportsCar()
        {
            GomaCars();
            return AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabFolder}/Cars/Car_Carrera.prefab");
        }

        private static Material SportsMaterial(string name, string json, string folder = SportsFolder)
        {
            string path = $"{folder}/M_{Path.GetInvalidFileNameChars().Aggregate(name, (s, c) => s.Replace(c, '_'))}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
            // Pull this material's entry out of the JSON with simple string searches (no JSON library needed).
            int at = json.IndexOf("\"" + name + "\"", System.StringComparison.Ordinal);
            string entry = at >= 0 ? json.Substring(at, Mathf.Min(900, json.Length - at)) : "";
            int next = entry.Length > 1 ? entry.IndexOf("},", 1) : -1; if (next > 0) entry = entry.Substring(0, next);   // only this material
            Color color = Color.white; float metal = 0f, rough = 0.5f, alpha = 1f, trans = 0f; string image = null;
            if (entry.Length > 0)
            {
                image = Str(entry, "image");
                metal = Num(entry, "metal", 0f); rough = Num(entry, "rough", 0.5f); alpha = Num(entry, "alpha", 1f); trans = Num(entry, "transmission", 0f);
                int c = entry.IndexOf("\"color\""); int o = c >= 0 ? entry.IndexOf('[', c) : -1, e = c >= 0 ? entry.IndexOf(']', c) : -1;
                if (c >= 0 && o > 0 && e > o)
                {
                    var v = entry.Substring(o + 1, e - o - 1).Split(',').Select(x => float.Parse(x.Trim(), System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                    if (v.Length >= 3) color = new Color(v[0], v[1], v[2]).gamma;     // Blender stores linear colour
                }
            }
            string low = name.ToLowerInvariant();
            float emit = entry.Length > 0 ? Num(entry, "emit", 0f) : 0f;
            bool leafy = entry.Contains("\"cutout\": 1") || low.Contains("leaf") || low.Contains("leaves") || low.Contains("foliage") || low.Contains("needle");
            bool glass = !leafy && (trans > 0.3f || alpha < 0.9f || low.Contains("glass") || low.Contains("window") || low.Contains("windshield"));
            Texture2D tex = null;
            if (!string.IsNullOrEmpty(image)) tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{folder}/{image}");
            if (low.Contains("logo") || low.Contains("porsche") || low.Contains("badge")) { tex = null; color = new Color(0.08f, 0.08f, 0.08f); }
            mat.SetTexture("_BaseMap", tex);
            string nimg = entry.Length > 0 ? Str(entry, "normal") : null;
            if (!string.IsNullOrEmpty(nimg) && !glass && AssetImporter.GetAtPath($"{folder}/{nimg}") is TextureImporter nImp)
            {
                bool dx = entry.Contains("\"normal_dx\"");
                if (nImp.textureType != TextureImporterType.NormalMap || nImp.flipGreenChannel != dx || nImp.maxTextureSize > 2048)
                { nImp.textureType = TextureImporterType.NormalMap; nImp.flipGreenChannel = dx; nImp.maxTextureSize = 2048; nImp.SaveAndReimport(); }
                mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{folder}/{nimg}")); mat.EnableKeyword("_NORMALMAP");
            }
            else { mat.SetTexture("_BumpMap", null); mat.DisableKeyword("_NORMALMAP"); }
            if (tex == null && leafy) color = new Color(0.22f, 0.38f, 0.16f);                          // no leaf texture found: green, not white
            else if (tex == null && (low.Contains("bark") || low.Contains("trunk"))) color = new Color(0.33f, 0.25f, 0.18f);
            else if (tex != null && leafy) color = Color.Lerp(color, new Color(0.55f, 0.8f, 0.45f), 0.5f);    // tropical green, not autumn
            mat.SetColor("_BaseColor", glass ? new Color(0.06f, 0.07f, 0.08f, 0.35f) : color);
            mat.SetFloat("_Metallic", Mathf.Clamp01(metal)); mat.SetFloat("_Smoothness", glass ? 0.95f : Mathf.Clamp01(1f - rough));
            SetTransparent(mat, glass || (tex != null && low.Contains("plate") == false && alpha < 0.99f));
            bool cutout = entry.Contains("\"cutout\": 1");
            mat.SetFloat("_AlphaClip", cutout ? 1f : 0f); mat.SetFloat("_Cutoff", 0.45f);
            if (cutout) { mat.EnableKeyword("_ALPHATEST_ON"); mat.SetFloat("_Cull", 0f); mat.doubleSidedGI = true; } else { mat.DisableKeyword("_ALPHATEST_ON"); mat.SetFloat("_Cull", 2f); }
            if (emit > 0.5f && !glass) { mat.EnableKeyword("_EMISSION"); mat.SetColor("_EmissionColor", color * Mathf.Min(emit, 4f)); if (tex != null) mat.SetTexture("_EmissionMap", tex); }
            else mat.DisableKeyword("_EMISSION");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void SetTransparent(Material m, bool on)
        {
            m.SetFloat("_Surface", on ? 1f : 0f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", on ? (float)UnityEngine.Rendering.BlendMode.SrcAlpha : (float)UnityEngine.Rendering.BlendMode.One);
            m.SetFloat("_DstBlend", on ? (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha : (float)UnityEngine.Rendering.BlendMode.Zero);
            m.SetFloat("_ZWrite", on ? 0f : 1f);
            m.renderQueue = on ? (int)UnityEngine.Rendering.RenderQueue.Transparent : -1;
            if (on) { m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.SetOverrideTag("RenderType", "Transparent"); }
            else { m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.SetOverrideTag("RenderType", "Opaque"); }
        }

        private static string Str(string entry, string key)
        {
            int k = entry.IndexOf("\"" + key + "\""); if (k < 0) return null;
            int colon = entry.IndexOf(':', k); int q1 = entry.IndexOf('"', colon + 1), nl = entry.IndexOf(',', colon + 1);
            if (q1 < 0 || (nl > 0 && q1 > nl)) return null;     // null
            int q2 = entry.IndexOf('"', q1 + 1);
            return q2 > q1 ? entry.Substring(q1 + 1, q2 - q1 - 1) : null;
        }

        private static float Num(string entry, string key, float fallback)
        {
            int k = entry.IndexOf("\"" + key + "\""); if (k < 0) return fallback;
            int colon = entry.IndexOf(':', k); int end = colon + 1;
            while (end < entry.Length && "-+.0123456789eE ".IndexOf(entry[end]) >= 0) end++;
            return float.TryParse(entry.Substring(colon + 1, end - colon - 1).Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : fallback;
        }

        // ------------------------------------------------------------------ Goma cars (kivuwar/_blender/cars/<name>/)

        private const string CarsFolder = "Assets/Models/Props/Cars";
        private static readonly string[] Fast = { "a45", "slk", "golf", "gti", "sport", "carrera" };

        /// <summary>
        /// Every downloaded car in kivuwar/_blender/cars: converted with Blender (badges blanked, local plate,
        /// fewer polygons), then one drivable prefab per car (Car_&lt;name&gt;). Packs give several cars.
        /// </summary>
        public static List<GameObject> GomaCars()
        {
            var result = new List<GameObject>();
            string kivuwar = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string carsSrc = Path.Combine(kivuwar, "_blender", "cars");
            if (!Directory.Exists(carsSrc)) return result;
            foreach (string dir in Directory.GetDirectories(carsSrc))
            {
                string name = Path.GetFileName(dir);
                string outFolder = $"{CarsFolder}/{name}";
                if (File.Exists(Path.Combine(dir, "_failed.txt"))) continue;     // Blender could not convert it: don't retry every time
                if (!Directory.Exists(outFolder) || Directory.GetFiles(outFolder, "*.fbx").Length == 0)
                {
                    string model = Directory.GetFiles(dir, "*.*", SearchOption.AllDirectories)
                        .Where(f => new[] { ".fbx", ".glb", ".gltf", ".obj", ".blend", ".usdz", ".usd", ".usdc" }.Contains(Path.GetExtension(f).ToLowerInvariant()))
                        .OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault();
                    if (model == null) continue;
                    if (!RunBlender("convert_car.py", $"-b --factory-startup --python \"{{script}}\" -- \"{model}\" \"{Path.GetFullPath(outFolder)}\" {name}", "CAR_OK", "Converting " + name)) { File.WriteAllText(Path.Combine(dir, "_failed.txt"), "Delete this file to try converting this car again."); continue; }
                }
                string json = Directory.GetFiles(outFolder, "*_materials.json").Select(File.ReadAllText).FirstOrDefault() ?? "";
                string[] fbxs = Directory.GetFiles(outFolder, "*.fbx").Select(p => p.Replace('\\', '/')).OrderBy(p => p).ToArray();
                // A pack (every file is a whole "...Body" car) gives one car per file. Otherwise the files are the
                // parts of ONE car (bumper, lights, glass, interior...): they are put together in one prefab.
                bool pack = fbxs.Length > 1 && fbxs.All(f => Path.GetFileNameWithoutExtension(f).ToLowerInvariant().EndsWith("body"));
                if (pack || fbxs.Length == 1)
                    foreach (string fbx in fbxs) { var car = CarPrefab(new[] { fbx }, Path.GetFileNameWithoutExtension(fbx), json, outFolder); if (car != null) result.Add(car); }
                else if (fbxs.Length > 1)
                {
                    var car = CarPrefab(fbxs, name, json, outFolder);
                    if (car != null) result.Add(car);
                }
            }
            return result;
        }

        /// <summary>One drivable car from one or more model files (the parts of a car share one origin).</summary>
        private static GameObject CarPrefab(string[] fbxs, string label, string json, string folder)
        {
            string prefabPath = $"{PrefabFolder}/Cars/Car_{label}.prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (existing != null && existing.GetComponentsInChildren<Renderer>(true).Length > 0 && SessionState.GetBool("NSG_CarsRemeasured_" + label, false)) return existing;
            SessionState.SetBool("NSG_CarsRemeasured_" + label, true);     // rebuilt once per editor session with the fixed measuring

            var root = new GameObject("Car_" + label);
            var inst = new GameObject("Model");
            inst.transform.SetParent(root.transform, false);
            foreach (string fbx in fbxs)
            {
                if (!(AssetImporter.GetAtPath(fbx) is ModelImporter imp)) continue;
                if (imp.materialImportMode != ModelImporterMaterialImportMode.ImportViaMaterialDescription) { imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription; imp.SaveAndReimport(); }
                foreach (var src in AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Material>().ToArray())
                    imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), src.name), SportsMaterial(src.name, json, folder));
                imp.SaveAndReimport();
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
                if (model == null) continue;
                var part = (GameObject)PrefabUtility.InstantiatePrefab(model);
                part.transform.SetParent(inst.transform, false);
            }
            var rs = inst.GetComponentsInChildren<Renderer>().ToList();
            if (rs.Count == 0) { Object.DestroyImmediate(root); return null; }
            Bounds b = Bounds(rs);
            float len = Mathf.Max(b.size.x, b.size.z);
            string lowName = label.ToLowerInvariant();
            bool bike = lowName.Contains("moto") || lowName.Contains("bike") || lowName.Contains("sarolea");
            if (bike ? (len < 1.5f || len > 3f) : (len < 2.5f || len > 9f)) { inst.transform.localScale *= (bike ? 2.1f : 4.4f) / len; b = Bounds(rs); }   // wrong units
            if (b.size.x > b.size.z) { inst.transform.localRotation = Quaternion.Euler(0f, 90f, 0f) * inst.transform.localRotation; b = Bounds(rs); }
            inst.transform.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
            b = Bounds(rs);
            var box = root.AddComponent<BoxCollider>(); box.center = b.center; box.size = b.size;
            var obs = root.AddComponent<NavMeshObstacle>(); obs.shape = NavMeshObstacleShape.Box; obs.center = b.center; obs.size = b.size; obs.carving = true;
            var rb = root.AddComponent<Rigidbody>(); rb.mass = bike ? 220f : 1300f + b.size.y * 200f;
            var car = root.AddComponent<KivuVita.Vehicles.CarController>();
            string low = label.ToLowerInvariant();
            bool fast = Fast.Any(low.Contains), big = b.size.y > 1.75f;
            var so = new SerializedObject(car);
            so.FindProperty("topSpeed").floatValue = fast ? 36f : big ? 24f : 28f;
            so.FindProperty("acceleration").floatValue = fast ? 9f : big ? 6f : 7.5f;
            so.FindProperty("grip").floatValue = fast ? 9f : 7f;
            if (bike)   // motorbike taxi: quick, light, turns sharply, rides low
            {
                so.FindProperty("topSpeed").floatValue = 25f; so.FindProperty("acceleration").floatValue = 8f;
                so.FindProperty("steerRate").floatValue = 95f; so.FindProperty("grip").floatValue = 8f;
                so.FindProperty("rayLength").floatValue = 0.75f; so.FindProperty("rideHeight").floatValue = 0.45f;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EnsureFolder($"{PrefabFolder}/Cars");
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        // ------------------------------------------------------------------ prop packs (kivuwar/_blender/props/<name>/)

        private const string ExtFolder = "Assets/Models/Props/Ext";

        /// <summary>
        /// A downloaded prop pack, converted once with Blender (split into pieces, summer trees only, fewer polygons),
        /// as prefabs in Prefabs/Props/Ext. "Tyres" are old motorbike tyres, "Trees" the forest tree pack.
        /// </summary>
        public static List<GameObject> PropPack(string name)
        {
            var result = new List<GameObject>();
            string kivuwar = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string dir = Path.Combine(kivuwar, "_blender", "props", name);
            if (!Directory.Exists(dir)) return result;
            string outFolder = $"{ExtFolder}/{name}";
            bool trees = name == "Trees";
            if (!File.Exists(Path.Combine(dir, "_failed.txt")) && (!Directory.Exists(outFolder) || Directory.GetFiles(outFolder, "*.fbx").Length == 0))
            {
                string model = Directory.GetFiles(dir, "*.*", SearchOption.AllDirectories)
                    .Where(f => new[] { ".fbx", ".glb", ".gltf", ".obj", ".usdz", ".usd", ".usdc", ".blend" }.Contains(Path.GetExtension(f).ToLowerInvariant()))
                    .OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault();
                if (model == null) return result;
                if (!RunBlender("convert_prop.py", $"-b --factory-startup --python \"{{script}}\" -- \"{model}\" \"{Path.GetFullPath(outFolder)}\" {name} 1 {(trees ? 5000 : 3000)}", "PROP_OK", "Converting " + name))
                { File.WriteAllText(Path.Combine(dir, "_failed.txt"), "Delete this file to try converting again."); return result; }
            }
            if (!Directory.Exists(outFolder)) return result;
            string json = Directory.GetFiles(outFolder, "*_materials.json").Select(File.ReadAllText).FirstOrDefault() ?? "";
            foreach (string fbx in Directory.GetFiles(outFolder, "*.fbx").Select(p => p.Replace('\\', '/')))
            {
                string label = Path.GetFileNameWithoutExtension(fbx);
                string prefabPath = $"{PrefabFolder}/Ext/{label}.prefab";
                var existing = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                if (existing != null) { RefreshMaterials(existing, json, outFolder); result.Add(existing); continue; }
                if (!(AssetImporter.GetAtPath(fbx) is ModelImporter imp)) continue;
                if (imp.materialImportMode != ModelImporterMaterialImportMode.ImportViaMaterialDescription) { imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription; imp.SaveAndReimport(); }
                foreach (var srcMat in AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Material>().ToArray())
                    imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), srcMat.name), SportsMaterial(srcMat.name, json, outFolder));
                imp.SaveAndReimport();
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
                if (model == null) continue;
                var root = new GameObject(label);
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
                inst.transform.SetParent(root.transform, false);
                var rs = inst.GetComponentsInChildren<Renderer>().ToList();
                if (rs.Count == 0) { Object.DestroyImmediate(root); continue; }
                Bounds b = Bounds(rs);
                if (trees && (b.size.y < 2f || b.size.y > 40f)) { inst.transform.localScale *= 9f / b.size.y; b = Bounds(rs); }
                float big = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                if (!trees && (big < 0.3f || big > 2f)) { inst.transform.localScale *= 0.65f / big; b = Bounds(rs); }
                inst.transform.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
                b = Bounds(rs);
                if (trees)
                {
                    var cap = root.AddComponent<CapsuleCollider>(); cap.radius = Mathf.Clamp(b.size.x * 0.04f, 0.15f, 0.45f); cap.height = Mathf.Min(4f, b.size.y); cap.center = new Vector3(0f, cap.height / 2f, 0f);
                }
                else { var box = root.AddComponent<BoxCollider>(); box.center = b.center; box.size = b.size; }
                foreach (Renderer r in rs) r.shadowCastingMode = trees ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                root.isStatic = true;
                EnsureFolder($"{PrefabFolder}/Ext");
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                Object.DestroyImmediate(root);
                if (prefab != null) result.Add(prefab);
            }
            return result;
        }

        /// <summary>Re-applies the material rules (colours, leaves, glass) to a prefab made earlier.</summary>
        private static void RefreshMaterials(GameObject prefab, string json, string folder)
        {
            foreach (var r in prefab.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                    if (m != null && m.name.StartsWith("M_") && AssetDatabase.GetAssetPath(m).StartsWith(folder)) SportsMaterial(m.name.Substring(2), json, folder);
        }

        /// <summary>Runs a script from kivuwar/_blender with Blender in the background. {script} in args is replaced by its path.</summary>
        private static bool RunBlender(string scriptName, string args, string okWord, string what)
        {
            string kivuwar = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string script = Path.Combine(kivuwar, "_blender", scriptName);
            string exe = FindBlender();
            if (exe == null || !File.Exists(script)) { Debug.LogWarning("[GraphicsUpgrade] " + (exe == null ? "Blender not found." : script + " missing.")); return false; }
            var psi = new System.Diagnostics.ProcessStartInfo(exe, args.Replace("{script}", script))
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            EditorUtility.DisplayProgressBar("Graphics Upgrade", what + " with Blender (can take a minute)...", 0.5f);
            try
            {
                using (var p = System.Diagnostics.Process.Start(psi))
                {
                    var errTask = p.StandardError.ReadToEndAsync();
                    string o = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(300000);
                    try
                    {
                        Directory.CreateDirectory(Path.Combine(kivuwar, "_blender", "logs"));
                        File.WriteAllText(Path.Combine(kivuwar, "_blender", "logs", what.Replace(' ', '_') + ".log"), o + "\n---- errors ----\n" + errTask.Result);
                    }
                    catch { }
                    if (!o.Contains(okWord)) { Debug.LogWarning($"[GraphicsUpgrade] {what} failed:\n{o}\n{errTask.Result}"); return false; }
                }
            }
            finally { EditorUtility.ClearProgressBar(); }
            AssetDatabase.Refresh();
            return true;
        }

        /// <summary>Runs Blender in the background to turn the downloaded .blend into an FBX for Unity.</summary>
        private static bool ConvertSportsCar()
        {
            string kivuwar = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string script = Path.Combine(kivuwar, "_blender", "convert_sportscar.py");
            string srcDir = Path.Combine(kivuwar, "_blender", "sportscar", "source");
            string blend = Directory.Exists(srcDir) ? Directory.GetFiles(srcDir, "*.blend").FirstOrDefault() : null;
            string exe = FindBlender();
            if (blend == null || !File.Exists(script) || exe == null) { Debug.LogWarning("[GraphicsUpgrade] Sports car not converted: " + (exe == null ? "Blender not found" : "source missing")); return false; }
            string outDir = Path.GetFullPath(SportsFolder);
            Directory.CreateDirectory(outDir);
            var psi = new System.Diagnostics.ProcessStartInfo(exe, $"-b \"{blend}\" --python \"{script}\" -- \"{outDir}\"")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            EditorUtility.DisplayProgressBar("Graphics Upgrade", "Converting the sports car with Blender...", 0.5f);
            try
            {
                using (var p = System.Diagnostics.Process.Start(psi))
                {
                    string o = p.StandardOutput.ReadToEnd(); string err = p.StandardError.ReadToEnd();
                    p.WaitForExit(180000);
                    if (!o.Contains("SPORTSCAR_OK")) { Debug.LogWarning("[GraphicsUpgrade] Blender: " + o + err); return false; }
                }
            }
            finally { EditorUtility.ClearProgressBar(); }
            AssetDatabase.Refresh();
            return File.Exists($"{SportsFolder}/SportsCar.fbx");
        }

        private static string FindBlender()
        {
            foreach (string root in new[] { @"C:\Program Files\Blender Foundation", @"C:\Program Files (x86)\Blender Foundation",
                                            System.Environment.ExpandEnvironmentVariables(@"%LOCALAPPDATA%\Programs\Blender Foundation") })
            {
                if (!Directory.Exists(root)) continue;
                string exe = Directory.GetDirectories(root).OrderByDescending(d => d).Select(d => Path.Combine(d, "blender.exe")).FirstOrDefault(File.Exists);
                if (exe != null) return exe;
            }
            string steam = @"C:\Program Files (x86)\Steam\steamapps\common\Blender\blender.exe";
            return File.Exists(steam) ? steam : null;
        }

        /// <summary>The car Lwano can drive: the old DeSoto with a Rigidbody and CarController.</summary>
        public static GameObject DrivableCar()
        {
            string path = $"{PrefabFolder}/Car_Drivable.prefab";
            GameObject src = Prop("RustyCar_B");
            if (src == null) return null;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
            go.name = "Car_Drivable";
            go.isStatic = false;
            var rb = go.AddComponent<Rigidbody>(); rb.mass = 1200f;
            go.AddComponent<KivuVita.Vehicles.CarController>();
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        private static GameObject Build(Def d)
        {
            string folder = $"{PropFolder}/{d.name}";
            if (!AssetDatabase.IsValidFolder(folder)) return null;
            string modelPath = Directory.GetFiles(folder).Select(p => p.Replace('\\', '/'))
                .FirstOrDefault(p => p.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase) || p.EndsWith(".obj", System.StringComparison.OrdinalIgnoreCase));
            if (modelPath == null) return null;

            // Model: our own material, no imported ones; keep the model's normals.
            if (AssetImporter.GetAtPath(modelPath) is ModelImporter mi)
            {
                bool changed = false;
                if (mi.materialImportMode != ModelImporterMaterialImportMode.None) { mi.materialImportMode = ModelImporterMaterialImportMode.None; changed = true; }
                if (mi.importAnimation) { mi.importAnimation = false; changed = true; }
                if (changed) mi.SaveAndReimport();
            }
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (model == null) return null;

            Material mat = PropMaterial(folder, d.name);

            var root = new GameObject(d.name);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
            inst.transform.SetParent(root.transform, false);

            var renderers = inst.GetComponentsInChildren<Renderer>(true).ToList();
            foreach (Renderer r in renderers.ToArray())
            {
                string low = r.gameObject.name.ToLowerInvariant();
                if (low.Contains("shadow") || low.StartsWith("plane"))      // baked ground-shadow planes
                { r.enabled = false; renderers.Remove(r); continue; }
                r.sharedMaterials = Enumerable.Repeat(mat, Mathf.Max(1, r.sharedMaterials.Length)).ToArray();
                r.shadowCastingMode = d.name == "RustyCan" ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
            }
            if (renderers.Count == 0) { Object.DestroyImmediate(root); return null; }

            // Scale to real size, then sit it on the ground at the origin.
            Bounds b = Bounds(renderers);
            float have = d.fit == Fit.Height ? b.size.y : d.fit == Fit.Length ? Mathf.Max(b.size.x, b.size.z) : Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (have > 0.0001f) inst.transform.localScale *= d.size / have;
            b = Bounds(renderers);
            if (d.fit == Fit.Length && b.size.x > b.size.z)      // cars point along +Z, like everything else in the game
            { inst.transform.localRotation = Quaternion.Euler(0f, 90f, 0f) * inst.transform.localRotation; b = Bounds(renderers); }
            inst.transform.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
            b = Bounds(renderers);

            if (d.box)
            {
                var box = root.AddComponent<BoxCollider>();
                box.center = b.center; box.size = b.size;
            }
            if (d.name == "CoconutPalm")
            {
                var cap = root.AddComponent<CapsuleCollider>();
                cap.radius = 0.25f; cap.height = 4f; cap.center = new Vector3(0f, 2f, 0f);
            }
            if (d.obstacle)
            {
                var obs = root.AddComponent<NavMeshObstacle>();
                obs.shape = NavMeshObstacleShape.Box; obs.center = b.center; obs.size = b.size; obs.carving = true;
            }

            EnsureFolder(PrefabFolder);
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabFolder}/{d.name}.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>
        /// World bounds of renderers, from their meshes and current transforms. (Renderer.bounds is not refreshed
        /// in the editor right after a model is placed or rescaled, so it gave cars the wrong size and position.)
        /// </summary>
        private static Bounds Bounds(List<Renderer> rs)
        {
            bool any = false; Bounds b = default;
            foreach (Renderer r in rs)
            {
                Mesh mesh = r is SkinnedMeshRenderer sk ? sk.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null) continue;
                Bounds mb = mesh.bounds; Matrix4x4 m = r.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 p = m.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
            if (!any) { b = rs[0].bounds; foreach (Renderer r in rs) b.Encapsulate(r.bounds); }
            return b;
        }

        private static Material PropMaterial(string folder, string name)
        {
            Texture2D color = Tex(folder, name, "Color", false, false);
            Texture2D normal = Tex(folder, name, "Normal", true, false);
            Texture2D mask = Tex(folder, name, "MetalSmooth", false, true);
            Texture2D ao = Tex(folder, name, "AO", false, true);

            string path = $"{folder}/{name}_Mat.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetTexture("_BaseMap", color);
            mat.SetColor("_BaseColor", Color.white);
            if (normal != null) { mat.SetTexture("_BumpMap", normal); mat.EnableKeyword("_NORMALMAP"); } else mat.DisableKeyword("_NORMALMAP");
            if (mask != null)
            {
                mat.SetTexture("_MetallicGlossMap", mask); mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                mat.SetFloat("_Smoothness", 0.9f); mat.SetFloat("_Metallic", 1f);
            }
            else
            {
                mat.DisableKeyword("_METALLICSPECGLOSSMAP");
                mat.SetFloat("_Smoothness", name == "RustyCan" ? 0.3f : 0.12f); mat.SetFloat("_Metallic", name == "RustyCan" ? 0.6f : 0f);
                if (name.StartsWith("RustyCar")) { mat.SetFloat("_Cull", 0f); mat.doubleSidedGI = true; }   // the wreck meshes have faces turned inside out in places: draw both sides
            }
            if (ao != null) { mat.SetTexture("_OcclusionMap", ao); mat.EnableKeyword("_OCCLUSIONMAP"); mat.SetFloat("_OcclusionStrength", 1f); }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>Finds &lt;name&gt;_&lt;kind&gt;.jpg/png and fixes its import settings (size cap for low-end PCs).</summary>
        private static Texture2D Tex(string folder, string name, string kind, bool normal, bool linear)
        {
            string path = new[] { "jpg", "png" }.Select(e => $"{folder}/{name}_{kind}.{e}").FirstOrDefault(File.Exists);
            if (path == null) return null;
            if (AssetImporter.GetAtPath(path) is TextureImporter imp)
            {
                bool changed = false;
                if (normal && imp.textureType != TextureImporterType.NormalMap) { imp.textureType = TextureImporterType.NormalMap; changed = true; }
                if (linear && imp.sRGBTexture) { imp.sRGBTexture = false; changed = true; }
                int max = name.StartsWith("RustyCar") || name == "CoconutPalm" ? 2048 : 1024;
                if (imp.maxTextureSize != max) { imp.maxTextureSize = max; changed = true; }
                if (changed) imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ------------------------------------------------------------------ skies

        public static int EnsureSkies()
        {
            int n = 0;
            foreach (string name in new[] { "NightSky", "StormSky" })
            {
                string tex = $"{SkyFolder}/{name}.exr";
                if (!File.Exists(tex)) continue;
                if (AssetImporter.GetAtPath(tex) is TextureImporter imp)
                {
                    bool changed = false;
                    if (imp.maxTextureSize != 2048) { imp.maxTextureSize = 2048; changed = true; }
                    if (imp.wrapModeU != TextureWrapMode.Repeat) { imp.wrapModeU = TextureWrapMode.Repeat; imp.wrapModeV = TextureWrapMode.Clamp; changed = true; }
                    if (imp.mipmapEnabled) { imp.mipmapEnabled = false; changed = true; }
                    if (changed) imp.SaveAndReimport();
                }
                string matPath = $"{SkyFolder}/{name}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null)
                {
                    mat = new Material(Shader.Find("Skybox/Panoramic"));
                    AssetDatabase.CreateAsset(mat, matPath);
                }
                mat.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(tex));
                mat.SetFloat("_Exposure", name == "NightSky" ? 0.35f : 0.06f);
                mat.SetFloat("_Rotation", name == "NightSky" ? 120f : 0f);
                EditorUtility.SetDirty(mat);
                n++;
            }
            AssetDatabase.SaveAssets();
            return n;
        }

        // ------------------------------------------------------------------ town textures

        // Town material (or prefix) -> ambientCG set in Assets/Textures/AmbientCG.
        private static readonly (string mat, string set)[] TownMap =
        {
            ("Ground_Town", "Ground106"), ("Road_Laterite", "Ground031"), ("Paint_", "PaintedPlaster010"),
            ("Concrete_Town", "Concrete044D"), ("Stone_Volcanic", "Rock012"), ("Shore_Sand", "Rocks005"),
        };

        public static int UpgradeTownTextures()
        {
            int n = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Materials/Town" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null || mat.name == "Paint_DirtBand") continue;
                string set = TownMap.Where(m => mat.name == m.mat || (m.mat.EndsWith("_") && mat.name.StartsWith(m.mat))).Select(m => m.set).FirstOrDefault();
                if (set == null || !SetTextures(set, out Texture2D c, out Texture2D nrm, out Texture2D ao)) continue;
                Vector2 tiling = mat.GetTextureScale("_BaseMap");
                mat.SetTexture("_BaseMap", c); mat.SetTextureScale("_BaseMap", tiling);
                if (nrm != null) { mat.SetTexture("_BumpMap", nrm); mat.EnableKeyword("_NORMALMAP"); mat.SetFloat("_BumpScale", 1f); }
                if (ao != null) { mat.SetTexture("_OcclusionMap", ao); mat.EnableKeyword("_OCCLUSIONMAP"); }
                EditorUtility.SetDirty(mat);
                n++;
            }
            // Terrain: soil gets the new ground.
            var soil = AssetDatabase.LoadAssetAtPath<TerrainLayer>("Assets/Terrain/Layer_Soil.terrainlayer");
            if (soil != null && SetTextures("Ground106", out Texture2D sc, out Texture2D sn, out _))
            {
                soil.diffuseTexture = sc; if (sn != null) soil.normalMapTexture = sn;
                EditorUtility.SetDirty(soil); n++;
            }
            AssetDatabase.SaveAssets();
            return n;
        }

        private static bool SetTextures(string set, out Texture2D color, out Texture2D normal, out Texture2D ao)
        {
            string f = $"Assets/Textures/AmbientCG/{set}";
            color = AssetDatabase.LoadAssetAtPath<Texture2D>($"{f}/{set}_Color.jpg");
            normal = null; ao = null;
            if (color == null) return false;
            Cap($"{f}/{set}_Color.jpg", false, false);
            if (Cap($"{f}/{set}_NormalGL.jpg", true, false)) normal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{f}/{set}_NormalGL.jpg");
            if (Cap($"{f}/{set}_AmbientOcclusion.jpg", false, true)) ao = AssetDatabase.LoadAssetAtPath<Texture2D>($"{f}/{set}_AmbientOcclusion.jpg");
            return true;
        }

        private static bool Cap(string path, bool normal, bool linear)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter imp)) return false;
            bool changed = false;
            if (normal && imp.textureType != TextureImporterType.NormalMap) { imp.textureType = TextureImporterType.NormalMap; changed = true; }
            if (linear && imp.sRGBTexture) { imp.sRGBTexture = false; changed = true; }
            if (imp.maxTextureSize > 1024) { imp.maxTextureSize = 1024; changed = true; }   // 1K keeps integrated GPUs happy
            if (changed) imp.SaveAndReimport();
            return true;
        }

        // ------------------------------------------------------------------ skin: relief, oily/rough areas, pores

        /// <summary>
        /// Characters' skin had only a colour map, so it looked flat like plastic. Adds, for every skin texture:
        /// a normal map made from the skin itself (wrinkles, lips, eyelids, beard), a smoothness map (slightly
        /// oily skin, rough beard), and a tiny tiling pore normal. Eyes get a wet shine. Maps: Assets/Textures/Skin.
        /// </summary>
        [MenuItem("KivuVita/15. Skin Upgrade (characters)")]
        public static void SkinMenu() => EditorUtility.DisplayDialog("Skin Upgrade", UpgradeSkin() + " character materials upgraded.", "OK");

        public static int UpgradeSkin()
        {
            const string dir = "Assets/Textures/Skin";
            if (!File.Exists($"{dir}/skin_maps.json")) return 0;
            var map = new Dictionary<string, string>();
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText($"{dir}/skin_maps.json"), "\"([^\"]+)\"\\s*:\\s*\"([0-9a-f]+)\""))
            {
                map["Assets/" + m.Groups[1].Value] = m.Groups[2].Value;
                map[Path.GetFileName(m.Groups[1].Value)] = m.Groups[2].Value;     // same texture copied elsewhere (.fbm folders)
            }
            Texture2D pores = SkinTex($"{dir}/SkinPores_N.png", true);
            int n = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Models/Characters" }))
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (mat == null || !mat.HasProperty("_BaseMap")) continue;
                string low = mat.name.ToLowerInvariant();
                if ((low.Contains("low-poly") || low.Contains("eye")) && !low.Contains("eyebrow") && !low.Contains("eyelash"))
                {
                    mat.SetFloat("_Smoothness", 0.88f); mat.SetFloat("_Metallic", 0f); EditorUtility.SetDirty(mat); n++;
                    continue;
                }
                var baseMap = mat.GetTexture("_BaseMap");
                if (baseMap == null) continue;
                string path = AssetDatabase.GetAssetPath(baseMap);
                if (!map.TryGetValue(path, out string hash) && !map.TryGetValue(Path.GetFileName(path), out hash)) continue;
                Texture2D nrm = SkinTex($"{dir}/{hash}_N.png", true), mask = SkinTex($"{dir}/{hash}_M.png", false);
                // Lwano and Omari have a photo on their face: its shadows would turn into fake scars, so keep their relief subtle.
                bool photoFace = path.Contains("_skin_beard");
                if (photoFace) { mat.SetTexture("_BumpMap", null); mat.DisableKeyword("_NORMALMAP"); }   // no relief at all on the photo face
                else if (nrm != null) { mat.SetTexture("_BumpMap", nrm); mat.SetFloat("_BumpScale", 0.9f); mat.EnableKeyword("_NORMALMAP"); }
                if (mask != null)
                {
                    mat.SetTexture("_MetallicGlossMap", mask); mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                    mat.SetFloat("_Smoothness", 0.62f); mat.SetFloat("_Metallic", 0f);   // skin is matte; the map adds sheen only on lips and forehead
                }
                if (photoFace) { mat.SetTexture("_DetailNormalMap", null); mat.DisableKeyword("_DETAIL_MULX2"); }
                else if (pores != null)
                {
                    mat.SetTexture("_DetailNormalMap", pores); mat.SetFloat("_DetailNormalMapScale", photoFace ? 0.25f : 0.45f);
                    mat.SetTextureScale("_DetailAlbedoMap", new Vector2(28f, 28f));
                    mat.SetFloat("_DetailAlbedoMapScale", 1f);
                    mat.EnableKeyword("_DETAIL_MULX2");
                }
                mat.SetFloat("_SpecularHighlights", 1f); mat.SetFloat("_EnvironmentReflections", 1f);
                EditorUtility.SetDirty(mat);
                n++;
            }
            AssetDatabase.SaveAssets();
            return n;
        }

        private static Texture2D SkinTex(string path, bool normal)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter imp)) return null;
            bool changed = false;
            if (normal && imp.textureType != TextureImporterType.NormalMap) { imp.textureType = TextureImporterType.NormalMap; changed = true; }
            if (!normal && imp.sRGBTexture) { imp.sRGBTexture = false; changed = true; }
            if (imp.maxTextureSize != 1024) { imp.maxTextureSize = 1024; changed = true; }
            if (imp.wrapMode != TextureWrapMode.Repeat) { imp.wrapMode = TextureWrapMode.Repeat; changed = true; }
            if (changed) imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ------------------------------------------------------------------ variety: green hills, different houses, mixed ground

        /// <summary>Kivu hills are covered in fields and forest: dense foliage texture, lush near, blue-green far.</summary>
        public static int GreenHills()
        {
            int n = 0;
            var foliage = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/AmbientCG/Foliage001/Foliage001_Color.jpg");
            var foliageN = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/AmbientCG/Foliage001/Foliage001_NormalGL.jpg");
            void Set(string name, Color tint, float tile, Texture2D tex, Texture2D nrm)
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Materials/Town/{name}.mat");
                if (m == null) return;
                if (tex != null) { m.SetTexture("_BaseMap", tex); m.SetTextureScale("_BaseMap", Vector2.one * tile); }
                if (nrm != null) { m.SetTexture("_BumpMap", nrm); m.EnableKeyword("_NORMALMAP"); m.SetFloat("_BumpScale", 0.6f); }
                m.SetColor("_BaseColor", tint); m.SetFloat("_Smoothness", 0.05f); m.SetFloat("_Metallic", 0f);
                EditorUtility.SetDirty(m); n++;
            }
            Set("Hills_Green", new Color(0.45f, 0.78f, 0.36f), 24f, foliage, foliageN);
            Set("Hills_Far", new Color(0.34f, 0.55f, 0.42f), 40f, foliage, null);       // a little blue with distance
            // Nyiragongo: forest on its slopes, dark lava rock showing through.
            var rock = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Town/Volcano_Rock.mat");
            if (rock != null) { rock.SetColor("_BaseColor", new Color(0.36f, 0.48f, 0.34f)); EditorUtility.SetDirty(rock); n++; }
            AssetDatabase.SaveAssets();
            return n;
        }

        private static readonly string[] StoryHouses = { "House_Lwano", "House_Jeanbeck", "House_Family" };

        /// <summary>
        /// Every house in Sake gets its own look: mud brick, earth render, bare concrete block, planks or painted
        /// plaster in many colours; roofs mix rusty, grey and painted sheets. Story houses keep their look.
        /// </summary>
        public static string VaryHouses()
        {
            var town = GameObject.Find("Sake_Town");
            if (town == null) return "";
            Material plaster(string n) => AssetDatabase.LoadAssetAtPath<Material>($"Assets/Materials/Town/{n}.mat");
            var mud = Variant("Wall_MudBrick", "BrownMud", new Color(0.95f, 0.78f, 0.62f), 1.2f);
            var mudDark = Variant("Wall_MudBrick_Dark", "BrownMud", new Color(0.7f, 0.55f, 0.45f), 1.4f);
            var adobe = Variant("Wall_Adobe", "Ground106", new Color(0.95f, 0.72f, 0.55f), 1.5f);
            var block = Variant("Wall_ConcreteBlock", "Concrete044D", new Color(0.82f, 0.82f, 0.8f), 1.2f);
            var blockOld = Variant("Wall_ConcreteOld", "Concrete044D", new Color(0.66f, 0.62f, 0.56f), 0.9f);
            var paints = new[] { "Paint_Blue", "Paint_Green", "Paint_Ochre", "Paint_Cream", "Paint_Rose", "Paint_White", "Paint_Teal", "Paint_Yellow" }.Select(plaster).Where(m => m != null).ToArray();
            var planks = new[] { "Planks_Dark", "Planks_Grey", "Planks_Old", "Planks_Red", "Wood_Weathered" }.Select(plaster).Where(m => m != null).ToArray();
            var roofs = new[] { "Roof_Rust", "Roof_Rust", "Roof_Rust", "Roof_Grey", "Roof_Grey", "Roof_RedPaint", "Roof_BluePaint", "Roof_GreenPaint" }.Select(plaster).Where(m => m != null).ToArray();

            int houses = 0;
            foreach (Transform lot in town.GetComponentsInChildren<Transform>(true))
            {
                if (!(lot.name.StartsWith("Shack_") || lot.name.StartsWith("House_")) || StoryHouses.Contains(lot.name)) continue;
                if (lot.parent != null && (lot.parent.name.StartsWith("Shack_") || lot.parent.name.StartsWith("House_"))) continue;
                var rng = new System.Random(lot.name.GetHashCode() ^ (int)(lot.position.x * 13f) ^ (int)(lot.position.z * 7f));
                int style = rng.Next(100);
                Material wall = style < 22 ? (rng.Next(2) == 0 ? mud : mudDark)
                              : style < 34 ? adobe
                              : style < 50 ? (rng.Next(2) == 0 ? block : blockOld)
                              : style < 68 ? null                                   // planks
                              : paints[rng.Next(paints.Length)];
                Material plank = planks.Length > 0 ? planks[rng.Next(planks.Length)] : null;
                Material roof = roofs.Length > 0 ? roofs[rng.Next(roofs.Length)] : null;
                foreach (Renderer r in lot.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = r.sharedMaterials;
                    bool changed = false;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        string n = mats[i] != null ? mats[i].name : "";
                        bool isWall = (n.StartsWith("Paint_") && n != "Paint_Trim" && n != "Paint_Interior" && n != "Paint_DirtBand") || n.StartsWith("Wall_");
                        bool isPlank = n.StartsWith("Planks_") || n == "Wood_Weathered";
                        if (isWall) { mats[i] = wall ?? plank ?? mats[i]; changed = true; }
                        else if (isPlank && plank != null) { mats[i] = wall != null && rng.Next(3) == 0 ? wall : plank; changed = true; }
                        else if (n.StartsWith("Roof_") && roof != null) { mats[i] = roof; changed = true; }
                    }
                    if (changed) r.sharedMaterials = mats;
                }
                houses++;
            }
            AssetDatabase.SaveAssets();
            return $"{houses} houses given their own look.";
        }

        private static Material Variant(string name, string set, Color tint, float tile)
        {
            string folder = "Assets/Materials/Town/Variants";
            EnsureFolder(folder);
            string path = $"{folder}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            string f = $"Assets/Textures/AmbientCG/{set}";
            var c = AssetDatabase.LoadAssetAtPath<Texture2D>($"{f}/{set}_Color.jpg");
            Cap($"{f}/{set}_Color.jpg", false, false);
            var nrm = Cap($"{f}/{set}_NormalGL.jpg", true, false) ? AssetDatabase.LoadAssetAtPath<Texture2D>($"{f}/{set}_NormalGL.jpg") : null;
            m.SetTexture("_BaseMap", c); m.SetTextureScale("_BaseMap", Vector2.one * tile);
            if (nrm != null) { m.SetTexture("_BumpMap", nrm); m.EnableKeyword("_NORMALMAP"); }
            m.SetColor("_BaseColor", tint); m.SetFloat("_Smoothness", 0.06f); m.SetFloat("_Metallic", 0f);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>
        /// Breaks up the town ground: wet dark mud near the road and in hollows, red-brown earth patches,
        /// on top of the soil / stones / grass / road the town builder painted.
        /// </summary>
        public static string TerrainVariety()
        {
            Terrain t = Terrain.activeTerrain;
            if (t == null || t.terrainData == null) return "";
            TerrainData d = t.terrainData;
            var layers = d.terrainLayers.ToList();
            if (layers.Count < 4) return "";
            TerrainLayer mud = TerrainLayerAsset("Layer_Mud", "BrownMud", new Color(0.85f, 0.8f, 0.75f), 3f);
            TerrainLayer earth = TerrainLayerAsset("Layer_Earth", "Ground106", new Color(0.95f, 0.85f, 0.78f), 4f);
            TerrainLayer bush = TerrainLayerAsset("Layer_Bush", "Foliage001", new Color(0.75f, 1f, 0.7f), 6f);
            if (mud == null || earth == null || bush == null) return "";

            int res = d.alphamapResolution;
            float[,,] a = d.GetAlphamaps(0, 0, res, res);
            int old = a.GetLength(2);
            // Start again from the four builder layers (so running twice gives the same result).
            var b = new float[res, res, 7];
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++)
                {
                    for (int k = 0; k < 4; k++) b[z, x, k] = a[z, x, k];
                    if (old > 4) b[z, x, 0] += a[z, x, 4];
                    if (old > 5) b[z, x, 0] += a[z, x, 5];
                    if (old > 6) b[z, x, 2] += a[z, x, 6];
                }
            Vector3 size = d.size, origin = t.transform.position;
            // The town sits low; everything that climbs above it (the hills around Sake) is covered in bush and grass.
            var hs = new List<float>();
            for (int z = 0; z < 32; z++) for (int x = 0; x < 32; x++) hs.Add(d.GetInterpolatedHeight((x + 0.5f) / 32f, (z + 0.5f) / 32f));
            hs.Sort();
            float townLevel = hs[hs.Count / 3];
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++)
                {
                    float wx = origin.x + (x + 0.5f) / res * size.x, wz = origin.z + (z + 0.5f) / res * size.z;
                    float soil = b[z, x, 0], road = b[z, x, 3], grass = b[z, x, 2];
                    // Mud: along road edges and in blotches.
                    float blotch = Mathf.PerlinNoise(wx * 0.06f + 31f, wz * 0.06f + 7f) * 0.7f + Mathf.PerlinNoise(wx * 0.2f, wz * 0.2f) * 0.3f;
                    float edge = road > 0.15f && road < 0.85f ? 0.6f : 0f;
                    float mudW = Mathf.Clamp01(Mathf.InverseLerp(0.55f, 0.72f, blotch) + edge * Mathf.PerlinNoise(wx * 0.5f, wz * 0.5f));
                    // Earth: big red-brown patches.
                    float earthW = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.48f, 0.68f, Mathf.PerlinNoise(wx * 0.035f + 101f, wz * 0.035f + 57f)));
                    float takeMud = (soil + road * 0.5f) * mudW * 0.75f;
                    float takeEarth = soil * earthW * 0.7f * (1f - mudW) + grass * earthW * 0.25f;
                    float fromRoad = Mathf.Min(road * 0.5f * mudW * 0.75f, road);
                    b[z, x, 3] = road - fromRoad;
                    b[z, x, 0] = Mathf.Max(0f, soil - (takeMud - fromRoad) - Mathf.Min(takeEarth, soil * earthW * 0.7f));
                    b[z, x, 2] = Mathf.Max(0f, grass - grass * earthW * 0.25f);
                    b[z, x, 4] = takeMud; b[z, x, 5] = takeEarth;
                    float hgt = d.GetInterpolatedHeight((x + 0.5f) / res, (z + 0.5f) / res);
                    float slope = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(townLevel + 1.5f, townLevel + 6f, hgt)) * (1f - road);
                    if (slope > 0f)
                    {
                        float bushy = Mathf.Lerp(0.55f, 0.9f, Mathf.PerlinNoise(wx * 0.08f + 13f, wz * 0.08f + 71f));
                        for (int k = 0; k < 6; k++) b[z, x, k] *= 1f - slope;
                        b[z, x, 6] = slope * bushy; b[z, x, 2] += slope * (1f - bushy);
                    }
                    float sum = 0f; for (int k = 0; k < 7; k++) sum += b[z, x, k];
                    if (sum > 0.0001f) for (int k = 0; k < 7; k++) b[z, x, k] /= sum;
                }
            while (layers.Count > 4) layers.RemoveAt(layers.Count - 1);
            layers.Add(mud); layers.Add(earth); layers.Add(bush);
            d.terrainLayers = layers.ToArray();
            d.SetAlphamaps(0, 0, b);
            EditorUtility.SetDirty(d);
            AssetDatabase.SaveAssets();
            HillLevel = townLevel + t.transform.position.y;
            return "Ground: mud and red-earth patches, green bush on the hills.";
        }

        private static float HillLevel = float.NaN;

        private static TerrainLayer TerrainLayerAsset(string name, string set, Color tint, float tile)
        {
            string path = $"Assets/Terrain/{name}.terrainlayer";
            var l = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (l == null) { l = new TerrainLayer(); AssetDatabase.CreateAsset(l, path); }
            if (!SetTextures(set, out Texture2D c, out Texture2D n, out _)) return null;
            l.diffuseTexture = c; l.normalMapTexture = n; l.tileSize = Vector2.one * tile; l.diffuseRemapMax = new Vector4(tint.r, tint.g, tint.b, 1f);
            l.smoothness = name == "Layer_Mud" ? 0.35f : 0.05f;
            EditorUtility.SetDirty(l);
            return l;
        }

        /// <summary>Adds the cheat console to the open scene and gives it every drivable car.</summary>
        public static void EnsureCheatConsole()
        {
            var console = Object.FindFirstObjectByType<KivuVita.DebugTools.CheatConsole>(FindObjectsInactive.Include);
            if (console == null) console = new GameObject("Cheats").AddComponent<KivuVita.DebugTools.CheatConsole>();
            var list = new List<GameObject>();
            foreach (string p in new[] { $"{PrefabFolder}/Car_Drivable.prefab", $"{PrefabFolder}/Car_Sports.prefab" })
            { var g = AssetDatabase.LoadAssetAtPath<GameObject>(p); if (g != null) list.Add(g); }
            list.AddRange(GomaCars().Where(g => g != null));      // whole cars only (not loose parts left in the folder)
            var so = new SerializedObject(console);
            var prop = so.FindProperty("cars");
            prop.arraySize = list.Count;
            for (int i = 0; i < list.Count; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = list[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(console.gameObject.scene);
        }

        // ------------------------------------------------------------------ placing props in the scene

        public static string PlaceInScene()
        {
            var old = GameObject.Find(RootName);
            if (old != null) Object.DestroyImmediate(old);
            // Put back anything an earlier run hid, so we can redo the swap cleanly.
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t.name.EndsWith("__replaced")) { t.name = t.name.Replace("__replaced", ""); t.gameObject.SetActive(true); }

            if (GameObject.Find("Sake_Town") == null) return "No town in the open scene, props not placed.";
            var root = new GameObject(RootName).transform;
            Random.InitState(5150);
            Physics.SyncTransforms();
            int cars = 0, cans = 0, rocks = 0, palms = 0;

            // A car Lwano can drive, parked by the footpath to his home.
            GameObject drivable = DrivableCar();
            bool parked = false;
            for (float z = -30f; drivable != null && !parked && z > -50f; z -= 3f)
            {
                float x = -0.4f * Mathf.Sin(z / 9f) + RoadHalf + 1.3f;
                if (!Ground(x, z, out float y) || Blocked(new Vector3(x, y + 0.9f, z), new Vector3(1.1f, 0.7f, 2.7f), Quaternion.identity)) continue;
                var car = (GameObject)PrefabUtility.InstantiatePrefab(drivable, root);
                car.transform.SetPositionAndRotation(new Vector3(x, y + 0.1f, z), Quaternion.Euler(0f, 180f, 0f));
                Physics.SyncTransforms();
                parked = true;
            }

            // Wrecked cars on the road shoulders.
            GameObject[] wrecks = { Prop("RustyCar_A"), Prop("RustyCar_B") };
            wrecks = wrecks.Where(w => w != null).ToArray();
            for (int tries = 0; wrecks.Length > 0 && cars < 6 && tries < 80; tries++)
            {
                float z = Random.Range(StreetStart + 6f, StreetEnd - 6f);
                float side = Random.value < 0.5f ? -1f : 1f;
                float x = -0.4f * Mathf.Sin(z / 9f) + side * (RoadHalf + 1.1f);
                Quaternion rot = Quaternion.Euler(0f, (Random.value < 0.5f ? 0f : 180f) + Random.Range(-14f, 14f), 0f);
                if (!Ground(x, z, out float y)) continue;
                Vector3 c = new Vector3(x, y + 0.9f, z);
                if (Blocked(c, new Vector3(1.1f, 0.7f, 2.6f), rot)) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(wrecks[cars % wrecks.Length], root);
                go.transform.SetPositionAndRotation(new Vector3(x, y - 0.05f, z), rot * Quaternion.Euler(Random.Range(-2f, 2f), 0f, Random.Range(-3f, 3f)));
                go.isStatic = true;
                Physics.SyncTransforms();
                cars++;
            }

            // Rusty cans along the road edges and the market.
            GameObject can = Prop("RustyCan");
            for (int i = 0; can != null && i < 40; i++)
            {
                float z = Random.Range(StreetStart, StreetEnd);
                float x = -0.4f * Mathf.Sin(z / 9f) + Random.Range(-1f, 1f) * (RoadHalf + 1.5f);
                if (Random.value < 0.25f) { x = Random.Range(-40f, -4f); z = 23.2f + Random.Range(-2f, 2f); }
                if (!Ground(x, z, out float y) || Blocked(new Vector3(x, y + 0.1f, z), Vector3.one * 0.07f, Quaternion.identity)) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(can, root);
                bool lying = Random.value < 0.7f;
                go.transform.SetPositionAndRotation(new Vector3(x, y + (lying ? 0.035f : 0f), z), Quaternion.Euler(lying ? 90f : 0f, Random.Range(0f, 360f), 0f));
                go.isStatic = true;
                cans++;
            }

            // Real rocks in place of the sphere rocks; real palms in place of the box palms.
            GameObject stone = Prop("Stone"), palm = Prop("CoconutPalm");
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                GameObject g = mf.gameObject;
                if (g.transform.root.name == RootName || g.transform.root.name.StartsWith("Opening_Montage")) continue;
                if (stone != null && g.name == "Rock" && mf.sharedMesh != null && mf.sharedMesh.name == "Sphere")
                {
                    var r = (GameObject)PrefabUtility.InstantiatePrefab(stone, root);
                    Vector3 s = g.transform.lossyScale;
                    float size = Mathf.Max(s.x, Mathf.Max(s.y, s.z));
                    r.transform.SetPositionAndRotation(g.transform.position - Vector3.up * s.y * 0.3f, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
                    r.transform.localScale = new Vector3(size, size * Random.Range(0.6f, 0.9f), size);
                    r.isStatic = true;
                    g.name += "__replaced"; g.SetActive(false);
                    rocks++;
                }
            }
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (palm == null || t.name != "Palm" || PrefabUtility.IsPartOfPrefabInstance(t.gameObject) || t.root.name == RootName) continue;
                var p = (GameObject)PrefabUtility.InstantiatePrefab(palm, root);
                p.transform.SetPositionAndRotation(t.position, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
                p.transform.localScale = Vector3.one * Random.Range(0.8f, 1.1f);
                p.isStatic = true;
                t.name += "__replaced"; t.gameObject.SetActive(false);
                palms++;
            }

            // Grinding stones by some doors, vines climbing some walls.
            GameObject quern = Prop("Quern"), vine = Prop("Vine");
            int querns = 0, vines = 0;
            var town = GameObject.Find("Sake_Town");
            foreach (Transform lot in town.GetComponentsInChildren<Transform>())
            {
                if (!lot.name.StartsWith("Shack_") && !lot.name.StartsWith("House_")) continue;
                if (lot.parent != null && (lot.parent.name.StartsWith("Shack_") || lot.parent.name.StartsWith("House_"))) continue;
                float roll = Random.value;
                Vector3 front = lot.position + lot.forward * 3.2f + lot.right * Random.Range(-2f, 2f);
                if (quern != null && roll < 0.3f && Ground(front.x, front.z, out float qy) && !Blocked(new Vector3(front.x, qy + 0.3f, front.z), Vector3.one * 0.3f, Quaternion.identity))
                {
                    var q = (GameObject)PrefabUtility.InstantiatePrefab(quern, root);
                    q.transform.SetPositionAndRotation(new Vector3(front.x, qy, front.z), Quaternion.Euler(0f, Random.Range(0f, 360f), 0f)); q.isStatic = true; querns++;
                }
                else if (vine != null && roll > 0.8f)
                {
                    Vector3 side = lot.position + lot.right * Random.Range(-3f, 3f) + lot.forward * 1.2f;
                    {
                        var v = (GameObject)PrefabUtility.InstantiatePrefab(vine, root);
                        v.transform.SetPositionAndRotation(new Vector3(side.x, lot.position.y, side.z), lot.rotation * Quaternion.Euler(0f, Random.Range(-30f, 30f), 0f));
                        v.transform.localScale = Vector3.one * Random.Range(0.7f, 1.1f); v.isStatic = true; vines++;
                    }
                }
            }

            // Trees growing next to some houses, old tyres by the road and the houses.
            var packTrees = PropPack("Trees"); var tyres = PropPack("Tyres");
            int houseTrees = 0, tyreCount = 0;
            foreach (Transform lot in town.GetComponentsInChildren<Transform>())
            {
                if (!lot.name.StartsWith("Shack_") && !lot.name.StartsWith("House_")) continue;
                if (lot.parent != null && (lot.parent.name.StartsWith("Shack_") || lot.parent.name.StartsWith("House_"))) continue;
                if (packTrees.Count > 0 && Random.value < 0.35f)
                {
                    Vector3 p = lot.position - lot.forward * Random.Range(4f, 6.5f) + lot.right * Random.Range(-4f, 4f);
                    if (Ground(p.x, p.z, out float ty) && !Blocked(new Vector3(p.x, ty + 1.5f, p.z), new Vector3(0.5f, 1.2f, 0.5f), Quaternion.identity))
                    {
                        var t = (GameObject)PrefabUtility.InstantiatePrefab(packTrees[Random.Range(0, packTrees.Count)], root);
                        t.transform.SetPositionAndRotation(new Vector3(p.x, ty - 0.05f, p.z), Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
                        t.transform.localScale = Vector3.one * Random.Range(0.6f, 1f); houseTrees++;
                    }
                }
                if (tyres.Count > 0 && Random.value < 0.15f)
                {
                    Vector3 p = lot.position + lot.forward * 3f + lot.right * Random.Range(-3f, 3f);
                    if (Ground(p.x, p.z, out float gy))
                        for (int k = 0; k < Random.Range(1, 4); k++, tyreCount++)    // a small stack
                        {
                            var g = (GameObject)PrefabUtility.InstantiatePrefab(tyres[Random.Range(0, tyres.Count)], root);
                            g.transform.SetPositionAndRotation(new Vector3(p.x, gy + k * 0.11f, p.z), Quaternion.Euler(90f, Random.Range(0f, 360f), 0f));
                        }
                }
            }
            // The hills around Sake: covered with trees, thick enough to read as forest from the street.
            int hillTrees = 0;
            Terrain ter = Terrain.activeTerrain;
            var hillModels = packTrees.Concat(AssetDatabase.FindAssets("t:Model", new[] { "Assets/Models/Vegetation" }).Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => !Path.GetFileName(p).StartsWith("Banana")).Select(AssetDatabase.LoadAssetAtPath<GameObject>).Where(g => g != null)).ToList();
            if (ter != null && hillModels.Count > 0 && !float.IsNaN(HillLevel))
            {
                Vector3 to = ter.transform.position, ts = ter.terrainData.size;
                for (int tries = 0; tries < 6000 && hillTrees < 260; tries++)
                {
                    float x = to.x + Random.value * ts.x, z = to.z + Random.value * ts.z;
                    float y = ter.SampleHeight(new Vector3(x, 0f, z)) + to.y;
                    if (y < HillLevel + 2.5f) continue;                                    // only on the slopes above the town
                    if (z > 48f && Mathf.Abs(x - 11f) < 8f) continue;                       // the Goma road corridor
                    if (Mathf.PerlinNoise(x * 0.05f, z * 0.05f) < 0.3f) continue;          // leave a few clearings
                    var tr = (GameObject)PrefabUtility.InstantiatePrefab(hillModels[Random.Range(0, hillModels.Count)], root);
                    tr.transform.SetPositionAndRotation(new Vector3(x, y - 0.2f, z), Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * tr.transform.rotation);
                    tr.transform.localScale = tr.transform.localScale * Random.Range(0.8f, 1.4f);
                    foreach (var r in tr.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // cheap: far trees cast no shadows
                    tr.isStatic = true; hillTrees++;
                }
            }

            for (int i = 0; tyres.Count > 0 && i < 14; i++)
            {
                float z = Random.Range(StreetStart, StreetEnd), x = -0.4f * Mathf.Sin(z / 9f) + (Random.value < 0.5f ? -1f : 1f) * (RoadHalf + Random.Range(0.6f, 1.6f));
                if (!Ground(x, z, out float y) || Blocked(new Vector3(x, y + 0.4f, z), Vector3.one * 0.3f, Quaternion.identity)) continue;
                var g = (GameObject)PrefabUtility.InstantiatePrefab(tyres[Random.Range(0, tyres.Count)], root);
                bool lying = Random.value < 0.6f;
                g.transform.SetPositionAndRotation(new Vector3(x, y + (lying ? 0f : 0.3f), z), Quaternion.Euler(lying ? 90f : 0f, Random.Range(0f, 360f), lying ? 0f : Random.Range(-15f, 15f)));
                tyreCount++;
            }

            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
            return $"Placed {(parked ? "a drivable car, " : "")}{cars} wrecks, {cans} cans, {rocks} rocks, {palms} palms, {querns} grinding stones, {vines} vines, {houseTrees} trees by houses, {hillTrees} trees on the hills, {tyreCount} tyres.";
        }

        private static bool Ground(float x, float z, out float y)
        {
            y = 0f;
            foreach (RaycastHit h in Physics.RaycastAll(new Vector3(x, 60f, z), Vector3.down, 120f).OrderBy(h => h.distance))
            {
                if (h.collider is TerrainCollider || h.collider.name.StartsWith("Ground") || h.collider.name.StartsWith("Road")) { y = h.point.y; return true; }
                return false;   // something (a roof, a wall) is above the ground here
            }
            return false;
        }

        private static bool Blocked(Vector3 centre, Vector3 half, Quaternion rot)
        {
            foreach (Collider c in Physics.OverlapBox(centre, half, rot, ~0, QueryTriggerInteraction.Ignore))
                if (!(c is TerrainCollider) && !c.name.StartsWith("Ground") && !c.name.StartsWith("Road")) return true;
            return false;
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

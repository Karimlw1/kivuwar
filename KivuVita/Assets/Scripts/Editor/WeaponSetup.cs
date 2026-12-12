using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using KivuVita.Items;
using KivuVita.NPC;
using KivuVita.Player;
using KivuVita.Weapons;

namespace KivuVita.EditorTools
{
    /// <summary>
    /// Menu: KivuVita > 12. Set Up Weapons. Creates the 10 weapons (Resources/Weapons) and their ammunition
    /// (Resources/Items), sets up the models and sounds, gives Lwano the 5-tier loadout, makes every NPC
    /// able to be hurt, swaps the machete in Lwano's house for a real weapon, and lays out a test area behind his
    /// house (DEV_Weapon_Test_Area: delete it when the story places weapons). F11 in play = every weapon + ammo.
    /// </summary>
    public static class WeaponSetup
    {
        private const string ModelFolder = "Assets/Models/Weapons";
        private const string AudioFolder = "Assets/Audio/Weapons";
        private const string MatFolder = "Assets/Materials/Weapons";

        private struct Spec
        {
            public string id, ammo, sound, reload; public int tier, mag, pellets; public WeaponKind kind; public bool auto;
            public float dmg, rpm, reloadTime, hip, aim, recoil, range, radius, fov;
        }

        private static readonly Spec[] Specs =
        {
            new Spec { id = "pkm", tier = 1, kind = WeaponKind.MachineGun, auto = true, dmg = 38, rpm = 650, mag = 100, reloadTime = 5.6f, ammo = "ammo_762x54", hip = 4f, aim = 1.4f, recoil = 1.1f, range = 400, sound = "PKM", reload = "MG", fov = 44 },
            new Spec { id = "rpg7", tier = 1, kind = WeaponKind.Launcher, dmg = 420, rpm = 12, mag = 1, reloadTime = 4f, ammo = "ammo_rpg", hip = 2f, aim = 0.6f, recoil = 3f, range = 300, radius = 7, sound = "RPG7", reload = "RPG", fov = 40 },
            new Spec { id = "ak47", tier = 2, kind = WeaponKind.Rifle, auto = true, dmg = 34, rpm = 600, mag = 30, reloadTime = 2.6f, ammo = "ammo_762x39", hip = 3f, aim = 0.8f, recoil = 0.9f, range = 300, sound = "AK47", reload = "Rifle", fov = 42 },
            new Spec { id = "fal", tier = 2, kind = WeaponKind.Rifle, dmg = 48, rpm = 380, mag = 20, reloadTime = 2.8f, ammo = "ammo_762x51", hip = 3f, aim = 0.5f, recoil = 1.4f, range = 400, sound = "FAL", reload = "Rifle", fov = 38 },
            new Spec { id = "sks", tier = 3, kind = WeaponKind.Rifle, dmg = 44, rpm = 300, mag = 10, reloadTime = 3.2f, ammo = "ammo_762x39", hip = 2.5f, aim = 0.4f, recoil = 1.1f, range = 350, sound = "SKS", reload = "Rifle", fov = 38 },
            new Spec { id = "shotgun", tier = 3, kind = WeaponKind.Shotgun, dmg = 14, pellets = 9, rpm = 70, mag = 6, reloadTime = 4f, ammo = "ammo_12g", hip = 5f, aim = 4f, recoil = 2.2f, range = 45, sound = "Shotgun", reload = "Shotgun", fov = 48 },
            new Spec { id = "makarov", tier = 4, kind = WeaponKind.Pistol, dmg = 24, rpm = 380, mag = 8, reloadTime = 1.6f, ammo = "ammo_9x18", hip = 3f, aim = 1.2f, recoil = 1f, range = 60, sound = "Makarov", reload = "Pistol", fov = 50 },
            new Spec { id = "tt33", tier = 4, kind = WeaponKind.Pistol, dmg = 28, rpm = 360, mag = 8, reloadTime = 1.7f, ammo = "ammo_762x25", hip = 3f, aim = 1.1f, recoil = 1.2f, range = 70, sound = "TT33", reload = "Pistol", fov = 50 },
            new Spec { id = "machete", tier = 5, kind = WeaponKind.Melee, dmg = 60, rpm = 70, mag = 0, range = 1.6f, sound = "Swing", fov = 60 },
            new Spec { id = "knife", tier = 5, kind = WeaponKind.Melee, dmg = 40, rpm = 110, mag = 0, range = 1.3f, sound = "Swing", fov = 60 },
        };

        private static readonly (string id, int stack, Color color)[] Ammo =
        {
            ("ammo_762x39", 120, new Color(0.75f, 0.6f, 0.3f)), ("ammo_762x51", 100, new Color(0.7f, 0.55f, 0.25f)),
            ("ammo_762x54", 200, new Color(0.3f, 0.35f, 0.2f)), ("ammo_12g", 40, new Color(0.7f, 0.15f, 0.1f)),
            ("ammo_9x18", 64, new Color(0.8f, 0.65f, 0.3f)), ("ammo_762x25", 64, new Color(0.8f, 0.6f, 0.3f)), ("ammo_rpg", 4, new Color(0.25f, 0.3f, 0.2f)),
        };

        [MenuItem("KivuVita/12. Set Up Weapons", priority = 12)]
        public static void SetUpFromMenu()
        {
            if (Application.isPlaying) { EditorUtility.DisplayDialog("Weapons", "Stop play mode first.", "OK"); return; }
            string report = SetUpOpenScene();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            EditorUtility.DisplayDialog("Weapons", report, "OK");
        }

        public static string SetUpOpenScene()
        {
            EnableIK("Assets/Models/Characters/Lwano/Lwano.controller");
            Dictionary<string, ItemDefinition> ammo = MakeAmmo();
            Dictionary<string, Material> mats = MakeMaterials();
            var weapons = new Dictionary<string, WeaponDefinition>();
            foreach (Spec s in Specs) weapons[s.id] = MakeWeapon(s, mats);

            GameObject player = GameObject.Find("Player_Lwano");
            string playerNote = "Player_Lwano not found.";
            if (player != null)
            {
                WeaponLoadout l = player.GetComponent<WeaponLoadout>();
                if (l == null) l = player.AddComponent<WeaponLoadout>();
                var so = new SerializedObject(l);
                so.FindProperty("input").objectReferenceValue = player.GetComponent<PlayerInputReader>();
                so.ApplyModifiedPropertiesWithoutUndo();
                var inv = player.GetComponent<KivuVita.Items.Inventory>();
                if (inv != null)
                {
                    var iso = new SerializedObject(inv);
                    SerializedProperty sc = iso.FindProperty("slotCount");
                    if (sc != null && sc.intValue < 10) { sc.intValue = 10; iso.ApplyModifiedPropertiesWithoutUndo(); }
                }
                playerNote = "Lwano can carry 5 weapons (one per tier).";
            }
            int npcs = 0;
            foreach (NpcAgent n in Object.FindObjectsByType<NpcAgent>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (n.GetComponent<NpcHealth>() == null) { n.gameObject.AddComponent<NpcHealth>(); npcs++; }

            int swapped = SwapMeleeItems(weapons);
            BuildTestArea(weapons, ammo);
            AssetDatabase.SaveAssets();
            return $"10 weapons and 7 kinds of ammunition created. {playerNote}\n{npcs} people can now be hurt. {swapped} machete/knife pickups became weapons.\n\n" +
                   "Test area behind Lwano's house (DEV_Weapon_Test_Area). In play: F11 = every weapon + ammo.\n" +
                   "1-5 weapon, LMB fire, RMB aim, R reload, H put away, G drop, wheel = next.";
        }

        // ------------------------------------------------------------------ weapons

        private static WeaponDefinition MakeWeapon(Spec s, Dictionary<string, Material> mats)
        {
            string path = $"Assets/Resources/Weapons/Weapon_{s.id}.asset";
            EnsureFolder("Assets/Resources/Weapons");
            var w = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(path);
            if (w == null) { w = ScriptableObject.CreateInstance<WeaponDefinition>(); AssetDatabase.CreateAsset(w, path); }
            w.id = s.id; w.nameKey = "weapon." + s.id; w.tier = s.tier; w.kind = s.kind; w.automatic = s.auto;
            w.damage = s.dmg; w.roundsPerMinute = s.rpm; w.magazineSize = s.mag; w.reloadTime = s.reloadTime; w.ammoItemId = s.ammo;
            w.range = s.range; w.hipSpread = s.hip; w.aimSpread = s.aim; w.recoil = s.recoil; w.pellets = Mathf.Max(1, s.pellets);
            w.explosionRadius = s.radius; w.aimFieldOfView = s.fov;
            w.model = SetUpModel(s.id, mats);
            w.fireSounds = AssetDatabase.FindAssets(s.kind == WeaponKind.Melee ? "Swing_" : $"Fire_{s.sound}_", new[] { AudioFolder })
                .Select(g => AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(g))).Where(c => c != null).ToArray();
            w.hitSounds = s.kind != WeaponKind.Melee ? new AudioClip[0] : AssetDatabase.FindAssets("Blade_Hit_", new[] { AudioFolder })
                .Select(g => AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(g))).Where(c => c != null).ToArray();
            w.reloadSound = s.reload != null ? AssetDatabase.LoadAssetAtPath<AudioClip>($"{AudioFolder}/Reload_{s.reload}.ogg") : null;
            w.emptySound = AssetDatabase.LoadAssetAtPath<AudioClip>($"{AudioFolder}/Empty_Click.ogg");
            // The echo across the hills: one of the real distant gunshot recordings.
            w.tailSound = s.kind == WeaponKind.Melee ? null : AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Events/Gunshot_Distant_" + (1 + (s.id.Length % 3)) + ".ogg");
            EditorUtility.SetDirty(w);
            return w;
        }

        private static GameObject SetUpModel(string id, Dictionary<string, Material> mats)
        {
            string path = $"{ModelFolder}/{id}.fbx";
            var imp = AssetImporter.GetAtPath(path) as ModelImporter;
            if (imp == null) return null;
            bool changed = false;
            if (imp.importAnimation || imp.animationType != ModelImporterAnimationType.None) { imp.importAnimation = false; imp.animationType = ModelImporterAnimationType.None; changed = true; }
            foreach (var kv in mats)
            {
                var sid = new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key);
                if (!imp.GetExternalObjectMap().TryGetValue(sid, out Object cur) || cur != kv.Value) { imp.AddRemap(sid, kv.Value); changed = true; }
            }
            if (changed) imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        private static Dictionary<string, Material> MakeMaterials()
        {
            EnsureFolder(MatFolder);
            var wood = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/AmbientCG/Wood075/Wood075_Color.jpg");
            var woodN = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/AmbientCG/Wood075/Wood075_NormalGL.jpg");
            var specs = new (string name, Color c, float metal, float smooth, Texture2D tex, Texture2D n)[]
            {
                ("Gunmetal", new Color(0.16f, 0.16f, 0.17f), 0.85f, 0.55f, null, null),
                ("Wood", new Color(0.75f, 0.45f, 0.28f), 0f, 0.45f, wood, woodN),
                ("Polymer", new Color(0.07f, 0.07f, 0.07f), 0f, 0.3f, null, null),
                ("Green", new Color(0.27f, 0.32f, 0.2f), 0.3f, 0.35f, null, null),
                ("Blade", new Color(0.62f, 0.62f, 0.64f), 0.9f, 0.6f, null, null),
                ("Brass", new Color(0.8f, 0.6f, 0.25f), 0.9f, 0.7f, null, null),
            };
            var result = new Dictionary<string, Material>();
            foreach (var s in specs)
            {
                string p = $"{MatFolder}/Weapon_{s.name}.mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(p);
                if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, p); }
                m.SetColor("_BaseColor", s.c); m.SetFloat("_Metallic", s.metal); m.SetFloat("_Smoothness", s.smooth);
                m.SetTexture("_BaseMap", s.tex);
                if (s.tex != null) m.SetTextureScale("_BaseMap", new Vector2(0.3f, 0.3f));
                if (s.n != null) { m.SetTexture("_BumpMap", s.n); m.EnableKeyword("_NORMALMAP"); }
                EditorUtility.SetDirty(m);
                result[s.name] = m;
            }
            return result;
        }

        private static Dictionary<string, ItemDefinition> MakeAmmo()
        {
            var d = new Dictionary<string, ItemDefinition>();
            foreach (var a in Ammo)
            {
                string path = $"Assets/Resources/Items/Item_{a.id}.asset";
                var item = AssetDatabase.LoadAssetAtPath<ItemDefinition>(path);
                if (item == null) { item = ScriptableObject.CreateInstance<ItemDefinition>(); AssetDatabase.CreateAsset(item, path); }
                item.id = a.id; item.nameKey = $"item.{a.id}.name"; item.descriptionKey = $"item.{a.id}.desc";
                item.maxStack = a.stack; item.placeholderColor = a.color;
                item.placeholderSize = a.id == "ammo_rpg" ? new Vector3(0.12f, 0.12f, 0.7f) : new Vector3(0.12f, 0.06f, 0.08f);
                EditorUtility.SetDirty(item);
                d[a.id] = item;
            }
            return d;
        }

        private static void EnableIK(string controllerPath)
        {
            var c = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (c == null) return;
            AnimatorControllerLayer[] layers = c.layers;
            if (layers.Length == 0 || layers[0].iKPass) return;
            layers[0].iKPass = true;
            c.layers = layers;
            EditorUtility.SetDirty(c);
        }

        // ------------------------------------------------------------------ world

        private static int SwapMeleeItems(Dictionary<string, WeaponDefinition> weapons)
        {
            int n = 0;
            foreach (ItemPickup p in Object.FindObjectsByType<ItemPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (p.Item == null || !weapons.TryGetValue(p.Item.id, out WeaponDefinition w) || w.kind != WeaponKind.Melee) continue;
                Transform t = p.transform;
                GameObject go = PlacePickup(w, 0, 0, t.position + Vector3.up * 0.02f, t.rotation * Quaternion.Euler(0f, 0f, 90f), t.parent);
                go.name = "Weapon_" + w.id;
                Object.DestroyImmediate(p.gameObject);
                n++;
            }
            return n;
        }

        private static void BuildTestArea(Dictionary<string, WeaponDefinition> weapons, Dictionary<string, ItemDefinition> ammo)
        {
            GameObject old = GameObject.Find("DEV_Weapon_Test_Area");
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("DEV_Weapon_Test_Area").transform;
            Vector3 c = SakeTownBuilder.LwanoHome + new Vector3(9f, 0f, 2f);
            Terrain t = Terrain.activeTerrain;
            float Y(Vector3 p) => t != null ? t.SampleHeight(p) + t.transform.position.y : 0f;
            var table = GameObject.CreatePrimitive(PrimitiveType.Cube);
            table.name = "Table";
            table.transform.SetParent(root, false);
            table.transform.position = new Vector3(c.x, Y(c) + 0.4f, c.z);
            table.transform.localScale = new Vector3(1.2f, 0.8f, 6f);
            int i = 0;
            foreach (WeaponDefinition w in weapons.Values)
            {
                Vector3 p = new Vector3(c.x, Y(c) + 0.85f, c.z - 2.7f + i * 0.6f);
                PlacePickup(w, -1, w.UsesAmmo ? w.magazineSize * 2 : 0, p, Quaternion.Euler(0f, 90f, 90f), root).AddComponent<Rigidbody>().isKinematic = true;
                i++;
            }
            // Targets: tins and planks to shoot at.
            for (int k = 0; k < 6; k++)
            {
                var tin = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                tin.name = "Target_Tin_Metal";
                tin.transform.SetParent(root, false);
                Vector3 p = c + new Vector3(18f, 0f, -5f + k * 2f);
                tin.transform.position = new Vector3(p.x, Y(p) + 0.25f, p.z);
                tin.transform.localScale = new Vector3(0.3f, 0.25f, 0.3f);
                tin.AddComponent<Rigidbody>().mass = 2f;
            }
        }

        private static GameObject PlacePickup(WeaponDefinition w, int mag, int loose, Vector3 pos, Quaternion rot, Transform parent)
        {
            var go = new GameObject("Weapon_" + w.id);
            go.transform.SetParent(parent, true);
            go.transform.SetPositionAndRotation(pos, rot);
            if (w.model != null)
            {
                var m = (GameObject)PrefabUtility.InstantiatePrefab(w.model, go.transform);
                m.transform.localPosition = Vector3.zero; m.transform.localRotation = Quaternion.identity;
            }
            var b = new Bounds(pos, Vector3.one * 0.1f); bool first = true;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>()) { if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds); }
            var col = go.AddComponent<BoxCollider>();
            col.center = go.transform.InverseTransformPoint(b.center);
            Vector3 size = go.transform.InverseTransformVector(b.size);
            col.size = new Vector3(Mathf.Max(0.06f, Mathf.Abs(size.x)), Mathf.Max(0.06f, Mathf.Abs(size.y)), Mathf.Max(0.06f, Mathf.Abs(size.z)));
            go.AddComponent<WeaponPickup>().Setup(w, mag, loose);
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

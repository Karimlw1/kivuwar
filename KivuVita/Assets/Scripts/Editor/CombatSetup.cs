using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using KivuVita.Combat;
using KivuVita.NPC;
using KivuVita.Weapons;

namespace KivuVita.EditorTools
{
    /// <summary>
    /// KivuVita > 13: who fights. Every townsperson gets combat behaviour (a few brave men punch back),
    /// some men become armed guards and watchmen, a pool of bandits waits for the night, and Lwano gets his fists.
    /// Run after 10 (NPCs) and 12 (weapons). Menu 10 also runs this at the end.
    /// </summary>
    public static class CombatSetup
    {
        private const int GuardCount = 8, BanditCount = 7, SoldierCount = 8;

        [MenuItem("KivuVita/13. Set Up Combat (fights, guards, bandits)", priority = 13)]
        public static void SetUpFromMenu()
        {
            if (Application.isPlaying) { EditorUtility.DisplayDialog("Combat", "Stop play mode first.", "OK"); return; }
            string report = SetUpOpenScene();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            EditorUtility.DisplayDialog("Combat", report, "OK");
        }

        public static string SetUpOpenScene()
        {
            GameObject npcs = GameObject.Find("NPCs");
            if (npcs == null) return "No NPCs in the scene: run KivuVita > 10 first.";
            Random.State saved = Random.state;
            Random.InitState(77);
            try
            {
                var machete = W("machete"); var knife = W("knife"); var shotgun = W("shotgun");
                var makarov = W("makarov"); var tt33 = W("tt33");

                // ---- townspeople and family
                var town = npcs.GetComponentsInChildren<NpcAgent>(true).ToList();
                int brave = 0;
                foreach (NpcAgent a in town)
                {
                    bool male = a.name.StartsWith("Man_") || a.name == "Papa" || a.name == "Omari" || a.name == "Jeanbeck";
                    bool isBrave = a.name == "Omari" || a.name == "Jeanbeck" || (a.name.StartsWith("Man_") && Random.value < 0.35f);
                    if (isBrave) brave++;
                    float skill = a.name == "Jeanbeck" ? 0.9f : a.name == "Omari" ? 0.75f : Random.Range(0.25f, 0.65f);
                    Combat(a.gameObject, Faction.Civilian, isBrave, skill, male ? "npc.townsperson" : "npc.townswoman");
                    // Young men (not grey-haired): the ones the Katanyama come for.
                    var look = a.GetComponent<NpcAppearance>();
                    bool grey = look != null && look.HairTint.r < 0.9f && Mathf.Abs(look.HairTint.r - look.HairTint.b) < 0.05f;
                    a.GetComponent<NpcCombat>().SetYoung(a.name.StartsWith("Man_") && !grey);
                }

                // ---- market vendors sell food, water and first aid, and give delivery work
                int shops = 0;
                foreach (NpcAgent a in town.Where(t => t.Role == NpcRole.Vendor))
                {
                    foreach (var sc in a.GetComponents<StoryCharacter>()) Object.DestroyImmediate(sc);
                    if (a.GetComponent<KivuVita.Economy.VendorShop>() == null) a.gameObject.AddComponent<KivuVita.Economy.VendorShop>();
                    shops++;
                }

                // ---- guards and watchmen: men who stand still (vendors' guards, idlers), spread over the town
                var candidates = town.Where(a => a.name.StartsWith("Man_") && a.Role != NpcRole.Wanderer && a.Role != NpcRole.Story && a.Role != NpcRole.Vendor).ToList();
                var guards = new List<NpcAgent>();
                while (guards.Count < GuardCount && candidates.Count > 0)
                {
                    // Farthest from the guards chosen so far, so they cover the whole town.
                    NpcAgent best = candidates.OrderByDescending(c => guards.Count == 0 ? Random.value : guards.Min(g => Vector3.Distance(g.transform.position, c.transform.position))).First();
                    candidates.Remove(best);
                    guards.Add(best);
                }
                WeaponDefinition[] guardKit = { machete, shotgun, makarov, machete, tt33, shotgun, machete, makarov };
                for (int i = 0; i < guards.Count; i++)
                {
                    NpcAgent g = guards[i];
                    g.name = g.name.Replace("Man_", "Guard_");
                    g.ReactsToAlarm = false;
                    g.GoesInside = false;
                    Combat(g.gameObject, Faction.Guard, false, Random.Range(0.5f, 0.8f), "npc.guard");
                    Arms(g.gameObject, guardKit[i % guardKit.Length]);
                    var app = g.GetComponent<NpcAppearance>();
                    if (app != null) { app.Set(new Color(0.35f, 0.42f, 0.3f), Color.white, new Color(0.25f, 0.2f, 0.15f)); EditorUtility.SetDirty(app); }   // khaki
                }

                // ---- bandits: a hidden pool, sent out at night by BanditGangs
                GameObject old = GameObject.Find("Bandits");
                if (old != null) Object.DestroyImmediate(old);
                var root = new GameObject("Bandits");
                root.AddComponent<BanditGangs>();
                var men = town.Where(a => a.name.StartsWith("Man_")).ToList();
                WeaponDefinition[] banditKit = { machete, makarov, machete, knife, tt33, machete, machete };
                for (int i = 0; i < BanditCount && men.Count > 0; i++)
                {
                    GameObject src = men[Random.Range(0, men.Count)].gameObject;
                    GameObject b = Object.Instantiate(src, root.transform);
                    b.name = $"Bandit_{i:00}";
                    foreach (var sc in b.GetComponents<StoryCharacter>()) Object.DestroyImmediate(sc);
                    foreach (var ar in b.GetComponents<NpcArms>()) Object.DestroyImmediate(ar);
                    foreach (var vs in b.GetComponents<KivuVita.Economy.VendorShop>()) Object.DestroyImmediate(vs);
                    foreach (var lf in b.GetComponents<KivuVita.Life.NpcLife>()) Object.DestroyImmediate(lf);
                    b.AddComponent<BanditDemand>();
                    var agent = b.GetComponent<NpcAgent>();
                    agent.ReactsToAlarm = false;
                    agent.GoesInside = false;
                    Combat(b, Faction.Bandit, false, Random.Range(0.4f, 0.7f), "npc.bandit");
                    Arms(b, banditKit[i % banditKit.Length]);
                    var app = b.GetComponent<NpcAppearance>();
                    if (app != null) app.Set(new Color(0.18f, 0.18f, 0.2f), Color.white, new Color(0.15f, 0.15f, 0.15f));   // dark clothes
                    Animator anim = b.GetComponentInChildren<Animator>();
                    if (anim != null) anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                }

                // ---- Katanyama: soldiers in pairs, hidden until the story sends them in
                GameObject oldK = GameObject.Find("Katanyama");
                if (oldK != null) Object.DestroyImmediate(oldK);
                var kroot = new GameObject("Katanyama");
                kroot.AddComponent<KatanyamaPatrols>();
                var routes = new List<Vector3[]> { new[] { new Vector3(0f, 0f, -55f), new Vector3(0f, 0f, 55f) } };
                foreach (Vector2[] line in SakeTownBuilder.Paths)
                    if (line.Length >= 3) routes.Add(line.Select(v => new Vector3(v.x, 0f, v.y)).ToArray());
                WeaponDefinition ak = W("ak47"), fal = W("fal"), sks = W("sks"), pkm = W("pkm");
                WeaponDefinition[] soldierKit = { ak, ak, fal, ak, sks, pkm, ak, fal };
                for (int i = 0; i < SoldierCount && men.Count > 0; i++)
                {
                    Vector3[] route = routes[(i / 2) % routes.Count];
                    // A round trip: there and back along the path.
                    var loop = route.Concat(route.Reverse().Skip(1).Take(Mathf.Max(0, route.Length - 2))).ToArray();
                    GameObject src = men[Random.Range(0, men.Count)].gameObject;
                    GameObject k = Object.Instantiate(src, kroot.transform);
                    k.name = $"Katanyama_{i:00}";
                    foreach (var sc in k.GetComponents<StoryCharacter>()) Object.DestroyImmediate(sc);
                    foreach (var ar in k.GetComponents<NpcArms>()) Object.DestroyImmediate(ar);
                    foreach (var vs in k.GetComponents<KivuVita.Economy.VendorShop>()) Object.DestroyImmediate(vs);
                    foreach (var lf in k.GetComponents<KivuVita.Life.NpcLife>()) Object.DestroyImmediate(lf);
                    Vector3 start = loop[(i % 2) * (loop.Length / 2)] + new Vector3(i % 2 == 0 ? 0.8f : -0.8f, 0f, 0f);
                    if (UnityEngine.AI.NavMesh.SamplePosition(start, out UnityEngine.AI.NavMeshHit hit, 5f, UnityEngine.AI.NavMesh.AllAreas)) start = hit.position;
                    k.transform.position = start;
                    var agent = k.GetComponent<NpcAgent>();
                    agent.ReactsToAlarm = false;
                    agent.GoesInside = false;
                    Combat(k, Faction.Katanyama, false, Random.Range(0.55f, 0.8f), "npc.katanyama");
                    k.GetComponent<NpcCombat>().SetPatrol(loop);
                    k.GetComponent<NpcCombat>().SetYoung(false);
                    if (k.GetComponent<KatanyamaArrest>() == null) k.AddComponent<KatanyamaArrest>();
                    Arms(k, soldierKit[i % soldierKit.Length] ?? ak);
                    var app = k.GetComponent<NpcAppearance>();
                    if (app != null) app.Set(new Color(0.28f, 0.33f, 0.22f), new Color(0.3f, 0.3f, 0.3f), new Color(0.12f, 0.12f, 0.1f));   // olive fatigues
                    Animator anim = k.GetComponentInChildren<Animator>();
                    if (anim != null) anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                }

                // ---- Lwano
                GameObject player = GameObject.Find("Player_Lwano");
                string fists = "Lwano: not found";
                if (player != null)
                {
                    if (player.GetComponent<PlayerFists>() == null) player.AddComponent<PlayerFists>();
                    if (player.GetComponent<PlayerDamageable>() == null) player.AddComponent<PlayerDamageable>();
                    if (player.GetComponent<KivuVita.Economy.Wallet>() == null) player.AddComponent<KivuVita.Economy.Wallet>();
                    if (player.GetComponent<CallAllies>() == null) player.AddComponent<CallAllies>();
                    NpcAgent jean = town.FirstOrDefault(t => t.name == "Jeanbeck");
                    if (jean != null) Arms(jean.gameObject, machete);   // he carries it, but only draws it to defend Lwano
                    fists = "Lwano: fists ready";
                }

                string life = LifeSetup.SetUpOpenScene(npcs);
                life += " " + StorySetup.SetUpOpenScene().Split('\n')[0];   // story zones follow the houses (family, Lwano, Goma road)
                life += " " + GraphicsUpgrade.Run() + " " + MontageSetup.Build() + " " + LookSetup.AddAmbientOcclusion();
                string missing = machete == null || makarov == null ? "\nWeapons not found: run KivuVita > 12 first, then 13 again." : "";
                return $"{town.Count} people can now react to fights ({brave} brave ones punch back).\n" +
                       $"{guards.Count} armed guards and watchmen.\n{root.transform.childCount} bandits wait for the night.\n{kroot.transform.childCount} Katanyama soldiers wait for the story (Shift+F12 to test).\n{shops} vendors sell food and give work (E).\n{fists}, NSG Cash wallet added, B calls Omari and Jeanbeck.\n{life}{missing}\n\n" +
                       "No weapon out (H): left mouse punch, Z kick, right mouse block, Q dodge.\n" +
                       "F12 = bandits now (dev). Fight animations: run KivuVita > 4 after adding Mixamo clips, then 10.";
            }
            finally { Random.state = saved; }
        }

        private static WeaponDefinition W(string id) => Resources.Load<WeaponDefinition>("Weapons/Weapon_" + id);

        private static void Combat(GameObject go, Faction f, bool brave, float skill, string speaker)
        {
            NpcCombat c = go.GetComponent<NpcCombat>();
            if (c == null) c = go.AddComponent<NpcCombat>();
            c.Configure(f, brave, skill, speaker);
            EditorUtility.SetDirty(c);
            NpcAgent a = go.GetComponent<NpcAgent>();
            if (a != null) EditorUtility.SetDirty(a);
        }

        private static void Arms(GameObject go, WeaponDefinition w)
        {
            if (w == null) return;
            NpcArms arms = go.GetComponent<NpcArms>();
            if (arms == null) arms = go.AddComponent<NpcArms>();
            var so = new SerializedObject(arms);
            so.FindProperty("weapon").objectReferenceValue = w;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}

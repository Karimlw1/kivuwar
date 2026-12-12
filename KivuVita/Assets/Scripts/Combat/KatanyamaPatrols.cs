using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using KivuVita.NPC;
using KivuVita.Story;

namespace KivuVita.Combat
{
    /// <summary>
    /// The Katanyama soldiers: hidden until the story sends them in (story command "event:katanyama",
    /// "event:katanyama_off" to withdraw). Then they patrol in pairs and hunt Lwano.
    /// Shows a detection bar at the top of the screen while a soldier is getting suspicious.
    /// Dev key: Shift+F12 = send them in / pull them out.
    /// </summary>
    public class KatanyamaPatrols : MonoBehaviour
    {
        [SerializeField] private bool devKeys = true;
        private readonly List<NpcCombat> soldiers = new List<NpcCombat>();
        private bool deployed;
        private Image bar, back;
        private CanvasGroup group;

        public static KatanyamaPatrols Instance { get; private set; }
        public bool Deployed => deployed;
        /// <summary>Settings: show the detection bar.</summary>
        public static bool ShowDetection = true;
        /// <summary>The night raid (Act I end): they take people every few seconds, not every half minute.</summary>
        public static bool Hunt;

        private float nextConscript;
        private bool conscripting;

        private void Awake()
        {
            Instance = this;
            NpcCombat.PlayerWanted = false;
            foreach (NpcCombat c in GetComponentsInChildren<NpcCombat>(true)) { soldiers.Add(c); c.gameObject.SetActive(false); }
            BuildHud();
        }

        private void OnEnable() => StoryCommands.Fired += OnStoryEvent;
        private void OnDisable() => StoryCommands.Fired -= OnStoryEvent;

        private void OnStoryEvent(string e)
        {
            if (e == "katanyama") Deploy(true);
            else if (e == "katanyama_off") Deploy(false);
        }

        private static readonly Color Camo = new Color(0.47f, 0.52f, 0.34f), Beret = new Color(0.5f, 0.05f, 0.06f);
        private static Material beretMat;

        /// <summary>
        /// They have to read as soldiers, even at night: lighter olive fatigues (the old dark olive vanished in the
        /// dark), a dark red beret and a red armband, the Katanyama's colours. Done once per soldier.
        /// </summary>
        public static void SoldierLook(GameObject soldier)
        {
            if (soldier.transform.Find("Katanyama_Kit") != null) return;
            new GameObject("Katanyama_Kit").transform.SetParent(soldier.transform, false);
            var block = new MaterialPropertyBlock();
            foreach (Renderer r in soldier.GetComponentsInChildren<Renderer>(true))
            {
                string n = r.name.ToLowerInvariant();
                if (!n.Contains("suit") && !n.Contains("cloth") && !n.Contains("pants") && !n.Contains("shirt")) continue;
                r.GetPropertyBlock(block); block.SetColor("_BaseColor", Camo); r.SetPropertyBlock(block);
            }
            Animator anim = soldier.GetComponentInChildren<Animator>();
            if (anim == null || !anim.isHuman) return;
            if (beretMat == null) { beretMat = new Material(Shader.Find("Universal Render Pipeline/Lit")); beretMat.SetColor("_BaseColor", Beret); beretMat.SetFloat("_Smoothness", 0.1f); }
            Transform head = anim.GetBoneTransform(HumanBodyBones.Head), arm = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            if (head != null)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Sphere); Object.Destroy(b.GetComponent<Collider>());
                b.name = "Beret"; b.GetComponent<Renderer>().sharedMaterial = beretMat;
                b.transform.SetPositionAndRotation(head.position + Vector3.up * 0.13f + soldier.transform.forward * 0.01f, Quaternion.Euler(0f, soldier.transform.eulerAngles.y, -12f));
                b.transform.localScale = new Vector3(0.23f, 0.075f, 0.25f);
                b.transform.SetParent(head, true);
            }
            if (arm != null && arm.childCount > 0)
            {
                Transform elbow = arm.GetChild(0);
                var band = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Object.Destroy(band.GetComponent<Collider>());
                band.name = "Armband"; band.GetComponent<Renderer>().sharedMaterial = beretMat;
                band.transform.SetPositionAndRotation(Vector3.Lerp(arm.position, elbow.position, 0.45f), Quaternion.FromToRotation(Vector3.up, elbow.position - arm.position));
                band.transform.localScale = new Vector3(0.105f, 0.04f, 0.105f);
                band.transform.SetParent(arm, true);
            }
        }

        public void Deploy(bool on)
        {
            deployed = on;
            foreach (NpcCombat s in soldiers)
            {
                if (s == null || s.GetComponent<NpcHealth>().IsDead) continue;
                s.gameObject.SetActive(on);
                if (!on) continue;
                SoldierLook(s.gameObject);
                var agent = s.GetComponent<NavMeshAgent>();
                if (agent != null && !agent.isOnNavMesh && NavMesh.SamplePosition(s.transform.position, out NavMeshHit hit, 5f, NavMesh.AllAreas)) agent.Warp(hit.position);
            }
            UI.HudMessages.Show(on ? "msg.katanyama_in" : "msg.katanyama_out");
        }

        private void Update()
        {
            if (devKeys && Keyboard.current != null && Keyboard.current.f12Key.wasPressedThisFrame && Keyboard.current.shiftKey.isPressed) Deploy(!deployed);
            if (deployed && !conscripting && Time.time > nextConscript)
            {
                nextConscript = Time.time + (Hunt ? Random.Range(6f, 12f) : Random.Range(25f, 45f));
                TryConscript();
            }
            float d = deployed && ShowDetection ? NpcCombat.Detection : 0f;
            group.alpha = Mathf.MoveTowards(group.alpha, d > 0.02f ? 1f : 0f, Time.deltaTime * 3f);
            bar.fillAmount = Mathf.MoveTowards(bar.fillAmount, d, Time.deltaTime * 4f);
            bar.color = d >= 0.99f ? new Color(0.9f, 0.15f, 0.1f) : d >= 0.5f ? new Color(0.82f, 0.07f, 0.09f, 0.7f) : new Color(1f, 1f, 1f, 0.85f);
        }

        // ------------------------------------------------------------------ taking young men

        /// <summary>A soldier picks a young man in the street: "You're coming with us." Most obey; those who run are shot.
        /// Old men and women are left alone.</summary>
        private void TryConscript()
        {
            Transform p = CombatEvents.Player;
            if (p == null) return;
            var men = FindObjectsByType<NpcCombat>(FindObjectsSortMode.None);
            foreach (NpcCombat soldier in soldiers)
            {
                if (soldier == null || !soldier.isActiveAndEnabled || soldier.Busy) continue;
                NpcCombat best = null; float bestD = 30f;
                foreach (NpcCombat m in men)
                {
                    if (m == null || m.Faction != Faction.Civilian || !m.Young || m.Busy || m.AllyMode || !m.isActiveAndEnabled) continue;
                    float d = Vector3.Distance(m.transform.position, soldier.transform.position);
                    if (d < bestD) { bestD = d; best = m; }
                }
                if (best == null) continue;
                if (Vector3.Distance(best.transform.position, p.position) > 45f) continue;   // only where Lwano can see it happen
                StartCoroutine(Conscript(soldier, best));
                return;
            }
        }

        private IEnumerator Conscript(NpcCombat soldier, NpcCombat man)
        {
            conscripting = true;
            var sa = soldier.GetComponent<NpcAgent>(); var ma = man.GetComponent<NpcAgent>();
            for (float t = 0f; t < 25f; t += 0.25f)
            {
                if (!Alive(soldier) || !Alive(man) || soldier.Busy) { conscripting = false; yield break; }
                if (Vector3.Distance(soldier.transform.position, man.transform.position) < 2.5f) break;
                sa.MoveTo(man.transform.position, sa.WalkSpeed * 1.4f);
                yield return new WaitForSeconds(0.25f);
            }
            if (!Alive(soldier) || !Alive(man)) { conscripting = false; yield break; }
            sa.Hold(); ma.Hold();
            man.transform.rotation = Quaternion.LookRotation(Flat(soldier.transform.position - man.transform.position));
            soldier.transform.rotation = Quaternion.LookRotation(Flat(man.transform.position - soldier.transform.position));
            var arms = soldier.GetComponent<NpcArms>();
            if (arms != null) { arms.Draw(true); arms.AimAt(man.transform.position + Vector3.up * 1.3f, true); }
            soldier.Say("bark.katanyama.conscript");
            yield return new WaitForSeconds(3f);
            if (!Alive(soldier) || !Alive(man)) { conscripting = false; yield break; }
            if (Random.value < 0.7f)
            {
                // He goes with them, hands up, walking in front of the soldier, out of town.
                man.Say("bark.civ.comply");
                Vector3 away = Flat(man.transform.position - CombatEvents.Player.position).normalized;
                Vector3 exit = man.transform.position + away * 60f;
                if (NavMesh.SamplePosition(exit, out NavMeshHit hit, 10f, NavMesh.AllAreas)) exit = hit.position;
                if (arms != null) arms.AimAt(man.transform.position + Vector3.up * 1.3f, false);
                for (float t = 0f; t < 30f; t += 0.5f)
                {
                    if (!Alive(soldier) || !Alive(man)) break;
                    ma.MoveTo(exit, ma.WalkSpeed);
                    sa.MoveTo(man.transform.position - man.transform.forward * 1.6f, sa.WalkSpeed * 1.1f);
                    if (Vector3.Distance(man.transform.position, CombatEvents.Player.position) > 50f) break;
                    yield return new WaitForSeconds(0.5f);
                }
                if (Alive(man))
                {
                    // Taken: he is gone from the town.
                    NpcPopulation.KeepHidden.Add(ma);
                    man.gameObject.SetActive(false);
                }
                if (Alive(soldier)) { soldier.Calm(); if (arms != null) arms.Draw(false); }
            }
            else
            {
                man.Say("bark.civ.refuse");
                ma.FleeFrom(soldier.transform.position);
                yield return new WaitForSeconds(0.8f);
                if (Alive(soldier) && Alive(man)) soldier.StartFight(man.transform, true);
            }
            conscripting = false;
        }

        private static bool Alive(NpcCombat c) => c != null && c.isActiveAndEnabled && !c.GetComponent<NpcHealth>().IsDead;
        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude < 0.001f ? Vector3.forward : v; }

        /// <summary>A thin bar under the top edge: white = noticed something, orange = coming to look, red = seen.</summary>
        private void BuildHud()
        {
            var canvasGo = new GameObject("Detection_HUD", typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            group = canvasGo.GetComponent<CanvasGroup>();
            group.alpha = 0f; group.interactable = false; group.blocksRaycasts = false;
            back = MakeBar(canvasGo.transform, "Back", new Color(0f, 0f, 0f, 0.45f));
            bar = MakeBar(canvasGo.transform, "Fill", Color.white);
            bar.type = Image.Type.Filled;
            bar.fillMethod = Image.FillMethod.Horizontal;
            bar.fillOrigin = (int)Image.OriginHorizontal.Left;
            bar.fillAmount = 0f;
        }

        private static Image MakeBar(Transform parent, string name, Color c)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -70f);
            rt.sizeDelta = new Vector2(260f, 6f);
            var img = go.GetComponent<Image>();
            img.color = c;
            img.sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f));
            img.raycastTarget = false;
            return img;
        }
    }
}

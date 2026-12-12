using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using TMPro;
using KivuVita.Cameras;
using KivuVita.Combat;
using KivuVita.Dialogue;
using KivuVita.Localization;
using KivuVita.NPC;
using KivuVita.Player;
using KivuVita.Weapons;
using KivuVita.World;

namespace KivuVita.Story
{
    /// <summary>
    /// The opening (the present), before the player takes control: 02:47, Lwano alone, hiding in the banana grove
    /// while Katanyama soldiers with torches search the path and move on. Then "8 hours earlier" and the evening begins.
    /// The night story catches up with this moment after the letter ("Back to the present").
    /// Not playable. Space / Enter / A skips it.
    /// </summary>
    public class ColdOpen : MonoBehaviour
    {
        [SerializeField] private Vector3 runFrom = new Vector3(23f, 0f, 43f);
        [SerializeField] private Vector3 hideAt = new Vector3(44f, 0f, 13f);
        [SerializeField] private float nightHour = 2.78f;

        private class Actor
        {
            public GameObject go; public NavMeshAgent agent; public Animator anim; public Light torch;
            public bool crouch;
            public Transform head;
        }

        private readonly List<Actor> actors = new List<Actor>();
        private Actor lwano;
        private readonly List<Actor> soldiers = new List<Actor>();
        private Transform shot;
        private CameraModeController cam;
        private PlayerInputReader input;
        private CanvasGroup black;
        /// <summary>How long each chase shot lasts compared to before (shorter = more cut up).</summary>
        public static float Pace = 1f;
        private int shotsPlayed;
        private TextMeshProUGUI title;
        private AudioSource voice;
        private DialogueFile lines;
        private bool skip;
        public bool Done { get; private set; }

        /// <summary>Where Lwano hides in the banana grove (the present). The night story comes back here.</summary>
        public static readonly Vector3 HidePoint = new Vector3(44f, 0f, 13f);
        /// <summary>The way Lwano looks out of the grove (towards the soldiers' path).</summary>
        public static Vector3 HideFacing { get { Vector3 d = new Vector3(23f, 0f, 43f) - HidePoint; d.y = 0f; return d.normalized; } }

        private bool go;

        /// <summary>Old entry point: gets ready and plays at once.</summary>
        public static IEnumerator Play()
        {
            ColdOpen co = Begin();
            co.Go();
            while (!co.Done) yield return null;
            Destroy(co.gameObject);
        }

        /// <summary>Gets the scene ready behind a black screen (and behind the logo) without showing it yet.</summary>
        public static ColdOpen Begin()
        {
            var co = new GameObject("Cold_Open").AddComponent<ColdOpen>();
            co.StartCoroutine(co.Run());
            return co;
        }

        /// <summary>Starts the scene that Begin() prepared.</summary>
        public void Go() => go = true;
        public bool Ready { get; private set; }

        private void Update()
        {
            Keyboard k = Keyboard.current; Gamepad g = Gamepad.current;
            if (go && ((k != null && (k.spaceKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame)) || (g != null && g.buttonSouth.wasPressedThisFrame))) skip = true;
            foreach (Actor a in actors)
            {
                if (a.go == null || a.anim == null || a.agent == null) continue;
                Vector3 v = a.agent.velocity; v.y = 0f;
                a.anim.SetFloat("Speed", v.magnitude, 0.1f, Time.deltaTime);
                a.anim.SetBool("Crouch", a.crouch);
                if (v.sqrMagnitude > 0.05f) a.go.transform.rotation = Quaternion.RotateTowards(a.go.transform.rotation, Quaternion.LookRotation(v), 540f * Time.deltaTime);
            }
        }

        // ------------------------------------------------------------------ the scene, shot by shot

        private Vector3 Head(Actor a) => a == null ? hideAt : (a.head != null ? a.head.position : a.go.transform.position + Vector3.up * 1.6f);
        private Vector3 Side(Actor a) => Vector3.Cross(Vector3.up, Fwd(a));
        private Vector3 Fwd(Actor a) { Vector3 f = a != null ? a.go.transform.forward : Dir(); f.y = 0f; return f.sqrMagnitude < 0.01f ? Dir() : f.normalized; }

        /// <summary>Holds one shot for a while. place() gives (camera, focus point) each frame.</summary>
        private IEnumerator Shot(float seconds, System.Func<(Vector3 cam, Vector3 look)> place, float follow = 7f, float shake = 0.6f, bool cut = true)
        {
            if (skip) yield break;
            cutNow = cut;
            seconds *= Pace;
            if (cut && shotsPlayed++ > 0 && black != null) { black.alpha = 1f; yield return new WaitForSeconds(0.09f); black.alpha = 0f; }
            for (float t = 0f; t < seconds && !skip; t += Time.deltaTime)
            {
                var (c, l) = place();
                // Hand-held: a little breathing movement.
                float n = Time.time * 1.7f;
                c += new Vector3(Mathf.PerlinNoise(n, 0f) - 0.5f, Mathf.PerlinNoise(0f, n) - 0.5f, Mathf.PerlinNoise(n, n) - 0.5f) * 0.09f * shake;
                Frame(c, l, follow);
                Focus(Vector3.Distance(shot.position, l));
                ClearView(l);
                SweepTorches();
                yield return null;
            }
        }

        /// <summary>
        /// The present, 02:47: Lwano alone, crouched in the banana grove. Torches come along the path, a shot is
        /// fired somewhere, the soldiers search, give up and move on. His promise. Then "8 hours earlier".
        /// Few, simple shots: faces, light and sound do the work.
        /// </summary>
        private IEnumerator Run()
        {
            cam = FindFirstObjectByType<CameraModeController>();
            input = FindFirstObjectByType<PlayerInputReader>();
            if (input != null) input.SetGameplayInputEnabled(false);
            BuildOverlay();
            black.alpha = 1f;
            HideHud(true);
            lines = DialogueRunner.Load("act1_coldopen");
            if (TimeOfDay.Instance != null) { TimeOfDay.Instance.SetTime(nightHour); TimeOfDay.Instance.SetRunning(false); }   // the clock stays at 02:47 for the scene
            if (WeatherController.Instance != null) WeatherController.Instance.SetWeather(WeatherType.Storm, 0f);   // rain and lightning
            SkyOverride.Push("StormSky", 0.06f);   // heavy overcast, almost black

            if (!Cast()) { Ready = true; while (!go) yield return null; yield return Finish(); yield break; }
            shot = new GameObject("ColdOpen_Shot").transform;
            BuildLook();
            CollectFoliage();
            if (cam != null) cam.SetStoryOverride(shot, 0f);
            // Behind the logo: put the camera on the first shot so the grove, the rain and the faces are loaded
            // and drawn once before anyone sees them. The voices are loaded now too.
            Vector3 toward = Fwd(lwano), side = Side(lwano);
            Frame(Head(lwano) + toward * 0.85f + side * 0.3f, Head(lwano), 0f);
            foreach (int i in new[] { 1, 4, 6, 7 }) Resources.Load<AudioClip>($"Voices/{(Loc.Language == "fr" ? "fr" : "en")}/act1_coldopen_{i}");
            for (int i = 0; i < 3; i++) { ClearView(Head(lwano)); yield return null; }
            Ready = true;
            while (!go) yield return null;

            // Black. The place and the time.
            title.text = Loc.Get("coldopen.place");
            yield return Wait(3f);
            title.text = "";
            // The soldiers walk along the path in front of the grove.
            for (int i = 0; i < soldiers.Count; i++) Go(soldiers[i], hideAt + toward * 5.5f + side * ((i - 1) * 2.2f), 1.6f);
            StartCoroutine(FadeTo(0f, 1.5f));

            // 1. Lwano's eyes between the leaves. A shout and shots somewhere behind the houses.
            StartCoroutine(After(1.4f, () => Say(1)));
            StartCoroutine(After(2.4f, () => FireInAir(soldiers.Count - 1)));
            yield return Shot(5f, () => CloseUp(lwano, Soldier0()), 5f, 0.25f);
            // 2. Over his shoulder, through the stems: the torches coming.
            StartCoroutine(After(1f, () => Say(4)));
            yield return Shot(5f, () => (Head(lwano) - toward * 0.55f + side * 0.35f + Vector3.up * 0.05f, Head(Soldier0())), 4f, 0.35f);
            // 3. Wide and low: how small he is in the grove, light sweeping over the leaves.
            yield return Shot(4f, () => (lwano.go.transform.position + side * 3.4f + toward * 1.2f + Vector3.up * 0.45f, lwano.go.transform.position + Vector3.up * 0.7f), 3f, 0.3f);
            // 4. Close again. Holding his breath.
            yield return Shot(3.5f, () => CloseUp(lwano, Soldier0()), 5f, 0.15f);
            // 5. They give up and move on.
            for (int i = 0; i < soldiers.Count; i++) Go(soldiers[i], soldiers[i].go.transform.position - side * 28f + toward * 6f, 2.2f);
            StartCoroutine(After(0.6f, () => Say(6)));
            yield return Shot(5f, () => (Head(lwano) - toward * 0.55f - side * 0.35f + Vector3.up * 0.05f, Head(Soldier0())), 3f, 0.3f);
            // 6. Slow push in on his face. The promise.
            yield return Wait(0.8f);
            StartCoroutine(After(1.4f, () => Say(7)));
            float push = 0f;
            yield return Shot(6.5f, () => { push += Time.deltaTime * 0.08f; return (Head(lwano) + toward * (1.7f - push) + side * 0.15f + Vector3.up * 0.04f, Head(lwano)); }, 3f, 0.15f);

            // "8 HOURS EARLIER..." over Sake at dusk.
            yield return FadeTo(1f, 1f);
            RestoreFoliage();
            foreach (Actor a in actors) if (a.go != null) a.go.SetActive(false);
            if (cam != null) cam.ClearStoryOverride(0f);
            yield return OpeningMontage.PlayDuskTitle();
            yield return Finish();
        }

        // ------------------------------------------------------------------ no HUD during the film

        private readonly List<Canvas> hudHidden = new List<Canvas>();

        /// <summary>Health, money, clock, map, weapons: all screen UI except the film's own is hidden while it plays.</summary>
        private void HideHud(bool hide)
        {
            DialogueRunner.SetCinematic(hide);
            if (hide)
            {
                foreach (Canvas c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                {
                    if (!c.isRootCanvas || c.renderMode == RenderMode.WorldSpace || !c.enabled) continue;
                    if (c.transform.IsChildOf(transform) || c.GetComponent<NsgLogo>() != null || c.sortingOrder >= 32000) continue;
                    if (c.name.Contains("Subtitle") || c.name.Contains("Dialogue") || (DialogueRunner.Instance != null && c.transform.IsChildOf(DialogueRunner.Instance.transform))) continue;   // the barks still show
                    c.enabled = false; hudHidden.Add(c);
                }
            }
            else { foreach (Canvas c in hudHidden) if (c != null) c.enabled = true; hudHidden.Clear(); }
        }

        // ------------------------------------------------------------------ nothing between the camera and the actors

        private readonly List<Renderer> foliage = new List<Renderer>();
        private readonly HashSet<Renderer> hiddenNow = new HashSet<Renderer>();

        private void CollectFoliage()
        {
            Vector3 c = (runFrom + hideAt) / 2f;
            float r = Vector3.Distance(runFrom, hideAt) / 2f + 20f;
            foreach (Renderer rd in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!rd.enabled || rd is ParticleSystemRenderer) continue;
                if ((rd.bounds.center - c).sqrMagnitude > r * r) continue;
                string n = rd.name + " " + (rd.transform.parent != null ? rd.transform.parent.name : "") + " " + rd.transform.root.name;
                n = n.ToLowerInvariant();
                if (n.Contains("banana") || n.Contains("leaf") || n.Contains("tree") || n.Contains("shrub") || n.Contains("mango") ||
                    n.Contains("palm") || n.Contains("ficus") || n.Contains("eucalyptus") || n.Contains("bush") || n.Contains("grass") || n.Contains("cloth"))
                    foliage.Add(rd);
            }
        }

        /// <summary>Leaves and branches between the lens and the faces are hidden for the shot.</summary>
        private void ClearView(Vector3 subject)
        {
            if (shot == null) return;
            Vector3 from = shot.position;
            Vector3 d = subject - from;
            float dist = d.magnitude;
            var ray = new Ray(from, d / Mathf.Max(0.01f, dist));
            foreach (Renderer rd in foliage)
            {
                if (rd == null) continue;
                Bounds b = rd.bounds; b.Expand(0.15f);
                bool blocks = (b.IntersectRay(ray, out float hit) && hit < dist - 0.25f) || b.Contains(from);
                if (blocks && rd.enabled) { rd.enabled = false; hiddenNow.Add(rd); }
                else if (!blocks && hiddenNow.Contains(rd)) { rd.enabled = true; hiddenNow.Remove(rd); }
            }
        }

        private void RestoreFoliage()
        {
            foreach (Renderer rd in hiddenNow) if (rd != null) rd.enabled = true;
            hiddenNow.Clear();
        }

        /// <summary>A close shot of one face, from in front of him, never inside the other one.</summary>
        private (Vector3, Vector3) CloseUp(Actor who, Actor other)
        {
            Vector3 face = Head(who);
            Vector3 f = Fwd(who);
            Vector3 away = Vector3.Cross(Vector3.up, f);
            if (Vector3.Dot(away, Head(other) - face) > 0f) away = -away;      // swing to the side away from the other one
            Vector3 c = face + f * 0.85f + away * 0.3f + Vector3.up * 0.03f;
            Vector3 o = Head(other);
            if ((c - o).sqrMagnitude < 0.5f * 0.5f) c += (c - o).normalized * 0.4f;
            return (c, face);
        }

        private Actor Soldier0() => soldiers.Count > 0 ? soldiers[0] : lwano;
        private IEnumerator After(float s, System.Action a) { yield return new WaitForSeconds(s); if (!skip) a(); }

        // ------------------------------------------------------------------ look: focus, grain, letterbox, light on faces

        private Volume volume;
        private DepthOfField dof;
        private Light faceLight;
        private bool cutNow;

        private void BuildLook()
        {
            var go = new GameObject("ColdOpen_Look");
            go.transform.SetParent(transform, false);
            volume = go.AddComponent<Volume>();
            volume.isGlobal = true; volume.priority = 200f; volume.weight = 1f;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            dof = profile.Add<DepthOfField>(true);
            dof.mode.Override(DepthOfFieldMode.Bokeh);
            dof.focalLength.Override(55f);
            dof.aperture.Override(2.2f);
            dof.focusDistance.Override(2f);
            var vig = profile.Add<Vignette>(true); vig.intensity.Override(0.42f); vig.smoothness.Override(0.5f);
            var grain = profile.Add<FilmGrain>(true); grain.intensity.Override(0.35f); grain.type.Override(FilmGrainLookup.Medium1);
            var color = profile.Add<ColorAdjustments>(true); color.saturation.Override(-18f); color.contrast.Override(14f);
            volume.profile = profile;
            foreach (var c in Camera.allCameras) { var d = c.GetComponent<UniversalAdditionalCameraData>(); if (d != null) d.renderPostProcessing = true; }
            // Moonlight on their faces, so the night is dark but the actors can be seen.
            faceLight = new GameObject("Face_Light").AddComponent<Light>();
            faceLight.transform.SetParent(transform, false);
            faceLight.type = LightType.Point; faceLight.range = 5f; faceLight.intensity = 1.6f; faceLight.color = new Color(0.62f, 0.72f, 1f);
            faceLight.shadows = LightShadows.None;
            // Cinema bars.
            Bar(0f); Bar(1f);
        }

        private void Bar(float y)
        {
            var b = new GameObject("Bar", typeof(RectTransform), typeof(Image));
            b.transform.SetParent(black.transform.parent, false);
            var r = (RectTransform)b.transform;
            r.anchorMin = new Vector2(0f, y); r.anchorMax = new Vector2(1f, y); r.pivot = new Vector2(0.5f, y);
            r.sizeDelta = new Vector2(0f, 90f);
            b.GetComponent<Image>().color = Color.black;
            b.transform.SetSiblingIndex(0);
        }

        private void Focus(float distance)
        {
            if (dof != null) dof.focusDistance.value = Mathf.Lerp(dof.focusDistance.value, Mathf.Max(0.3f, distance), Time.deltaTime * 8f);
            if (faceLight != null && lwano != null)
            {
                Vector3 mid = Head(lwano);
                faceLight.transform.position = Vector3.Lerp(mid, shot.position, 0.6f) + Vector3.up * 0.6f;
            }
        }

        private IEnumerator Finish()
        {
            SkyOverride.Pop();
            RestoreFoliage();
            foreach (Actor a in actors) if (a.go != null) Destroy(a.go);
            if (shot != null) Destroy(shot.gameObject);
            if (cam != null) cam.ClearStoryOverride(0f);
            TownAlarm.CalmDown();
            HideHud(false);
            if (TimeOfDay.Instance != null) TimeOfDay.Instance.SetRunning(true);
            if (input != null) input.SetGameplayInputEnabled(true);
            yield return null;
            StartCoroutine(FadeTo(0f, 1.2f));
            yield return new WaitForSecondsRealtime(1.3f);
            Destroy(black.transform.parent.gameObject);
            Done = true;
        }

        // ------------------------------------------------------------------ cast

        private bool Cast()
        {
            GameObject player = GameObject.FindWithTag("Player");
            Animator playerBody = player != null ? player.GetComponentInChildren<Animator>() : null;
            var soldierBodies = new List<GameObject>();
            var k = FindFirstObjectByType<KatanyamaPatrols>(FindObjectsInactive.Include);
            if (k != null) foreach (NpcCombat s in k.GetComponentsInChildren<NpcCombat>(true)) { soldierBodies.Add(s.gameObject); if (soldierBodies.Count == 3) break; }
            if (playerBody == null) return false;

            // Lwano crouched in the grove, looking out at the path. The soldiers come along it from the side.
            lwano = MakeActor(playerBody.gameObject, Snap(hideAt), null);
            lwano.go.transform.rotation = Quaternion.LookRotation(-Dir());
            lwano.crouch = true;
            Vector3 start = hideAt - Dir() * 5.5f - Right() * 26f;
            for (int i = 0; i < soldierBodies.Count; i++)
            {
                Actor s = MakeActor(soldierBodies[i].GetComponentInChildren<Animator>().gameObject, start - Right() * (i * 2.5f) + Dir() * ((i - 1) * 1.2f), soldierBodies[i].GetComponent<NpcArms>());
                var torch = new GameObject("Torch").AddComponent<Light>();
                torch.type = LightType.Spot; torch.range = 28f; torch.spotAngle = 38f; torch.intensity = 6f; torch.color = new Color(1f, 0.95f, 0.85f);
                torch.shadows = LightShadows.None;
                torch.transform.SetParent(s.go.transform, false);
                torch.transform.localPosition = new Vector3(0.25f, 1.45f, 0.4f);
                s.torch = torch;
                KatanyamaPatrols.SoldierLook(s.go);
                soldiers.Add(s);
            }
            return true;
        }

        private static NpcAgent FindAll(string name)
        {
            foreach (NpcAgent a in FindObjectsByType<NpcAgent>(FindObjectsInactive.Include, FindObjectsSortMode.None)) if (a.name == name) return a;
            return null;
        }

        /// <summary>A copy of a body (only the model and its animator), walking on the NavMesh.</summary>
        private Actor MakeActor(GameObject body, Vector3 at, NpcArms armsFrom)
        {
            var root = new GameObject("Actor_" + body.name);
            root.transform.SetPositionAndRotation(at, Quaternion.LookRotation(Dir()));
            GameObject copy = Instantiate(body, root.transform);
            copy.transform.localPosition = Vector3.zero; copy.transform.localRotation = Quaternion.identity;
            copy.SetActive(true);
            foreach (MonoBehaviour mb in copy.GetComponentsInChildren<MonoBehaviour>(true)) Destroy(mb);
            foreach (Collider c in copy.GetComponentsInChildren<Collider>(true)) Destroy(c);
            var lod = copy.GetComponent<LODGroup>(); if (lod != null) lod.enabled = false;
            var anim = copy.GetComponent<Animator>();
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var agent = root.AddComponent<NavMeshAgent>();
            agent.radius = 0.4f; agent.height = 1.8f; agent.acceleration = 14f; agent.angularSpeed = 720f; agent.updateRotation = false;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance; agent.avoidancePriority = 30 + actors.Count;
            if (NavMesh.SamplePosition(at, out NavMeshHit h, 4f, NavMesh.AllAreas)) agent.Warp(h.position);
            var a = new Actor { go = root, agent = agent, anim = anim, head = anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null };
            if (armsFrom != null && armsFrom.Weapon != null)
            {
                var arms = root.AddComponent<NpcArms>();
                arms.Arm(armsFrom.Weapon);
                StartCoroutine(DrawLater(arms));
            }
            actors.Add(a);
            return a;
        }

        private IEnumerator DrawLater(NpcArms arms) { yield return null; arms.Draw(true); }

        // ------------------------------------------------------------------ helpers

        private Vector3 Dir() { Vector3 d = hideAt - runFrom; d.y = 0f; return d.normalized; }
        private Vector3 Right() => Vector3.Cross(Vector3.up, Dir());
        private Vector3 Soldier(int i) => soldiers.Count > i ? soldiers[i].go.transform.position : hideAt;
        private static Vector3 Snap(Vector3 p) => NavMesh.SamplePosition(p, out NavMeshHit h, 6f, NavMesh.AllAreas) ? h.position : p;

        private static void Go(Actor a, Vector3 to, float speed)
        {
            if (a == null || !a.agent.isOnNavMesh) return;
            a.agent.speed = speed;
            a.agent.SetDestination(Snap(to));
        }

        private static void Stop(Actor a) { if (a != null && a.agent.isOnNavMesh) { a.agent.ResetPath(); a.agent.velocity = Vector3.zero; } }

        private void Frame(Vector3 from, Vector3 lookAt, float follow)
        {
            if (shot == null) return;
            // A new shot starts with a cut; within a shot the camera follows smoothly.
            bool snap = cutNow || follow <= 0f || shot.position == Vector3.zero;
            cutNow = false;
            shot.position = snap ? from : Vector3.Lerp(shot.position, from, Time.deltaTime * follow);
            Quaternion want = Quaternion.LookRotation(lookAt - shot.position);
            shot.rotation = snap ? want : Quaternion.Slerp(shot.rotation, want, Time.deltaTime * follow * 1.3f);
        }

        private void FireInAir(int i)
        {
            if (soldiers.Count <= i) return;
            var arms = soldiers[i].go.GetComponent<NpcArms>();
            if (arms == null) return;
            Vector3 p = soldiers[i].go.transform.position;
            arms.AimAt(p + Vector3.up * 30f + Dir() * 10f, true);
            arms.Fire(p + Vector3.up * 40f + Dir() * 10f, 1f);
        }

        private void SweepTorches()
        {
            for (int i = 0; i < soldiers.Count; i++)
            {
                Light l = soldiers[i].torch;
                if (l == null) continue;
                float a = Mathf.Sin(Time.time * (0.9f + i * 0.3f) + i) * 50f;
                Vector3 toward = (lwano.go.transform.position - l.transform.position); toward.y = -1.5f;
                l.transform.rotation = Quaternion.Euler(0f, a, 0f) * Quaternion.LookRotation(toward.normalized);
            }
        }

        private void Say(int i)
        {
            if (lines == null || i >= lines.lines.Length || DialogueRunner.Instance == null) return;
            DialogueLine l = lines.lines[i];
            string text = Loc.Language == "fr" && !string.IsNullOrEmpty(l.fr) ? l.fr : l.en;
            AudioClip clip = Resources.Load<AudioClip>($"Voices/{(Loc.Language == "fr" ? "fr" : "en")}/act1_coldopen_{i}");
            DialogueRunner.Instance.Bark(l.speaker, text, clip != null ? clip.length + 0.5f : 2.6f);
            if (clip != null) voice.PlayOneShot(clip, 1f);
        }

        private IEnumerator Wait(float s) { for (float t = 0f; t < s && !skip; t += Time.deltaTime) yield return null; }

        private IEnumerator FadeTo(float to, float seconds)
        {
            float from = black.alpha;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime) { black.alpha = Mathf.Lerp(from, to, t / seconds); yield return null; }
            black.alpha = to;
        }

        private void BuildOverlay()
        {
            var go = new GameObject("ColdOpen_UI", typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(transform, false);
            go.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            go.GetComponent<Canvas>().sortingOrder = 180;
            var cs = go.GetComponent<CanvasScaler>(); cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; cs.referenceResolution = new Vector2(1920f, 1080f); cs.matchWidthOrHeight = 1f;
            var b = new GameObject("Black", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            b.transform.SetParent(go.transform, false);
            var rt = (RectTransform)b.transform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            b.GetComponent<Image>().color = Color.black;
            black = b.GetComponent<CanvasGroup>();
            var t = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI));
            t.transform.SetParent(go.transform, false);
            var tr = (RectTransform)t.transform; tr.anchorMin = new Vector2(0f, 0.4f); tr.anchorMax = new Vector2(1f, 0.6f); tr.offsetMin = tr.offsetMax = Vector2.zero;
            title = t.GetComponent<TextMeshProUGUI>();
            title.alignment = TextAlignmentOptions.Center; title.fontSize = 46f; title.characterSpacing = 8f; title.text = "";
            voice = KivuVita.Audio.QuietSource.Add(go); voice.playOnAwake = false; voice.spatialBlend = 0f;
        }
    }
}

using System.Collections;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;
using KivuVita.Cameras;
using KivuVita.Combat;
using KivuVita.Localization;
using KivuVita.Player;
using KivuVita.Saving;
using KivuVita.Vehicles;
using KivuVita.World;

namespace KivuVita.Story
{
    /// <summary>
    /// The end of Act I. Out of Sake on foot, Lwano finds an abandoned car on the road to Goma and drives through
    /// the night (about 1 km of road, built by KivuVita > 11 far from the town). At the end of the road: black,
    /// "Goma, the next morning", he wakes up in a small rented room. End of Act I.
    /// </summary>
    public class ActOneRoad : MonoBehaviour
    {
        public static readonly Vector3 RoadOrigin = new Vector3(-3000f, 0f, 0f);
        public static readonly Vector3 RoomOrigin = new Vector3(-3000f, 0f, -700f);
        public const float RoadLength = 1100f;
        /// <summary>How far before the end of the road his eyes start closing.</summary>
        public const float EndFade = 160f;

        private CanvasGroup black, titleGroup;
        private TMP_Text title, sub;
        private bool busy;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<ActOneNight>() == null || FindFirstObjectByType<ActOneRoad>() != null) return;
            new GameObject("Act1_Road").AddComponent<ActOneRoad>();
        }

        private void Awake() { StoryCommands.Fired += OnEvent; BuildUi(); }
        private void OnDestroy() { StoryCommands.Fired -= OnEvent; }

        private IEnumerator Start()
        {
            yield return null; yield return null;
            // Loaded on the road: back at its start, the car waiting.
            if (StoryFlags.Has("act1_road") && !StoryFlags.Has("act1_done")) StartCoroutine(Road(true));
            else if (StoryFlags.Has("act1_done") && StoryFlags.Has("act1_goma")) { Show("Road_To_Goma", false); Show("Goma_Room", true); }
        }

        private void OnEvent(string e)
        {
            if (e == "road_goma" && !busy) StartCoroutine(Road(false));
        }

        // ------------------------------------------------------------------ the road

        private IEnumerator Road(bool fromSave)
        {
            busy = true;
            GameObject road = Show("Road_To_Goma", true);
            if (road == null) { busy = false; StoryCommands.Run("event:act1_end"); yield break; }   // KivuVita > 11 not run yet
            GameObject player = GameObject.FindWithTag("Player");
            var input = FindFirstObjectByType<PlayerInputReader>();
            if (input != null) input.SetGameplayInputEnabled(false);
            if (!fromSave) yield return Fade(black, 1f, 1.2f); else black.alpha = 1f;

            // Sake is behind him: the soldiers stay there.
            KatanyamaPatrols.Hunt = false;
            foreach (var c in FindObjectsByType<NpcCombat>(FindObjectsSortMode.None)) if (c.Faction == Faction.Katanyama) c.gameObject.SetActive(false);
            PlayerDamageable.DamageTaken = 1f;
            if (TimeOfDay.Instance != null) { TimeOfDay.Instance.SetHold(-1f); TimeOfDay.Instance.SetTime(3.2f); TimeOfDay.Instance.SetRunning(false); }
            if (WeatherController.Instance != null) WeatherController.Instance.SetWeather(WeatherType.Drizzle, 0f);
            TimeOfDay.MoonBoost = 1.9f;    // no lamps out here: a strong moon so the road and the forest read

            Transform start = road.transform.Find("Road_Start");
            Vector3 at = start != null ? start.position : road.transform.position;
            Teleport(player, at, road.transform.forward);
            var cam = FindFirstObjectByType<CameraModeController>();
            if (cam != null) cam.ClearStoryOverride(0f);
            CarController car = road.GetComponentsInChildren<CarController>(true).FirstOrDefault();
            if (car != null) Headlights(car.transform);
            StartRefugees(road.transform, player.transform);

            StoryFlags.Set("act1_road");
            if (!fromSave && SaveManager.Instance != null) SaveManager.Instance.Save(false);

            title.text = Loc.Get("road.title"); sub.text = Loc.Get("road.time");
            yield return Fade(black, 0f, 1.5f);
            yield return Fade(titleGroup, 1f, 0.8f);
            yield return new WaitForSeconds(2.4f);
            yield return Fade(titleGroup, 0f, 0.8f);
            if (input != null) input.SetGameplayInputEnabled(true);
            StoryCommands.Run(car != null ? "objective:take_car@Car_Escape" : "objective:drive_goma@Road_End");

            // Drive (or walk) to the end of the road.
            bool driving = false;
            while (true)
            {
                if (!driving && car != null && car.Occupied) { driving = true; StoryCommands.Run("objective:drive_goma@Road_End"); }
                Vector3 local = road.transform.InverseTransformPoint(player.transform.position);
                if (local.z > RoadLength - EndFade) break;
                yield return null;
            }
            yield return Goma(road, car, player, input);
        }

        // ------------------------------------------------------------------ Goma, the next morning

        private IEnumerator Goma(GameObject road, CarController car, GameObject player, PlayerInputReader input)
        {
            if (ObjectiveManager.Instance != null) ObjectiveManager.Instance.Complete();
            // Exhausted: his eyes close at the wheel. Blur, two heavy blinks, then they stay shut.
            yield return CloseEyes();
            if (car != null && car.Occupied) car.ForceExit();
            if (input != null) input.SetGameplayInputEnabled(false);
            StopRefugees();
            // The title of the game.
            title.text = "NSG <color=#D11218>1</color>"; sub.text = "KIVU";
            sub.color = Color.white; title.fontSize = 120f; sub.fontSize = 54f; sub.characterSpacing = 30f;
            yield return Fade(titleGroup, 1f, 1.5f);
            yield return new WaitForSeconds(3.5f);
            yield return Fade(titleGroup, 0f, 1.2f);
            yield return new WaitForSeconds(0.8f);
            title.fontSize = 64f; sub.fontSize = 32f; sub.characterSpacing = 6f; sub.color = new Color(0.82f, 0.07f, 0.09f);
            title.text = Loc.Get("goma.title"); sub.text = Loc.Get("goma.morning");
            yield return Fade(titleGroup, 1f, 1f);
            yield return new WaitForSeconds(2.8f);

            road.SetActive(false);
            StopRefugees();
            TimeOfDay.MoonBoost = 1f;
            GameObject room = Show("Goma_Room", true);
            if (TimeOfDay.Instance != null) { TimeOfDay.Instance.SetHold(-1f); TimeOfDay.Instance.SetTime(7.3f); TimeOfDay.Instance.SetRunning(true); }
            if (WeatherController.Instance != null) WeatherController.Instance.SetWeather(WeatherType.Clear, 0f);
            StoryFlags.Set("act1_goma");

            Transform bed = room != null ? room.transform.Find("Bed_Goma") : null;
            var cam = FindFirstObjectByType<CameraModeController>();
            var cc = player.GetComponent<CharacterController>(); var motor = player.GetComponent<PlayerMotor>();
            var bridge = player.GetComponentInChildren<PlayerAnimatorBridge>();
            var anim = player.GetComponentInChildren<Animator>();
            Transform shot = new GameObject("Goma_Shot").transform;
            if (bed != null)
            {
                if (cc != null) cc.enabled = false; if (motor != null) motor.enabled = false; if (bridge != null) bridge.enabled = false;
                Bounds bb = bed.GetComponent<Collider>().bounds;
                Vector3 top = new Vector3(bb.center.x, bb.max.y - 0.02f, bb.center.z);
                player.transform.SetPositionAndRotation(top, Quaternion.LookRotation(Vector3.ProjectOnPlane(bed.forward, Vector3.up)));
                if (anim != null) anim.CrossFadeInFixedTime("Sleeping Idle", 0f);
                // 1. From the far corner: the small room, morning light through the window, Lwano asleep.
                shot.position = room.transform.TransformPoint(new Vector3(1.6f, 1.9f, -2.1f));
                shot.rotation = Quaternion.LookRotation(top + Vector3.up * 0.2f - shot.position);
                if (cam != null) cam.SetStoryOverride(shot, 0f);
                yield return Fade(titleGroup, 0f, 0.8f);
                yield return Fade(black, 0f, 2f);
                yield return new WaitForSeconds(3.5f);
                // 2. He wakes and sits on the edge of the bed. Closer.
                Vector3 edge = new Vector3(bb.center.x, bb.min.y, bb.center.z) + Vector3.ProjectOnPlane(bed.right, Vector3.up).normalized * 0.62f;
                yield return Fade(black, 1f, 0.5f);
                player.transform.SetPositionAndRotation(edge, Quaternion.LookRotation(Vector3.ProjectOnPlane(bed.right, Vector3.up)));
                if (anim != null) anim.CrossFadeInFixedTime("Sitting Idle", 0f);
                Vector3 face = edge + Vector3.up * 1.15f;
                shot.position = face + Vector3.ProjectOnPlane(bed.right, Vector3.up).normalized * 1.5f + Vector3.ProjectOnPlane(bed.forward, Vector3.up).normalized * 0.5f + Vector3.up * 0.1f;
                shot.rotation = Quaternion.LookRotation(face - shot.position);
                yield return Fade(black, 0f, 0.5f);
                yield return new WaitForSeconds(4f);
                // 3. Up.
                yield return Fade(black, 1f, 0.6f);
                Vector3 stand = edge + Vector3.ProjectOnPlane(bed.right, Vector3.up).normalized * 0.6f;
                if (NavMesh.SamplePosition(stand, out NavMeshHit h, 1f, NavMesh.AllAreas)) stand = h.position;
                player.transform.position = stand;
                if (anim != null) anim.CrossFadeInFixedTime("Idle", 0.1f);
                if (bridge != null) bridge.enabled = true; if (motor != null) motor.enabled = true; if (cc != null) cc.enabled = true;
            }
            else
            {
                if (room != null) Teleport(player, room.transform.position, Vector3.forward);
                yield return Fade(titleGroup, 0f, 0.8f);
            }
            if (cam != null) cam.ClearStoryOverride(0f);
            Destroy(shot.gameObject);

            // End of Act I.
            StoryFlags.Set("act1_done");
            if (SaveManager.Instance != null) SaveManager.Instance.Save(false);
            yield return Fade(black, 0f, 1f);
            title.text = Loc.Get("act1.end"); sub.text = "";
            yield return Fade(titleGroup, 1f, 1f);
            yield return new WaitForSeconds(3.5f);
            yield return Fade(titleGroup, 0f, 1f);
            if (input != null) input.SetGameplayInputEnabled(true);
            busy = false;
        }

        // ------------------------------------------------------------------ people fleeing to Goma

        private class Walker { public Transform t; public Animator anim; public float speed, x; }
        private readonly System.Collections.Generic.List<Walker> walkers = new System.Collections.Generic.List<Walker>();
        private Transform walkRoad, walkPlayer;
        private Coroutine walking;

        /// <summary>
        /// Townspeople on foot, walking and running towards Goma, some in groups. Copies of the town's people
        /// (body and animation only). The ones he passes come back further up the road, so it never empties.
        /// </summary>
        private void StartRefugees(Transform road, Transform player)
        {
            StopRefugees();
            walkRoad = road; walkPlayer = player;
            var bodies = FindObjectsByType<KivuVita.NPC.NpcAgent>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(a => !new[] { "Maman", "Papa", "Omari", "Jeanbeck" }.Contains(a.name))
                .Where(a => a.GetComponent<NpcCombat>() == null || a.GetComponent<NpcCombat>().Faction == Faction.Civilian)
                .Select(a => a.GetComponentInChildren<Animator>(true)).Where(a => a != null && a.isHuman).Take(12).ToList();
            if (bodies.Count == 0) return;
            var root = new GameObject("Refugees").transform; root.SetParent(road, false);
            for (int i = 0; i < 26; i++)
            {
                Animator src = bodies[i % bodies.Count];
                GameObject copy = Instantiate(src.gameObject, root);
                copy.SetActive(true);
                foreach (MonoBehaviour mb in copy.GetComponentsInChildren<MonoBehaviour>(true)) Destroy(mb);
                foreach (Collider c in copy.GetComponentsInChildren<Collider>(true)) Destroy(c);
                var lod = copy.GetComponent<LODGroup>(); if (lod != null) lod.enabled = false;
                var anim = copy.GetComponent<Animator>(); anim.applyRootMotion = false; anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                bool runs = Random.value < 0.45f;
                // On the verge, not in the lanes: left or right of the asphalt.
                var w = new Walker { t = copy.transform, anim = anim, speed = runs ? Random.Range(3.2f, 4.2f) : Random.Range(1.3f, 1.9f), x = (Random.value < 0.5f ? -1f : 1f) * Random.Range(4.9f, 6.3f) };
                Place(w, Random.Range(25f, 520f));
                walkers.Add(w);
            }
            walking = StartCoroutine(Walk());
        }

        /// <summary>Puts a walker up the road. Never in the last stretch (that is where the scene fades out).</summary>
        private void Place(Walker w, float aheadOfPlayer)
        {
            float pz = walkRoad.InverseTransformPoint(walkPlayer.position).z;
            float z = pz + aheadOfPlayer, last = RoadLength - EndFade - 20f;
            if (z > last) z = pz + Random.Range(35f, 90f);
            bool show = z < last;
            if (w.t.gameObject.activeSelf != show) w.t.gameObject.SetActive(show);
            if (!show) return;
            w.t.position = walkRoad.TransformPoint(new Vector3(w.x + Random.Range(-0.4f, 0.4f), 0.02f, z));
            w.t.rotation = walkRoad.rotation;
        }

        private IEnumerator Walk()
        {
            while (true)
            {
                float pz = walkRoad.InverseTransformPoint(walkPlayer.position).z;
                CarController car = CarController.Driving;
                float carSpeed = car != null ? Vector3.Dot(car.GetComponent<Rigidbody>().linearVelocity, car.transform.forward) : 0f;
                for (int i = walkers.Count - 1; i >= 0; i--)
                {
                    Walker w = walkers[i];
                    if (w.t == null || !w.t.gameObject.activeSelf) continue;
                    // Hit by the car: they fall dead, and stay on the road.
                    if (car != null && Mathf.Abs(carSpeed) > 3.5f)
                    {
                        Vector3 rel = car.transform.InverseTransformPoint(w.t.position);
                        if (Mathf.Abs(rel.x) < 1.3f && rel.z * Mathf.Sign(carSpeed) > 0f && Mathf.Abs(rel.z) < 3.2f)
                        {
                            KivuVita.NPC.RuntimeRagdoll.Activate(w.anim, w.t.position + Vector3.up, (car.transform.forward * Mathf.Sign(carSpeed) * Mathf.Abs(carSpeed) * 1.5f + Vector3.up * 4f));
                            car.Hit(carSpeed);
                            walkers.RemoveAt(i);
                            continue;
                        }
                    }
                    w.t.position += walkRoad.forward * w.speed * Time.deltaTime;
                    if (w.anim != null) w.anim.SetFloat("Speed", w.speed);
                    float z = walkRoad.InverseTransformPoint(w.t.position).z;
                    if (z < pz - 45f || z > RoadLength - EndFade - 20f) Place(w, Random.Range(120f, 320f));   // passed: back up the road
                }
                yield return null;
            }
        }

        private void StopRefugees()
        {
            if (walking != null) StopCoroutine(walking);
            walking = null;
            foreach (Walker w in walkers) if (w.t != null) Destroy(w.t.gameObject);
            walkers.Clear();
        }

        // ------------------------------------------------------------------ closing eyes

        /// <summary>Eyelids (black from the top and bottom) close slowly, open a little, close again, while the image blurs.</summary>
        private IEnumerator CloseEyes()
        {
            var lids = new GameObject("Eyelids", typeof(RectTransform)).transform;
            lids.SetParent(black.transform.parent, false);
            lids.SetSiblingIndex(black.transform.GetSiblingIndex());
            RectTransform Lid(float y)
            {
                var g = new GameObject("Lid", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                g.transform.SetParent(lids, false);
                var r = (RectTransform)g.transform; r.anchorMin = new Vector2(0f, y); r.anchorMax = new Vector2(1f, y); r.pivot = new Vector2(0.5f, y);
                r.sizeDelta = new Vector2(0f, 0f); g.GetComponent<UnityEngine.UI.Image>().color = Color.black;
                return r;
            }
            RectTransform top = Lid(1f), bottom = Lid(0f);
            var look = new GameObject("Tired_Look").AddComponent<UnityEngine.Rendering.Volume>();
            look.isGlobal = true; look.priority = 300f;
            var profile = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
            var dof = profile.Add<UnityEngine.Rendering.Universal.DepthOfField>(true);
            dof.mode.Override(UnityEngine.Rendering.Universal.DepthOfFieldMode.Gaussian);
            dof.gaussianStart.Override(1f); dof.gaussianEnd.Override(6f); dof.gaussianMaxRadius.Override(1.5f);
            var vig = profile.Add<UnityEngine.Rendering.Universal.Vignette>(true); vig.intensity.Override(0.3f);
            look.profile = profile; look.weight = 0f;
            float H = 560f;   // half the screen height (canvas scaled to 1080)
            IEnumerator Lids(float to, float seconds)
            {
                float from = top.sizeDelta.y;
                for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
                {
                    float h = Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / seconds));
                    top.sizeDelta = bottom.sizeDelta = new Vector2(0f, h);
                    yield return null;
                }
                top.sizeDelta = bottom.sizeDelta = new Vector2(0f, to);
            }
            for (float t = 0f; t < 2f; t += Time.unscaledDeltaTime) { look.weight = t / 2f; vig.intensity.value = Mathf.Lerp(0.3f, 0.55f, t / 2f); yield return null; }
            yield return Lids(H * 0.75f, 1.4f);
            yield return Lids(H * 0.25f, 0.6f);
            yield return new WaitForSeconds(0.8f);
            yield return Lids(H * 0.9f, 1.2f);
            yield return Lids(H * 0.55f, 0.7f);
            yield return Lids(H * 1.05f, 1.6f);
            black.alpha = 1f;
            Destroy(lids.gameObject); Destroy(look.gameObject);
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>Finds a root object by name (even switched off) and switches it on or off.</summary>
        private static GameObject Show(string name, bool on)
        {
            GameObject g = FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(t => t.parent == null && t.name == name).Select(t => t.gameObject).FirstOrDefault();
            if (g != null) g.SetActive(on);
            return g;
        }

        private static void Teleport(GameObject player, Vector3 at, Vector3 facing)
        {
            if (Physics.Raycast(at + Vector3.up * 5f, Vector3.down, out RaycastHit hit, 20f, ~0, QueryTriggerInteraction.Ignore)) at = hit.point;
            var cc = player.GetComponent<CharacterController>(); if (cc != null) cc.enabled = false;
            facing.y = 0f;
            player.transform.SetPositionAndRotation(at + Vector3.up * 0.05f, Quaternion.LookRotation(facing.sqrMagnitude > 0.01f ? facing : Vector3.forward));
            if (cc != null) cc.enabled = true;
        }

        private static void Headlights(Transform car)
        {
            if (car.Find("Headlight_L") != null) return;
            var col = car.GetComponent<BoxCollider>();
            float front = col != null ? col.center.z + col.size.z * 0.5f : 2f, half = col != null ? col.size.x * 0.35f : 0.6f;
            foreach (float s in new[] { -1f, 1f })
            {
                var l = new GameObject(s < 0 ? "Headlight_L" : "Headlight_R").AddComponent<Light>();
                l.transform.SetParent(car, false);
                l.transform.localPosition = new Vector3(s * half, 0.75f, front);
                l.transform.localRotation = Quaternion.Euler(6f, 0f, 0f);
                l.type = LightType.Spot; l.range = 70f; l.spotAngle = 60f; l.intensity = 22f; l.color = new Color(1f, 0.97f, 0.9f);
                l.shadows = s < 0 ? LightShadows.Soft : LightShadows.None;
            }
        }

        private static IEnumerator Fade(CanvasGroup g, float to, float s)
        {
            float from = g.alpha;
            for (float t = 0f; t < s; t += Time.unscaledDeltaTime) { g.alpha = Mathf.Lerp(from, to, t / s); yield return null; }
            g.alpha = to;
        }

        private void BuildUi()
        {
            var go = new GameObject("Road_UI");
            go.transform.SetParent(transform, false);
            var canvas = go.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 85;
            var sc = go.AddComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = 1f;
            var b = new GameObject("Black", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            b.transform.SetParent(go.transform, false);
            var br = (RectTransform)b.transform; br.anchorMin = Vector2.zero; br.anchorMax = Vector2.one; br.offsetMin = br.offsetMax = Vector2.zero;
            b.GetComponent<Image>().color = Color.black; b.GetComponent<Image>().raycastTarget = false;
            black = b.GetComponent<CanvasGroup>(); black.alpha = 0f; black.blocksRaycasts = false;
            var tg = new GameObject("Title", typeof(RectTransform), typeof(CanvasGroup));
            tg.transform.SetParent(go.transform, false);
            var trt = (RectTransform)tg.transform; trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one; trt.offsetMin = trt.offsetMax = Vector2.zero;
            titleGroup = tg.GetComponent<CanvasGroup>(); titleGroup.alpha = 0f;
            title = Text(tg.transform, 64f, new Vector2(0f, 30f), FontStyles.Bold, Color.white);
            sub = Text(tg.transform, 32f, new Vector2(0f, -40f), FontStyles.Normal, new Color(0.82f, 0.07f, 0.09f));
        }

        private static TMP_Text Text(Transform parent, float size, Vector2 pos, FontStyles style, Color c)
        {
            var t = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            t.transform.SetParent(parent, false);
            var r = t.rectTransform; r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f); r.sizeDelta = new Vector2(1600f, 100f); r.anchoredPosition = pos;
            t.fontSize = size; t.fontStyle = style; t.alignment = TextAlignmentOptions.Center; t.color = c; t.characterSpacing = 6f;
            return t;
        }
    }
}

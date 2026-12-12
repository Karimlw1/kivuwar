using System.Collections;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using KivuVita.Cameras;
using KivuVita.Combat;
using KivuVita.Dialogue;
using KivuVita.Localization;
using KivuVita.NPC;
using KivuVita.Player;
using KivuVita.Saving;
using KivuVita.World;

namespace KivuVita.Story
{
    /// <summary>
    /// Act I, the night. Lwano goes to bed (L next to his bed) -> "4 hours later, 2 a.m." -> the radio, gunshots:
    /// the Katanyama are in the town -> reach the family house without being seen -> the house is empty, a letter
    /// (they left for Goma, Omari was taken) -> back to the present, the banana grove -> leave Sake alone.
    /// Driven by story events ("event:..." lines in act1_radio / act1_family_night / act1_exit).
    /// </summary>
    public class ActOneNight : MonoBehaviour
    {
        public static ActOneNight Instance { get; private set; }

        private CanvasGroup black, titleGroup;
        private TMP_Text title, sub;
        private AudioSource sfx, radioStatic;
        private bool busy, following, failing;
        private Coroutine raid;
        private CanvasGroup timerGroup;
        private TMP_Text timerText;
        private NpcAgent jeanbeck;
        private float followTick;

        private void Awake()
        {
            Instance = this;
            StoryCommands.Fired += OnEvent;
            BuildUi();
            sfx = KivuVita.Audio.QuietSource.Add(gameObject); sfx.playOnAwake = false; sfx.spatialBlend = 0f;
            radioStatic = KivuVita.Audio.QuietSource.Add(gameObject); radioStatic.playOnAwake = false; radioStatic.spatialBlend = 0f; radioStatic.loop = true; radioStatic.volume = 0f; radioStatic.clip = Static();
        }

        private void OnDestroy() { StoryCommands.Fired -= OnEvent; SaveManager.Restored -= OnRestored; if (Instance == this) Instance = null; }
        private void OnEnable() { SaveManager.Restored += OnRestored; }

        /// <summary>Back at the checkpoint (death or failed mission, no scene reload): the night starts over from there.</summary>
        private void OnRestored()
        {
            StopAllCoroutines();
            raid = null; busy = false; failing = false;
            black.alpha = 0f; titleGroup.alpha = 0f; timerGroup.alpha = 0f;
            PlayerDamageable.DamageTaken = 1f;
            NpcCombat.PlayerWanted = false;
            GameObject player = GameObject.FindWithTag("Player");
            foreach (var c in FindObjectsByType<NpcCombat>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (c.Faction != Faction.Katanyama) { c.Calm(); continue; }
                if (!StoryFlags.Has("act1_night") || StoryFlags.Has("act1_road")) { c.Calm(); continue; }
                // The soldiers who caught him go back out into the town, away from where he starts again.
                c.gameObject.SetActive(true);
                Vector3 spot = RandomTownPoint(player != null ? player.transform.position : Vector3.zero, 40f);
                var a = c.GetComponent<NpcAgent>(); if (a != null) Put(a, spot, spot + Random.insideUnitSphere);
                c.Calm();
            }
            StartCoroutine(Start());
        }

        private IEnumerator Start()
        {
            KatanyamaPatrols.Hunt = false;
            yield return null;
            // A loaded save in the middle of the night: put the night back the way it was.
            if (StoryFlags.Has("act1_night") && !StoryFlags.Has("act1_done") && KatanyamaPatrols.Instance != null) KatanyamaPatrols.Instance.Deploy(true);
            if (StoryFlags.Has("act1_night") && !StoryFlags.Has("act1_done")) FreezeNight(StoryFlags.Has("act1_letter") ? 2.8f : 2f);
            if (StoryFlags.Has("act1_night") && !StoryFlags.Has("act1_done") && WeatherController.Instance != null) WeatherController.Instance.SetWeather(WeatherType.Rain, 0f);
            if (StoryFlags.Has("act1_night") && !StoryFlags.Has("act1_done") && raid == null) raid = StartCoroutine(Raid());
            if (StoryFlags.Has("act1_night") && !StoryFlags.Has("act1_done")) HideFamily();
            if (StoryFlags.Has("act1_escape") && !StoryFlags.Has("act1_road") && !StoryFlags.Has("act1_done")) { KatanyamaPatrols.Hunt = true; RevealGomaRoad(); }
            // Back from a save (after a failed mission or a death): the mission starts again with its timer.
            if (StoryFlags.Has("act1_night") && !StoryFlags.Has("act1_letter") && !StoryFlags.Has("act1_done"))
            {
                yield return null;
                if (ObjectiveManager.Instance != null && !ObjectiveManager.Instance.IsCurrent("reach_family")) StoryCommands.Run("objective:reach_family@House_Family");
                yield return null;
                StartCoroutine(MissionTimer("reach_family", MissionSeconds));
            }
            else if (StoryFlags.Has("act1_letter") && !StoryFlags.Has("act1_road") && !StoryFlags.Has("act1_done") && ObjectiveManager.Instance != null && !ObjectiveManager.Instance.IsCurrent("leave_sake"))
                StoryCommands.Run("objective:leave_sake@Exit_Goma");
            var hp = GameObject.FindWithTag("Player")?.GetComponent<KivuVita.Survival.Health>();
            if (hp != null) { hp.Died -= OnPlayerDied; hp.Died += OnPlayerDied; }
        }

        // ------------------------------------------------------------------ bed

        public bool CanSleep => !busy && ObjectiveManager.Instance != null && ObjectiveManager.Instance.IsCurrent("sleep");
        /// <summary>Bedtime: from 21:00 (until early morning). Before that Lwano is not tired.</summary>
        public static bool Bedtime => TimeOfDay.Instance == null || TimeOfDay.Instance.Hour >= 21f || TimeOfDay.Instance.Hour < 5f;

        public void Sleep(Transform bed) { if (CanSleep) StartCoroutine(SleepScene(bed)); }

        private IEnumerator SleepScene(Transform bed)
        {
            busy = true;
            ObjectiveManager.Instance.Complete("sleep");
            GameObject player = GameObject.FindWithTag("Player");
            var input = FindFirstObjectByType<PlayerInputReader>();
            var cam = FindFirstObjectByType<CameraModeController>();
            if (input != null) input.SetGameplayInputEnabled(false);
            yield return Fade(1f, 0.8f);

            // Lie down on the bed.
            var cc = player.GetComponent<CharacterController>(); var motor = player.GetComponent<PlayerMotor>();
            var bridge = player.GetComponentInChildren<PlayerAnimatorBridge>();
            var anim = player.GetComponentInChildren<Animator>();
            if (cc != null) cc.enabled = false; if (motor != null) motor.enabled = false; if (bridge != null) bridge.enabled = false;
            var bedCol = bed.GetComponent<Collider>();
            Bounds bb = bedCol != null ? bedCol.bounds : new Bounds(bed.position, Vector3.one * 0.5f);
            Vector3 top = new Vector3(bb.center.x, bb.max.y - 0.02f, bb.center.z);
            float floorY = bb.min.y;
            player.transform.SetPositionAndRotation(top, Quaternion.LookRotation(Vector3.ProjectOnPlane(bed.forward, Vector3.up)));
            if (anim != null) anim.CrossFadeInFixedTime("Sleeping Idle", 0.1f);

            var shot = new GameObject("Night_Shot").transform;
            shot.position = top + Vector3.up * 1.9f + bed.right * 1.4f - bed.forward * 0.4f;
            shot.rotation = Quaternion.LookRotation(top + Vector3.up * 0.3f - shot.position);
            if (cam != null) cam.SetStoryOverride(shot, 0f);
            yield return Fade(0f, 1.2f);
            yield return new WaitForSeconds(3.5f);
            yield return Fade(1f, 1.2f);

            // 4 hours later, 2 a.m.
            if (TimeOfDay.Instance != null) TimeOfDay.Instance.SetTime(2f);
            if (WeatherController.Instance != null) WeatherController.Instance.SetWeather(WeatherType.Cloudy, 0f);
            title.text = Loc.Get("night.later"); sub.text = Loc.Get("night.time");
            yield return FadeGroup(titleGroup, 1f, 0.8f);
            yield return new WaitForSeconds(2.8f);
            yield return FadeGroup(titleGroup, 0f, 0.8f);

            // The radio wakes him: static, a voice, gunshots. The camera stays on the little radio on the table,
            // lit by its dial and an oil lamp, with Lwano in the bed behind it.
            Transform radio = GameObject.Find("Radio_Lwano")?.transform;
            var lamp = new GameObject("Night_Lamp").AddComponent<Light>();
            lamp.type = LightType.Point; lamp.range = 6f; lamp.intensity = 0.9f; lamp.color = new Color(1f, 0.72f, 0.42f); lamp.shadows = LightShadows.Soft;
            lamp.transform.position = Vector3.Lerp(radio != null ? radio.position : top, top, 0.5f) + Vector3.up * 1.4f;
            Light glow = null;
            if (radio != null)
            {
                glow = new GameObject("Radio_Glow").AddComponent<Light>();
                glow.type = LightType.Point; glow.range = 0.9f; glow.intensity = 0.35f; glow.color = new Color(0.95f, 0.85f, 0.55f);
                glow.transform.position = radio.position + Vector3.up * 0.12f;
                Vector3 away = Vector3.ProjectOnPlane(radio.position - top, Vector3.up).normalized;
                if (away.sqrMagnitude < 0.01f) away = -bed.forward;
                shot.position = radio.position + away * 1.35f + Vector3.up * 0.55f + Vector3.Cross(Vector3.up, away) * 0.35f;
                shot.rotation = Quaternion.LookRotation(Vector3.Lerp(radio.position + Vector3.up * 0.08f, top, 0.45f) - shot.position);
                if (cam != null) cam.SetStoryOverride(shot, 0f);
            }
            // Woken up: he sits on the edge of the bed, listening.
            Vector3 edge = new Vector3(bb.center.x, floorY, bb.center.z) + Vector3.ProjectOnPlane(bed.right, Vector3.up).normalized * 0.62f;
            player.transform.SetPositionAndRotation(edge, Quaternion.LookRotation(Vector3.ProjectOnPlane(bed.right, Vector3.up)));
            if (anim != null)
                foreach (string st in new[] { "Sitting Idle", "Sitting", "Sitting Talking" })
                    if (anim.HasState(0, Animator.StringToHash(st))) { anim.CrossFadeInFixedTime(st, 0.2f); break; }
            DialogueRunner.HoldCamera = true;
            radioStatic.Play();
            StartCoroutine(FadeAudio(radioStatic, 0.18f, 1.5f));
            yield return Fade(0f, 1.5f);
            bool done = false;
            DialogueRunner.Instance.Play("act1_radio", () => done = true);
            while (!done) yield return null;
            DialogueRunner.HoldCamera = false;
            StartCoroutine(FadeAudio(radioStatic, 0f, 1f));

            // Up, next to the bed.
            yield return Fade(1f, 0.6f);
            radioStatic.Stop();
            Destroy(lamp.gameObject); if (glow != null) Destroy(glow.gameObject);
            Vector3 p = new Vector3(bb.center.x, floorY + 0.02f, bb.center.z) + bed.right * 1.1f;
            if (NavMesh.SamplePosition(p, out NavMeshHit hit, 2f, NavMesh.AllAreas)) p = hit.position;
            player.transform.rotation = Quaternion.LookRotation(-Vector3.ProjectOnPlane(bed.right, Vector3.up));
            player.transform.position = p;
            if (anim != null) anim.CrossFadeInFixedTime("Idle", 0.1f);
            if (bridge != null) bridge.enabled = true; if (motor != null) motor.enabled = true; if (cc != null) cc.enabled = true;
            if (cam != null) cam.ClearStoryOverride(0f);
            Destroy(shot.gameObject);
            if (input != null) input.SetGameplayInputEnabled(true);
            StoryFlags.Set("act1_night");
            if (WeatherController.Instance != null) WeatherController.Instance.SetWeather(WeatherType.Rain, 6f);   // heavy rain and lightning outside
            FreezeNight(2f);    // the clock stays at night: no dawn in Sake, the next morning is in Goma
            HideFamily();
            StoryCommands.Run("event:katanyama;objective:reach_family@House_Family");
            if (SaveManager.Instance != null) SaveManager.Instance.Save(false);       // capture by the Katanyama comes back here
            yield return Fade(0f, 0.8f);
            busy = false;
            StartCoroutine(MissionTimer("reach_family", MissionSeconds));
        }

        // ------------------------------------------------------------------ the game starts here

        /// <summary>Black screen at once (behind the logo), so nothing shows before the letter.</summary>
        public void BlackNow() { black.alpha = 1f; }

        /// <summary>
        /// New game: a short letter about where we are, "SAKE, NORD-KIVU  02:00", then the night: the Katanyama
        /// are already in the town, rain, and Lwano has to reach his family's house before they do.
        /// </summary>
        public IEnumerator BeginNight()
        {
            busy = true;
            black.alpha = 1f;
            var input = FindFirstObjectByType<PlayerInputReader>();
            if (input != null) input.SetGameplayInputEnabled(false);
            StoryFlags.Set("act1_started");
            StoryFlags.Set("act1_night");
            FreezeNight(2f);
            if (WeatherController.Instance != null) WeatherController.Instance.SetWeather(WeatherType.Rain, 0f);
            HideFamily();
            yield return ShowLetter("intro.letter");
            title.text = Loc.Get("night.place"); title.color = Color.white; sub.text = Loc.Get("night.time");
            yield return FadeGroup(titleGroup, 1f, 0.9f);
            yield return new WaitForSecondsRealtime(2.6f);
            yield return FadeGroup(titleGroup, 0f, 0.9f);
            StoryCommands.Run("event:katanyama;objective:reach_family@House_Family");
            if (SaveManager.Instance != null) SaveManager.Instance.Save(false);        // the first checkpoint
            yield return Fade(0f, 1.2f);
            if (input != null) input.SetGameplayInputEnabled(true);
            busy = false;
            StartCoroutine(MissionTimer("reach_family", MissionSeconds));
        }

        /// <summary>Time to reach the family (real seconds).</summary>
        private const float MissionSeconds = 150f;

        // ------------------------------------------------------------------ story events

        private void OnEvent(string e)
        {
            switch (e)
            {
                case "gunshots": StartCoroutine(Gunshots()); break;
                case "family_gather": Gather(); break;
                case "family_arrive": if (!busy) StartCoroutine(FamilyScene()); break;
                case "omari_taken": StartCoroutine(TakeOmari()); break;
                case "jeanbeck_arrive": JeanbeckArrives(); break;
                case "parents_flee": StartCoroutine(ParentsFlee()); break;
                case "jeanbeck_follow": StoryFlags.Set("act1_escape"); RevealGomaRoad(); break;
                case "katanyama": if (raid == null) raid = StartCoroutine(Raid()); break;
                case "conscript_fast": KatanyamaPatrols.Hunt = true; break;
                case "act1_end": StartCoroutine(EndAct()); break;
            }
        }

        private IEnumerator Gunshots()
        {
            var clips = Resources.LoadAll<AudioClip>("StoryAudio");
            if (clips.Length == 0) yield break;
            int n = Random.Range(2, 4);
            for (int i = 0; i < n; i++)
            {
                sfx.PlayOneShot(clips[Random.Range(0, clips.Length)], Random.Range(0.6f, 1f));
                yield return new WaitForSeconds(Random.Range(0.4f, 1.6f));
            }
        }

        private static NpcAgent Npc(string name)
        {
            var go = Resources.FindObjectsOfTypeAll<NpcAgent>().FirstOrDefault(a => a.name == name && a.gameObject.scene.IsValid());
            if (go == null) return null;
            go.gameObject.SetActive(true);
            NpcPopulation.KeepActive.Add(go);
            NpcPopulation.KeepHidden.Remove(go);
            return go;
        }

        private static void Put(NpcAgent a, Vector3 at, Vector3 face)
        {
            if (a == null) return;
            if (NavMesh.SamplePosition(at, out NavMeshHit hit, 3f, NavMesh.AllAreas)) at = hit.position;
            var nav = a.GetComponent<NavMeshAgent>();
            if (nav != null && nav.isOnNavMesh) nav.Warp(at); else a.transform.position = at;
            a.Hold();
            a.transform.rotation = Quaternion.LookRotation(Flat(face - at));
        }

        /// <summary>Papa, Maman and Omari awake in the yard when Lwano gets there.</summary>
        private void Gather()
        {
            GameObject player = GameObject.FindWithTag("Player");
            Vector3 c = player != null ? player.transform.position : Vector3.zero;
            Vector3 fwd = player != null ? player.transform.forward : Vector3.forward, right = Vector3.Cross(Vector3.up, fwd);
            Put(Npc("Maman"), c + fwd * 1.8f - right * 0.8f, c);
            Put(Npc("Papa"), c + fwd * 1.9f + right * 0.9f, c);
            Put(Npc("Omari"), c + fwd * 3.2f + right * 2.2f, c);
        }

        private IEnumerator TakeOmari()
        {
            NpcAgent omari = Npc("Omari");
            if (omari == null) yield break;
            var soldiers = FindObjectsByType<NpcCombat>(FindObjectsSortMode.None).Where(s => s.Faction == Faction.Katanyama && s.isActiveAndEnabled)
                .OrderBy(s => Vector3.Distance(s.transform.position, omari.transform.position)).Take(2).ToList();
            Vector3 street = omari.transform.position + Flat(omari.transform.position - (CombatEvents.Player != null ? CombatEvents.Player.position : omari.transform.position)).normalized * 10f;
            var agents = soldiers.Select(s => s.GetComponent<NpcAgent>()).Where(a => a != null).ToList();
            for (int i = 0; i < agents.Count; i++) Put(agents[i], street + Vector3.right * (i * 1.5f), omari.transform.position);
            omari.ReactsToAlarm = false;
            for (float t = 0f; t < 4f; t += 0.25f)
            {
                foreach (var a in agents) a.MoveTo(omari.transform.position + (a.transform.position - omari.transform.position).normalized * 1.2f, a.RunSpeed);
                if (agents.Count == 0 || agents.All(a => Vector3.Distance(a.transform.position, omari.transform.position) < 2.2f)) break;
                yield return new WaitForSeconds(0.25f);
            }
            foreach (var s in soldiers) { var arms = s.GetComponent<NpcArms>(); if (arms != null) { arms.Draw(true); arms.AimAt(omari.transform.position + Vector3.up * 1.3f, true); } }
            yield return new WaitForSeconds(1.5f);
            // He is marched off into the dark.
            Vector3 away = omari.transform.position + (street - omari.transform.position).normalized * 45f;
            if (NavMesh.SamplePosition(away, out NavMeshHit hit, 15f, NavMesh.AllAreas)) away = hit.position;
            for (float t = 0f; t < 14f; t += 0.5f)
            {
                omari.MoveTo(away, omari.WalkSpeed * 1.2f);
                foreach (var a in agents) a.MoveTo(omari.transform.position - omari.transform.forward * 1.6f, a.WalkSpeed * 1.3f);
                yield return new WaitForSeconds(0.5f);
            }
            NpcPopulation.KeepActive.Remove(omari);
            NpcPopulation.KeepHidden.Add(omari);
            omari.gameObject.SetActive(false);
            StoryFlags.Set("omari_taken");
            foreach (var s in soldiers) if (s != null) { s.Calm(); var arms = s.GetComponent<NpcArms>(); if (arms != null) arms.Draw(false); }
        }

        private void JeanbeckArrives()
        {
            jeanbeck = Npc("Jeanbeck");
            Transform p = CombatEvents.Player;
            if (jeanbeck == null || p == null) return;
            Put(jeanbeck, p.position - p.forward * 2.5f + p.right * 1.2f, p.position);
            var fight = jeanbeck.GetComponent<NpcCombat>(); if (fight != null) fight.AllyMode = true;     // the Katanyama do not pick him off
        }

        private IEnumerator ParentsFlee()
        {
            var parents = new[] { Npc("Papa"), Npc("Maman") }.Where(a => a != null).ToArray();
            Transform p = CombatEvents.Player;
            Vector3 from = p != null ? p.position : Vector3.zero;
            foreach (var a in parents) a.FleeFrom(from + (a.transform.position - from).normalized * -5f);
            yield return new WaitForSeconds(18f);
            foreach (var a in parents) if (a != null) { NpcPopulation.KeepActive.Remove(a); NpcPopulation.KeepHidden.Add(a); a.gameObject.SetActive(false); }
        }

        private void StartFollow()
        {
            if (jeanbeck == null) jeanbeck = Npc("Jeanbeck");
            if (jeanbeck == null) return;
            var fight = jeanbeck.GetComponent<NpcCombat>(); if (fight != null) fight.AllyMode = true;
            jeanbeck.ReactsToAlarm = false;
            following = true;
        }

        private void Update()
        {
            if (!following || jeanbeck == null || !jeanbeck.isActiveAndEnabled || Time.time < followTick) return;
            followTick = Time.time + 0.4f;
            Transform p = CombatEvents.Player;
            if (p == null) return;
            float d = Vector3.Distance(jeanbeck.transform.position, p.position);
            if (d > 30f)   // lost him: he catches up out of sight
            {
                Vector3 behind = p.position - p.forward * 4f;
                if (NavMesh.SamplePosition(behind, out NavMeshHit hit, 4f, NavMesh.AllAreas)) { var nav = jeanbeck.GetComponent<NavMeshAgent>(); if (nav != null) nav.Warp(hit.position); }
            }
            else if (d > 2.8f) jeanbeck.MoveTo(p.position - p.forward * 1.8f + p.right * 1.1f, d > 7f ? jeanbeck.RunSpeed : jeanbeck.WalkSpeed * 1.4f);
            else jeanbeck.Hold();
        }

        private IEnumerator EndAct()
        {
            following = false;
            KatanyamaPatrols.Hunt = false;
            StoryFlags.Set("act1_done");
            yield return new WaitForSeconds(1.5f);
            yield return Fade(1f, 1.5f);
            title.text = Loc.Get("act1.end"); title.color = Color.white; sub.text = "";
            yield return FadeGroup(titleGroup, 1f, 1f);
            if (SaveManager.Instance != null) SaveManager.Instance.Save(false);
        }

        // ------------------------------------------------------------------ the family house at night

        private readonly System.Collections.Generic.List<NpcCombat> parked = new System.Collections.Generic.List<NpcCombat>();

        /// <summary>
        /// Lwano reaches the family house: it is empty. A letter: they all left for Goma, Omari was taken, they don't
        /// know what to do, find a way out of Sake, forgive us. He carries on from there: out of Sake, alone.
        /// </summary>
        private IEnumerator FamilyScene()
        {
            // Into the house: the family's own room, the letter on the table.
            busy = true;
            var input = FindFirstObjectByType<PlayerInputReader>();
            GameObject player = GameObject.FindWithTag("Player");
            PlayerDamageable.DamageTaken = 0f;            // nobody can hurt him in the house
            NpcCombat.PlayerWanted = false;
            if (input != null) input.SetGameplayInputEnabled(false);
            if (ObjectiveManager.Instance != null && ObjectiveManager.Instance.IsCurrent("reach_family")) ObjectiveManager.Instance.Complete("reach_family");
            yield return Fade(1f, 0.6f);
            outsideSpot = player.transform.position; outsideYaw = player.transform.eulerAngles.y;
            parked.Clear();
            foreach (var c in FindObjectsByType<NpcCombat>(FindObjectsSortMode.None))
                if (c.Faction == Faction.Katanyama) { c.Calm(); parked.Add(c); c.gameObject.SetActive(false); }
            HideFamily();
            GameObject room = Root("Family_Interior", true);
            Transform spot = room != null ? room.transform.Find("Enter_Spot") : null;
            if (spot != null)
            {
                var motor = player.GetComponent<PlayerMotor>();
                if (motor != null) motor.Teleport(spot.position, spot.eulerAngles.y);
                else player.transform.SetPositionAndRotation(spot.position, spot.rotation);
                StoryCommands.Run("objective:read_letter@Family_Letter");
                yield return Fade(0f, 0.8f);
                if (input != null) input.SetGameplayInputEnabled(true);
                busy = false;
                yield break;                                // he walks to the table: FamilyLetter calls ReadFamilyLetter
            }
            // No room built (KivuVita > 11 not run): read it straight away.
            yield return LetterThenLeave();
        }

        private Vector3 outsideSpot; private float outsideYaw;

        /// <summary>E on the letter in the family's room.</summary>
        public void ReadFamilyLetter() { if (!busy) StartCoroutine(LetterThenLeave()); }

        private IEnumerator LetterThenLeave()
        {
            busy = true;
            var input = FindFirstObjectByType<PlayerInputReader>();
            GameObject player = GameObject.FindWithTag("Player");
            if (input != null) input.SetGameplayInputEnabled(false);
            if (ObjectiveManager.Instance != null) ObjectiveManager.Instance.Complete();
            yield return ShowLetter();

            // Back out in the yard, in the rain.
            yield return Fade(1f, 0.5f);
            Root("Family_Interior", false);
            var motor = player.GetComponent<PlayerMotor>();
            if (outsideSpot != Vector3.zero)
            {
                if (motor != null) motor.Teleport(outsideSpot, outsideYaw);
                else player.transform.position = outsideSpot;
            }
            Vector3 at = player.transform.position;
            var cam = FindFirstObjectByType<CameraModeController>();
            if (cam != null) cam.ClearStoryOverride(0f);

            // The soldiers go back out into the town, away from him.
            foreach (var c in parked)
            {
                if (c == null) continue;
                c.gameObject.SetActive(true);
                Vector3 spot = RandomTownPoint(at, 40f);
                var a = c.GetComponent<NpcAgent>(); if (a != null) Put(a, spot, spot + Random.insideUnitSphere);
                c.Calm();
            }
            StoryFlags.Set("act1_letter");
            StoryFlags.Set("act1_escape");
            RevealGomaRoad();
            KatanyamaPatrols.Hunt = true;
            StoryCommands.Run("objective:leave_sake@Exit_Goma");
            if (SaveManager.Instance != null) SaveManager.Instance.Save(false);
            yield return Fade(0f, 1.2f);
            PlayerDamageable.DamageTaken = 1f;
            if (input != null) input.SetGameplayInputEnabled(true);
            busy = false;
        }

        private static GameObject Root(string name, bool on)
        {
            GameObject g = FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(t => t.parent == null && t.name == name).Select(t => t.gameObject).FirstOrDefault();
            if (g != null) g.SetActive(on);
            return g;
        }

        /// <summary>Papa, Maman, Omari (and Jeanbeck) are gone from Sake for the rest of the night.</summary>
        private static void HideFamily()
        {
            foreach (string n in new[] { "Papa", "Maman", "Omari", "Jeanbeck" })
            {
                NpcAgent a = Resources.FindObjectsOfTypeAll<NpcAgent>().FirstOrDefault(o => o.name == n && o.gameObject.scene.IsValid());
                if (a == null) continue;
                NpcPopulation.KeepActive.Remove(a);
                NpcPopulation.KeepHidden.Add(a);
                a.gameObject.SetActive(false);
            }
        }

        /// <summary>The family's letter, full screen on paper. E / Space / Enter / A to put it down.</summary>
        private IEnumerator ShowLetter(string key = "letter.body")
        {
            var root = new GameObject("Letter", typeof(RectTransform), typeof(CanvasGroup));
            root.transform.SetParent(black.transform.parent, false);
            var rr = (RectTransform)root.transform; rr.anchorMin = Vector2.zero; rr.anchorMax = Vector2.one; rr.offsetMin = rr.offsetMax = Vector2.zero;
            var group = root.GetComponent<CanvasGroup>(); group.alpha = 0f;

            var paper = new GameObject("Paper", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            paper.transform.SetParent(root.transform, false);
            paper.color = new Color(0.94f, 0.94f, 0.92f);
            var pr = paper.rectTransform; pr.anchorMin = pr.anchorMax = new Vector2(0.5f, 0.5f); pr.sizeDelta = new Vector2(820f, 900f);
            pr.localRotation = Quaternion.Euler(0f, 0f, -1.2f);      // dropped on the table, not quite straight
            var fold = new GameObject("Fold", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            fold.transform.SetParent(paper.transform, false); fold.color = new Color(0f, 0f, 0f, 0.06f);
            var fr = fold.rectTransform; fr.anchorMin = new Vector2(0f, 0.5f); fr.anchorMax = new Vector2(1f, 0.5f); fr.sizeDelta = new Vector2(0f, 3f);

            var body = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            body.transform.SetParent(paper.transform, false);
            var br = body.rectTransform; br.anchorMin = Vector2.zero; br.anchorMax = Vector2.one; br.offsetMin = new Vector2(70f, 70f); br.offsetMax = new Vector2(-70f, -70f);
            body.text = Loc.Get(key);
            body.fontSize = 31f; body.fontStyle = FontStyles.Italic; body.color = new Color(0.06f, 0.06f, 0.08f);
            body.alignment = TextAlignmentOptions.TopLeft; body.lineSpacing = 12f; body.characterSpacing = 0f;

            var hint = new GameObject("Hint", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            hint.transform.SetParent(root.transform, false);
            var hr = hint.rectTransform; hr.anchorMin = hr.anchorMax = new Vector2(0.5f, 0f); hr.sizeDelta = new Vector2(900f, 60f); hr.anchoredPosition = new Vector2(0f, 50f);
            hint.text = Loc.Get(key == "intro.letter" ? "hint.continue" : "hint.letter"); hint.fontSize = 24f; hint.alignment = TextAlignmentOptions.Center; hint.color = new Color(1f, 1f, 1f, 0.7f);

            float scale = Time.timeScale; Time.timeScale = 0f;      // the world waits while he reads
            yield return FadeGroup(group, 1f, 0.8f);
            float shown = 0f;
            while (true)
            {
                shown += Time.unscaledDeltaTime;
                var k = Keyboard.current; var g = Gamepad.current;
                bool next = (k != null && (k.eKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame)) || (g != null && g.buttonSouth.wasPressedThisFrame);
                if (shown > 2.5f && next) break;
                yield return null;
            }
            yield return FadeGroup(group, 0f, 0.8f);
            Time.timeScale = scale > 0f ? scale : 1f;
            Destroy(root);
        }

        private static Vector3 RandomTownPoint(Vector3 awayFrom, float minDistance)
        {
            for (int i = 0; i < 40; i++)
            {
                Vector3 p = new Vector3(Random.Range(-45f, 45f), 0f, Random.Range(-55f, 55f));
                if (Vector3.Distance(p, awayFrom) < minDistance) continue;
                if (NavMesh.SamplePosition(p, out NavMeshHit hit, 6f, NavMesh.AllAreas)) return hit.position;
            }
            return awayFrom + Vector3.forward * 60f;
        }

        /// <summary>Speaks one line of a conversation file: subtitle + recorded voice.</summary>
        private void Say(DialogueFile file, string id, int i, float seconds)
        {
            if (file == null || file.lines == null || i >= file.lines.Length) return;
            var l = file.lines[i];
            DialogueRunner.Instance.Bark(l.speaker, Loc.Language == "fr" ? l.fr : l.en, seconds);
            var clip = Resources.Load<AudioClip>($"Voices/{(Loc.Language == "fr" ? "fr" : "en")}/{id}_{i}");
            if (clip != null) sfx.PlayOneShot(clip, 1f);
        }

        private static Vector3 Head(Transform t) => t.position + Vector3.up * 1.6f;

        /// <summary>Omari taken by force, in five shots.</summary>
        private IEnumerator TakeOmari(System.Collections.Generic.List<NpcCombat> squad, Transform lwano, CameraModeController cam)
        {
            NpcAgent omari = Npc("Omari"), papa = Npc("Papa"), maman = Npc("Maman");
            if (omari == null || squad.Count == 0) yield break;
            var file = DialogueRunner.Load("act1_omari_taken");
            var shot = new GameObject("Omari_Shot").transform;
            if (cam != null) cam.SetStoryOverride(shot, 0f);
            DialogueRunner.HoldCamera = true;
            var guns = squad.Select(c => c.GetComponent<NpcArms>()).ToList();
            var legs = squad.Select(c => c.GetComponent<NpcAgent>()).ToList();
            NpcAgent grabber = legs[0], guard = legs.Count > 1 ? legs[1] : null;
            foreach (var c in squad) GiveTorch(c.transform);
            Vector3 street = grabber.transform.position;
            omari.ReactsToAlarm = false;

            // 1. Torches at the gate; they run in. "Open up! Everybody outside!" A shot in the air.
            Say(file, "act1_omari_taken", 0, 2.6f);
            var shots = Resources.LoadAll<AudioClip>("StoryAudio").Where(c => c.name.StartsWith("Gun")).ToArray();
            for (float t = 0f; t < 2.8f; t += Time.deltaTime)
            {
                foreach (var a in legs) a.MoveTo(omari.transform.position, a.RunSpeed);
                shot.position = lwano.position - lwano.forward * 1.2f + lwano.right * 0.6f + Vector3.up * 1.75f;
                shot.rotation = Quaternion.LookRotation(Head(grabber.transform) - shot.position);
                if (t > 1.2f && t - Time.deltaTime <= 1.2f && shots.Length > 0) sfx.PlayOneShot(shots[0], 1f);
                yield return null;
            }

            // 2. The grab: the first soldier takes Omari by the arm, the second covers the family with his rifle.
            if (guard != null) { guard.Hold(); if (guns[1] != null) { guns[1].Draw(true); guns[1].AimAt(Head(lwano) - Vector3.up * 0.3f, true); } }
            for (float t = 0f; t < 1.6f; t += Time.deltaTime)
            {
                if (Vector3.Distance(grabber.transform.position, omari.transform.position) > 1f) grabber.MoveTo(omari.transform.position, grabber.RunSpeed);
                else grabber.Hold();
                shot.position = omari.transform.position + Flat(lwano.position - omari.transform.position).normalized * 2.4f + Vector3.Cross(Vector3.up, Flat(lwano.position - omari.transform.position)).normalized * 1.4f + Vector3.up * 1.4f;
                shot.rotation = Quaternion.LookRotation((Head(omari.transform) + Head(grabber.transform)) / 2f - shot.position);
                yield return null;
            }
            var oc = omari.GetComponent<NpcCombat>(); if (oc != null) oc.Surrender(12f);           // hands up
            if (guns[0] != null) { guns[0].Draw(true); guns[0].AimAt(Head(omari.transform) - Vector3.up * 0.4f, true); }
            if (maman != null) maman.FleeFrom(grabber.transform.position);
            yield return new WaitForSeconds(1.2f);

            // 3. Pulled towards the street, looking back: "Lwano! Lwanooo!"
            Say(file, "act1_omari_taken", 1, 2.8f);
            Vector3 away = street + Flat(street - omari.transform.position).normalized * 25f;
            if (NavMesh.SamplePosition(away, out NavMeshHit ah, 8f, NavMesh.AllAreas)) away = ah.position;
            for (float t = 0f; t < 3f; t += Time.deltaTime)
            {
                omari.MoveTo(away, omari.WalkSpeed * 1.3f);
                grabber.MoveTo(omari.transform.position - Flat(away - omari.transform.position).normalized * 0.9f, grabber.RunSpeed);
                shot.position = Head(lwano) - lwano.forward * 0.8f + lwano.right * 0.45f;                 // over Lwano's shoulder
                shot.rotation = Quaternion.LookRotation(Head(omari.transform) - shot.position);
                yield return null;
            }

            // 4. Papa steps forward, the rifle swings to him: "No! Not my son!"
            if (papa != null)
            {
                Say(file, "act1_omari_taken", 2, 2.6f);
                Vector3 to = papa.transform.position + Flat(omari.transform.position - papa.transform.position).normalized * 1.2f;
                papa.MoveTo(to, papa.WalkSpeed * 1.5f);
                if (guard != null && guns[1] != null) guns[1].AimAt(Head(papa.transform) - Vector3.up * 0.3f, true);
                for (float t = 0f; t < 2.6f; t += Time.deltaTime)
                {
                    omari.MoveTo(away, omari.WalkSpeed * 1.3f);
                    grabber.MoveTo(omari.transform.position - Flat(away - omari.transform.position).normalized * 0.9f, grabber.RunSpeed);
                    Vector3 g = guard != null ? guard.transform.position : grabber.transform.position;
                    shot.position = g + Vector3.up * 1.55f - Flat(papa.transform.position - g).normalized * 0.7f + Vector3.Cross(Vector3.up, Flat(papa.transform.position - g)).normalized * 0.35f;
                    shot.rotation = Quaternion.LookRotation(Head(papa.transform) - shot.position);       // past the rifle, at Papa
                    yield return null;
                }
                papa.Hold();
            }

            // 5. Wide: the torches disappear into the rain with Omari; the second soldier backs out after them.
            for (float t = 0f; t < 3.5f; t += Time.deltaTime)
            {
                omari.MoveTo(away, omari.WalkSpeed * 1.3f);
                grabber.MoveTo(omari.transform.position - Flat(away - omari.transform.position).normalized * 0.9f, grabber.WalkSpeed * 1.4f);
                if (guard != null && t > 1f) guard.MoveTo(grabber.transform.position, guard.WalkSpeed * 1.2f);
                shot.position = lwano.position + Vector3.up * 2.6f - lwano.forward * 3f;
                shot.rotation = Quaternion.LookRotation(Vector3.Lerp(omari.transform.position, away, 0.3f) + Vector3.up - shot.position);
                yield return null;
            }
            yield return Fade(1f, 0.6f);
            NpcPopulation.KeepActive.Remove(omari); NpcPopulation.KeepHidden.Add(omari); omari.gameObject.SetActive(false);
            StoryFlags.Set("omari_taken");
            foreach (var g in guns) if (g != null) g.Draw(false);
            DialogueRunner.HoldCamera = false;
            if (cam != null) cam.ClearStoryOverride(0f);
            Destroy(shot.gameObject);
            yield return Fade(0f, 0.6f);
        }

        // ------------------------------------------------------------------ the raid, the timer, failure

        /// <summary>While the Katanyama are in town at night: torches, distant shooting, people panicking.</summary>
        private IEnumerator Raid()
        {
            float shots = Time.time + 4f, panic = Time.time + 1f;
            while (KatanyamaPatrols.Instance != null && !StoryFlags.Has("act1_done"))
            {
                if (KatanyamaPatrols.Instance.Deployed)
                {
                    var soldiers = FindObjectsByType<NpcCombat>(FindObjectsSortMode.None).Where(c => c.Faction == Faction.Katanyama && c.isActiveAndEnabled).ToArray();
                    foreach (var c in soldiers) GiveTorch(c.transform);
                    if (Time.time > shots) { StartCoroutine(Gunshots()); shots = Time.time + Random.Range(10f, 22f); }
                    // The whole town is in panic all night: people keep running from wherever the soldiers are.
                    if (Time.time > panic && soldiers.Length > 0)
                    {
                        foreach (var c in soldiers) TownAlarm.Raise(c.transform.position, 50f);
                        panic = Time.time + Random.Range(4f, 7f);
                    }
                }
                yield return new WaitForSeconds(2f);
            }
            raid = null;
        }

        private static void GiveTorch(Transform soldier)
        {
            if (soldier.Find("Torch") != null) return;
            var t = new GameObject("Torch").transform;
            t.SetParent(soldier, false); t.localPosition = new Vector3(0.3f, 1.35f, 0.35f); t.localRotation = Quaternion.Euler(12f, 0f, 0f);
            var beam = t.gameObject.AddComponent<Light>();
            beam.type = LightType.Spot; beam.range = 22f; beam.spotAngle = 50f; beam.intensity = 5f; beam.color = new Color(1f, 0.92f, 0.78f); beam.shadows = LightShadows.None;
            var body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(t, false); body.transform.localPosition = new Vector3(0f, 0f, -0.08f); body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); body.transform.localScale = new Vector3(0.05f, 0.1f, 0.05f);
            var r = body.GetComponent<Renderer>(); r.material.color = new Color(0.1f, 0.1f, 0.1f); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>The asphalt road appears and the invisible gate in the north limit opens (every copy in the scene).</summary>
        private static void RevealGomaRoad()
        {
            foreach (Transform g in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (g.name != "Goma_Road") continue;
                g.gameObject.SetActive(true);
                var road = g.Find("Asphalt"); if (road != null) { road.gameObject.SetActive(true); LayOnGround(road); }
                var gate = g.Find("Gate"); if (gate != null) gate.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// The road mesh was made for the terrain as it was then; the hills have changed since. Every point of the
        /// road is put back on the ground as it is now (a few cm above, so it does not flicker).
        /// </summary>
        private static void LayOnGround(Transform road)
        {
            var mf = road.GetComponent<MeshFilter>();
            Terrain terrain = Terrain.activeTerrain;
            if (mf == null || mf.sharedMesh == null || terrain == null) return;
            Mesh mesh = Instantiate(mf.sharedMesh);
            Vector3[] v = mesh.vertices;
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 w = road.TransformPoint(v[i]);
                w.y = terrain.SampleHeight(w) + terrain.transform.position.y + 0.06f;
                v[i] = road.InverseTransformPoint(w);
            }
            mesh.vertices = v; mesh.RecalculateNormals(); mesh.RecalculateBounds();
            mf.sharedMesh = mesh;
        }

        /// <summary>Stops the clock at a night hour for the rest of Act I.</summary>
        private static void FreezeNight(float hour)
        {
            if (TimeOfDay.Instance == null) return;
            TimeOfDay.Instance.SetHold(-1f);
            TimeOfDay.Instance.SetTime(hour);
            TimeOfDay.Instance.SetRunning(false);
        }

        /// <summary>1:30 of real time to reach the family. Out of time: mission failed, back to the bed scene save.</summary>
        private IEnumerator MissionTimer(string objective, float seconds)
        {
            float t = seconds;
            timerGroup.alpha = 1f;
            while (t > 0f && ObjectiveManager.Instance != null && ObjectiveManager.Instance.IsCurrent(objective) && !failing)
            {
                if (!DialogueRunner.InCinematic) t -= Time.deltaTime;
                int s = Mathf.CeilToInt(t);
                timerText.text = $"{s / 60}:{s % 60:00}";
                timerText.color = t < 20f ? new Color(1f, 0.25f, 0.2f) : Color.white;
                yield return null;
            }
            timerGroup.alpha = 0f;
            if (t <= 0f && ObjectiveManager.Instance != null && ObjectiveManager.Instance.IsCurrent(objective)) StartCoroutine(Fail(Loc.Get("night.late"), true));
        }

        private void OnPlayerDied()
        {
            bool inMission = ObjectiveManager.Instance != null && (ObjectiveManager.Instance.IsCurrent("reach_family") || ObjectiveManager.Instance.IsCurrent("leave_sake"));
            StartCoroutine(Fail(Loc.Get("night.killed"), false, inMission));
        }

        /// <summary>Big "MISSION FAILED" / "KILLED" on screen; reloads the last save when asked to (death reloads by itself).</summary>
        private IEnumerator Fail(string reason, bool reload, bool mission = true)
        {
            if (failing) yield break;
            failing = true;
            var input = FindFirstObjectByType<PlayerInputReader>();
            if (input != null) input.SetGameplayInputEnabled(false);
            title.text = mission ? Loc.Get("night.failed") : reason;
            title.color = new Color(0.95f, 0.2f, 0.15f);
            sub.text = mission ? reason : "";
            StartCoroutine(FadeGroup(black, 0.65f, 0.8f));
            yield return FadeGroup(titleGroup, 1f, 0.5f);
            yield return new WaitForSeconds(3.2f);
            if (!reload) yield break;
            var save = SaveManager.Instance;
            if (save != null) { if (SaveManager.HasSave) save.ReloadInPlace(); else save.RestartScene(); }
        }

        // ------------------------------------------------------------------ helpers and UI

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude < 0.0001f ? Vector3.forward : v; }

        private IEnumerator Fade(float to, float s) => FadeGroup(black, to, s);

        private static IEnumerator FadeGroup(CanvasGroup g, float to, float s)
        {
            float from = g.alpha;
            for (float t = 0f; t < s; t += Time.unscaledDeltaTime) { g.alpha = Mathf.Lerp(from, to, t / s); yield return null; }
            g.alpha = to;
        }

        private static IEnumerator FadeAudio(AudioSource a, float to, float s)
        {
            float from = a.volume;
            for (float t = 0f; t < s; t += Time.deltaTime) { a.volume = Mathf.Lerp(from, to, t / s); yield return null; }
            a.volume = to;
        }

        /// <summary>Radio hiss, made in code (no audio file needed).</summary>
        private static AudioClip Static()
        {
            const int rate = 22050; var d = new float[rate * 2]; var r = new System.Random(3); float lp = 0f;
            for (int i = 0; i < d.Length; i++) { float n = (float)r.NextDouble() * 2f - 1f; lp += 0.35f * (n - lp); d[i] = (n - lp) * 0.6f * (0.8f + 0.2f * Mathf.Sin(i * 0.0009f)); }
            var c = AudioClip.Create("RadioStatic", d.Length, 1, rate, false); c.SetData(d, 0); return c;
        }

        private void BuildUi()
        {
            var go = new GameObject("Night_UI");
            go.transform.SetParent(transform, false);
            var canvas = go.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 80;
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
            title = Text(tg.transform, 64f, new Vector2(0f, 30f), FontStyles.Bold);
            sub = Text(tg.transform, 34f, new Vector2(0f, -40f), FontStyles.Normal);
            sub.color = new Color(0.96f, 0.96f, 0.96f);
            var tm = new GameObject("Timer", typeof(RectTransform), typeof(CanvasGroup));
            tm.transform.SetParent(go.transform, false);
            var tmr = (RectTransform)tm.transform; tmr.anchorMin = tmr.anchorMax = new Vector2(0.5f, 1f); tmr.sizeDelta = new Vector2(300f, 60f); tmr.anchoredPosition = new Vector2(0f, -50f);
            timerGroup = tm.GetComponent<CanvasGroup>(); timerGroup.alpha = 0f;
            timerText = Text(tm.transform, 44f, Vector2.zero, FontStyles.Bold);
            ((RectTransform)timerText.transform).sizeDelta = new Vector2(300f, 60f);
        }

        private static TMP_Text Text(Transform parent, float size, Vector2 pos, FontStyles style)
        {
            var t = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            t.transform.SetParent(parent, false);
            var r = t.rectTransform; r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f); r.sizeDelta = new Vector2(1600f, 100f); r.anchoredPosition = pos;
            t.fontSize = size; t.fontStyle = style; t.alignment = TextAlignmentOptions.Center; t.color = Color.white; t.characterSpacing = 6f;
            return t;
        }
    }
}

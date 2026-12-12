using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using KivuVita.Localization;
using KivuVita.NPC;
using KivuVita.Player;
using KivuVita.Story;
using KivuVita.UI;

namespace KivuVita.Combat
{
    /// <summary>
    /// B (gamepad: right shoulder) = Lwano shouts for Omari and Jeanbeck. They come running, fight whoever is
    /// threatening him (Jeanbeck with his machete, Omari with his fists), stay close for a while, then go home.
    /// Far away they arrive from behind after a short while. Not available while a story flag says they are gone
    /// ("omari_taken", "jeanbeck_gone") or during cinematics. One call per minute.
    /// </summary>
    public class CallAllies : MonoBehaviour
    {
        [SerializeField] private float cooldown = 60f;
        [SerializeField] private float stayFor = 90f;
        [SerializeField] private string[] allyNames = { "Omari", "Jeanbeck" };

        private class Ally
        {
            public NpcCombat fight; public NpcAgent npc; public NpcArms arms;
            public string flagGone;
            public bool onDuty;
        }

        private readonly List<Ally> allies = new List<Ally>();
        private PlayerInputReader input;
        private float nextCall, dutyUntil, think;
        private readonly List<NpcCombat> everyone = new List<NpcCombat>();
        private float listAge = 99f;
        private NavMeshPath path;

        private void Start()
        {
            input = GetComponent<PlayerInputReader>();
            path = new NavMeshPath();
            foreach (string n in allyNames)
            {
                GameObject go = FindInactive(n);
                if (go == null) continue;
                allies.Add(new Ally
                {
                    fight = go.GetComponent<NpcCombat>(), npc = go.GetComponent<NpcAgent>(), arms = go.GetComponent<NpcArms>(),
                    flagGone = n == "Omari" ? "omari_taken" : "jeanbeck_gone"
                });
            }
        }

        private static GameObject FindInactive(string name)
        {
            foreach (NpcAgent a in FindObjectsByType<NpcAgent>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (a.name == name) return a.gameObject;
            return null;
        }

        /// <summary>
        /// Calling Omari and Jeanbeck is switched off in Act I (they are not where the call expects them at night).
        /// Kept for later: set the story flag "allies_unlocked" (e.g. in Goma) to turn it back on.
        /// </summary>
        public static bool Unlocked => StoryFlags.Has("allies_unlocked");

        private void Update()
        {
            if (!Unlocked) return;
            Keyboard k = Keyboard.current; Gamepad g = Gamepad.current;
            bool pressed = (k != null && k.bKey.wasPressedThisFrame) || (g != null && g.rightShoulder.wasPressedThisFrame);
            if (pressed && input != null && input.GameplayEnabled && !Dialogue.DialogueRunner.InCinematic) Call();
            if (Time.time < dutyUntil) Duty(); else if (dutyUntil > 0f) StandDown();
        }

        public void Call()
        {
            if (Time.time < nextCall) { HudMessages.ShowText(string.Format(Loc.Get("msg.call_wait"), Mathf.CeilToInt(nextCall - Time.time))); return; }
            var available = allies.FindAll(a => a.fight != null && !StoryFlags.Has(a.flagGone) && !a.npc.GetComponent<NpcHealth>().IsDead);
            if (available.Count == 0) { HudMessages.Show("msg.call_nobody"); return; }
            nextCall = Time.time + cooldown;
            dutyUntil = Time.time + stayFor;
            if (Dialogue.DialogueRunner.Instance != null)
                Dialogue.DialogueRunner.Instance.Bark("Lwano", Loc.Get(available.Count > 1 ? "bark.call.both" : available[0].npc.name == "Omari" ? "bark.call.omari" : "bark.call.jeanbeck"), 2.5f);
            foreach (Ally a in available)
            {
                a.onDuty = true;
                a.fight.AllyMode = true;
                NpcPopulation.KeepActive.Add(a.npc);
                GameObject go = a.npc.gameObject;
                var agent = go.GetComponent<NavMeshAgent>();
                float d = Vector3.Distance(go.transform.position, transform.position);
                // Out of earshot, inside a house (no walkable path) or switched off: they come in from behind
                // Lwano a moment later, already running.
                bool reachable = go.activeInHierarchy && agent != null && agent.enabled && agent.isOnNavMesh && d < 60f &&
                                 NavMesh.CalculatePath(agent.nextPosition, transform.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete;
                if (!reachable)
                {
                    Vector3 at = BehindPlayer(Random.Range(14f, 20f));
                    if (go.transform.parent != null && !go.transform.parent.gameObject.activeInHierarchy) go.transform.parent.gameObject.SetActive(true);
                    go.SetActive(true);
                    if (agent != null) { agent.enabled = true; agent.Warp(at); }
                    go.transform.position = at;
                }
                a.npc.enabled = true; a.fight.enabled = true;
                a.fight.Calm();
                a.npc.MoveTo(transform.position, a.npc.RunSpeed);
            }
            HudMessages.Show("msg.call_coming");
        }

        private void Duty()
        {
            think -= Time.deltaTime;
            if (think > 0f) return;
            think = 0.3f;
            Transform threat = FindThreat();
            foreach (Ally a in allies)
            {
                if (!a.onDuty || a.fight == null || !a.fight.isActiveAndEnabled) continue;
                if (a.fight.Fighting || a.fight.IsDown) continue;
                if (threat != null) { a.fight.StartFight(threat, true); continue; }
                // Nothing to fight: stay near Lwano, a little behind.
                float d = Vector3.Distance(a.npc.transform.position, transform.position);
                if (d > 4f) a.npc.MoveTo(transform.position - transform.forward * 2f + transform.right * (a.npc.name == "Omari" ? 1.2f : -1.2f), d > 10f ? a.npc.RunSpeed : a.npc.WalkSpeed * 1.3f);
                else a.npc.Hold();
            }
        }

        /// <summary>The nearest person attacking or threatening Lwano (or a soldier who has seen him).</summary>
        private Transform FindThreat()
        {
            listAge += 0.3f;
            if (listAge > 2f)
            {
                listAge = 0f;
                everyone.Clear();
                everyone.AddRange(FindObjectsByType<NpcCombat>(FindObjectsSortMode.None));
            }
            Transform best = null; float bestD = 30f;
            foreach (NpcCombat c in everyone)
            {
                if (c == null || !c.isActiveAndEnabled || c.IsDown) continue;
                if (allies.Exists(a => a.fight == c)) continue;
                bool hostile = (c.Fighting && c.Target == transform) || (c.Threatening && c.Target == transform) || (c.Faction == Faction.Katanyama && c.Fighting);
                if (!hostile) continue;
                float d = Vector3.Distance(c.transform.position, transform.position);
                if (d < bestD) { bestD = d; best = c.transform; }
            }
            return best;
        }

        private void StandDown()
        {
            dutyUntil = 0f;
            foreach (Ally a in allies)
            {
                if (!a.onDuty || a.fight == null) continue;
                a.onDuty = false;
                a.fight.AllyMode = false;
                NpcPopulation.KeepActive.Remove(a.npc);
                if (a.fight.Fighting) continue;
                a.fight.Calm();
                if (a.npc.isActiveAndEnabled) { a.npc.MoveTo(a.npc.Home, a.npc.WalkSpeed); StartCoroutine(ReleaseAtHome(a.npc)); }
            }
            HudMessages.Show("msg.call_leave");
        }

        private System.Collections.IEnumerator ReleaseAtHome(NpcAgent npc)
        {
            for (float t = 0f; t < 120f && npc != null; t += 1f)
            {
                if (Vector3.Distance(npc.transform.position, npc.Home) < 1.5f) break;
                yield return new WaitForSeconds(1f);
            }
            if (npc != null && npc.isActiveAndEnabled) npc.Release();
        }

        private Vector3 BehindPlayer(float distance)
        {
            for (int i = 0; i < 12; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, Random.Range(-60f, 60f), 0f) * -transform.forward;
                Vector3 p = transform.position + dir * distance;
                if (NavMesh.SamplePosition(p, out NavMeshHit hit, 5f, NavMesh.AllAreas) && Mathf.Abs(hit.position.y - transform.position.y) < 3f) return hit.position;
            }
            return transform.position - transform.forward * 4f;
        }
    }
}

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using KivuVita.Combat;
using KivuVita.NPC;
using KivuVita.World;

namespace KivuVita.Life
{
    /// <summary>
    /// The town's day: people come out of their houses in the morning, go to their stall or corner, chat,
    /// go home in the evening and stay inside at night. Now and then two men argue in the street, and
    /// sometimes it turns into a fist fight (the crowd gathers round). Lives on the NPCs object.
    /// </summary>
    public class LifeDirector : MonoBehaviour
    {
        [Tooltip("Seconds between possible street quarrels near Lwano.")]
        [SerializeField] private Vector2 quarrelEvery = new Vector2(70f, 150f);
        [Range(0f, 1f)] [SerializeField] private float quarrelTurnsToFight = 0.6f;

        private readonly List<NpcLife> people = new List<NpcLife>();
        private readonly List<Seat> seats = new List<Seat>();
        private readonly Dictionary<NpcLife, Seat> goingToSit = new Dictionary<NpcLife, Seat>();
        private static readonly HashSet<NpcLife> hidden = new HashSet<NpcLife>();
        private readonly HashSet<NpcLife> commuting = new HashSet<NpcLife>();
        private float tick, nextQuarrel;
        private bool quarrelling;

        public static bool IsHidden(NpcLife l) => hidden.Contains(l);
        /// <summary>Settings: street quarrels and fights between townspeople.</summary>
        public static bool QuarrelsEnabled = true;

        private void Start()
        {
            people.AddRange(GetComponentsInChildren<NpcLife>(true));
            seats.AddRange(FindObjectsByType<Seat>(FindObjectsInactive.Include, FindObjectsSortMode.None));
            nextQuarrel = Time.time + Random.Range(quarrelEvery.x, quarrelEvery.y);
            // A game starting at night: people are already at home.
            float h = TimeOfDay.Instance != null ? TimeOfDay.Instance.Hour : 12f;
            foreach (NpcLife l in people) if (IsNight(l, h) && Random.value < 0.85f) SendInside(l);
        }

        private static bool IsNight(NpcLife l, float h) => h >= l.BedHour || h < l.WakeHour;

        /// <summary>Into the house: switched off until morning (or until Lwano walks in).</summary>
        public static void SendInside(NpcLife l)
        {
            if (l == null) return;
            l.Inside = true;
            l.GoingHome = false;
            hidden.Add(l);
            var a = l.GetComponent<NpcAgent>();
            NpcPopulation.KeepHidden.Add(a);
            l.gameObject.SetActive(false);
        }

        public static void Show(NpcLife l)
        {
            if (l == null) return;
            l.Inside = false;
            hidden.Remove(l);
            NpcPopulation.KeepHidden.Remove(l.GetComponent<NpcAgent>());
        }

        private void Update()
        {
            tick -= Time.deltaTime;
            if (tick <= 0f) { tick = 1f; Routine(); }
            if (QuarrelsEnabled && !quarrelling && Time.time > nextQuarrel) { nextQuarrel = Time.time + Random.Range(quarrelEvery.x, quarrelEvery.y); TryQuarrel(); }
        }

        private void Routine()
        {
            float h = TimeOfDay.Instance != null ? TimeOfDay.Instance.Hour : 12f;
            bool panic = TownAlarm.Active;
            foreach (NpcLife l in people)
            {
                if (l == null || l.Home == null) continue;
                var npc = l.GetComponent<NpcAgent>();
                if (NpcPopulation.KeepActive.Contains(npc)) continue;           // called, a guest, in a scene
                if (l.GetComponent<NpcHealth>().IsDead) continue;
                var fight = l.GetComponent<NpcCombat>();
                if (fight != null && fight.Busy) continue;
                bool night = IsNight(l, h);
                // Homebodies come out later and go in earlier.
                if (l.Homebody && (h < l.WakeHour + 2.5f || h > l.BedHour - 2f)) night = true;

                if (night)
                {
                    LeaveSeat(l, npc);
                    if (l.Inside) continue;
                    if (!l.gameObject.activeSelf) { SendInside(l); continue; }       // switched off far away: just home
                    if (!l.GoingHome) { l.GoingHome = true; commuting.Remove(l); npc.MoveTo(l.Home.DoorPoint, panic ? npc.RunSpeed : npc.WalkSpeed); }
                    else if (Flat(l.transform.position, l.Home.DoorPoint) < 1.3f) SendInside(l);
                    continue;
                }
                // Day.
                if (l.Inside && !HomeDoor.PlayerInside)
                {
                    if (panic) continue;                                            // stay in while there is shooting
                    Show(l);
                    l.transform.position = l.Home.DoorPoint;
                    l.gameObject.SetActive(true);
                    var agent = l.GetComponent<NavMeshAgent>();
                    if (agent != null && agent.isOnNavMesh) agent.Warp(l.Home.DoorPoint);
                    npc.MoveTo(l.DaySpot, npc.WalkSpeed);
                    commuting.Add(l);
                    continue;
                }
                if (l.GoingHome) { l.GoingHome = false; npc.MoveTo(l.DaySpot, npc.WalkSpeed); commuting.Add(l); continue; }
                if (commuting.Contains(l) && l.gameObject.activeSelf && Flat(l.transform.position, l.DaySpot) < 1.5f)
                {
                    commuting.Remove(l);
                    npc.Release(l.DaySpot);
                }
                Sit(l, npc, h);
            }
        }

        // ------------------------------------------------------------------ sitting by the house

        /// <summary>Late afternoon and evening (and homebodies all day), people sit on the rocks and chairs by their houses.</summary>
        private void Sit(NpcLife l, NpcAgent npc, float h)
        {
            if (!l.gameObject.activeInHierarchy || npc.Panicking || commuting.Contains(l)) return;
            if (goingToSit.TryGetValue(l, out Seat target))
            {
                if (target == null || (target.Occupant != l && !target.Free)) { goingToSit.Remove(l); return; }
                if (Flat(l.transform.position, target.SitPoint) < 0.8f)
                {
                    goingToSit.Remove(l);
                    if (npc.SitDown(target.SitPoint, target.Facing)) target.Occupant = l;
                    else target.Occupant = null;
                }
                return;
            }
            if (npc.Sitting)
            {
                // Get up now and then to stretch the legs.
                if (Random.value < 0.004f) LeaveSeat(l, npc);
                return;
            }
            bool sittingTime = (h >= 16.5f && h < l.BedHour) || (l.Homebody && h >= 9f);
            if (!sittingTime || Random.value > 0.03f) return;
            Seat best = null; float bestD = 18f;
            foreach (Seat s in seats)
            {
                if (s == null || !s.Free) continue;
                float d = Flat(s.transform.position, l.Home.DoorPoint);
                if (d < bestD) { bestD = d; best = s; }
            }
            if (best == null) return;
            best.Occupant = l;
            goingToSit[l] = best;
            npc.MoveTo(best.SitPoint, npc.WalkSpeed);
        }

        private void LeaveSeat(NpcLife l, NpcAgent npc)
        {
            goingToSit.Remove(l);
            foreach (Seat s in seats) if (s != null && s.Occupant == l) s.Occupant = null;
            if (npc.Sitting) { npc.StandUp(); npc.Release(); }
        }

        private static float Flat(Vector3 a, Vector3 b) { a.y = 0f; b.y = 0f; return Vector3.Distance(a, b); }

        // ------------------------------------------------------------------ street quarrels

        private void TryQuarrel()
        {
            Transform p = CombatEvents.Player;
            if (p == null || TownAlarm.Active || HomeDoor.PlayerInside) return;
            var men = new List<NpcCombat>();
            foreach (NpcLife l in people)
            {
                if (l == null || !l.gameObject.activeInHierarchy || !l.name.StartsWith("Man_")) continue;
                var c = l.GetComponent<NpcCombat>();
                if (c == null || c.Busy || c.Faction != Faction.Civilian) continue;
                if (Vector3.Distance(l.transform.position, p.position) > 35f) continue;
                men.Add(c);
            }
            for (int i = 0; i < men.Count; i++)
                for (int j = i + 1; j < men.Count; j++)
                    if (Vector3.Distance(men[i].transform.position, men[j].transform.position) < 9f)
                    {
                        StartCoroutine(Quarrel(men[i], men[j]));
                        return;
                    }
        }

        private IEnumerator Quarrel(NpcCombat a, NpcCombat b)
        {
            quarrelling = true;
            var na = a.GetComponent<NpcAgent>(); var nb = b.GetComponent<NpcAgent>();
            nb.MoveTo(a.transform.position + (b.transform.position - a.transform.position).normalized * 1.2f, nb.WalkSpeed * 1.3f);
            yield return new WaitForSeconds(2.5f);
            if (a == null || b == null || a.Busy || b.Busy) { quarrelling = false; yield break; }
            na.Hold(); nb.Hold();
            a.Say("bark.quarrel.a");
            yield return new WaitForSeconds(2.5f);
            if (b != null) b.Say("bark.quarrel.b");
            yield return new WaitForSeconds(2.5f);
            if (a == null || b == null || a.Busy || b.Busy) { quarrelling = false; yield break; }
            if (Random.value < quarrelTurnsToFight)
            {
                a.Say("bark.quarrel.fight");
                a.StartFight(b.transform, false);
                b.StartFight(a.transform, false);
            }
            else
            {
                b.Say("bark.quarrel.calm");
                na.Release(); nb.Release();
            }
            quarrelling = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => hidden.Clear();
    }
}

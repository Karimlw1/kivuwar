using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using KivuVita.Items;
using KivuVita.Localization;
using KivuVita.NPC;
using KivuVita.Player;
using KivuVita.UI;
using KivuVita.Weapons;
using KivuVita.World;

namespace KivuVita.Combat
{
    /// <summary>
    /// At night small groups of bandits (2-3, machetes and a pistol) come out of the dark towards Lwano.
    /// They threaten him: hand something over (E on one of them), fight, or run. A known killer is mostly left alone.
    /// Dev key: F12 = bandits now.
    /// </summary>
    public class BanditGangs : MonoBehaviour
    {
        [SerializeField] private Vector2 nightHours = new Vector2(20f, 4.5f);
        [Tooltip("Seconds between possible encounters.")]
        [SerializeField] private float cooldown = 240f;
        [Range(0f, 1f)] [SerializeField] private float chance = 0.4f;
        [SerializeField] private bool devKeys = true;

        private readonly List<NpcCombat> pool = new List<NpcCombat>();
        private readonly List<NpcCombat> gang = new List<NpcCombat>();
        private enum Phase { None, Approach, Demand, Fight, Leave }
        private Phase phase = Phase.None;
        private float nextCheck, demandUntil, phaseStart, farSince;
        private Transform player;

        public static BanditGangs Instance { get; private set; }
        /// <summary>Settings: 0 = never, 1 = normal, 2 = often.</summary>
        public static float Frequency = 1f;
        public bool Demanding => phase == Phase.Demand;

        private void Awake()
        {
            Instance = this;
            foreach (NpcCombat c in GetComponentsInChildren<NpcCombat>(true)) { pool.Add(c); c.gameObject.SetActive(false); }
            nextCheck = Time.time + 60f;
        }

        private void Update()
        {
            if (player == null) player = CombatEvents.Player;
            if (player == null) return;
            if (devKeys && Keyboard.current != null && Keyboard.current.f12Key.wasPressedThisFrame && !Keyboard.current.shiftKey.isPressed) Spawn();

            switch (phase)
            {
                case Phase.None:
                    if (Time.time < nextCheck) break;
                    nextCheck = Time.time + 20f;
                    float h = TimeOfDay.Instance != null ? TimeOfDay.Instance.Hour : 12f;
                    bool night = h >= nightHours.x || h < nightHours.y;
                    if (night && !Dialogue.DialogueRunner.InCinematic && Random.value < chance * Frequency) { Spawn(); nextCheck = Time.time + cooldown; }
                    break;
                case Phase.Approach: Approach(); break;
                case Phase.Demand: Demand(); break;
                case Phase.Fight: Fight(); break;
                case Phase.Leave: Leave(); break;
            }
        }

        // ------------------------------------------------------------------ phases

        public void Spawn()
        {
            if (phase != Phase.None) return;
            var free = pool.FindAll(c => c != null && !c.gameObject.activeSelf && !c.GetComponent<NpcHealth>().IsDead);
            if (free.Count < 2) return;
            if (!SpawnPoint(out Vector3 at)) return;
            gang.Clear();
            int n = Mathf.Min(free.Count, Random.Range(2, 4));
            for (int i = 0; i < n; i++)
            {
                NpcCombat b = free[Random.Range(0, free.Count)];
                free.Remove(b);
                Vector2 r = Random.insideUnitCircle * 2f;
                Vector3 p = at + new Vector3(r.x, 0f, r.y);
                if (NavMesh.SamplePosition(p, out NavMeshHit hit, 3f, NavMesh.AllAreas)) p = hit.position;
                b.transform.position = p;
                b.gameObject.SetActive(true);
                var agent = b.GetComponent<NavMeshAgent>();
                if (agent != null && agent.isOnNavMesh) agent.Warp(p);
                b.Calm();
                gang.Add(b);
            }
            phase = Phase.Approach;
            phaseStart = Time.time;
        }

        /// <summary>A walkable spot 28-40 m from Lwano, behind him (out of the camera's view).</summary>
        private bool SpawnPoint(out Vector3 at)
        {
            Camera cam = Camera.main;
            for (int i = 0; i < 20; i++)
            {
                Vector2 r = Random.insideUnitCircle.normalized * Random.Range(28f, 40f);
                Vector3 p = player.position + new Vector3(r.x, 0f, r.y);
                if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 4f, NavMesh.AllAreas)) continue;
                if (Mathf.Abs(hit.position.y - player.position.y) > 3f) continue;
                if (cam != null)
                {
                    Vector3 v = cam.WorldToViewportPoint(hit.position + Vector3.up);
                    if (v.z > 0f && v.x > -0.1f && v.x < 1.1f && v.y > -0.1f && v.y < 1.1f) continue;
                }
                var path = new NavMeshPath();
                if (!NavMesh.CalculatePath(hit.position, player.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                at = hit.position; return true;
            }
            at = Vector3.zero; return false;
        }

        private void Approach()
        {
            gang.RemoveAll(b => b == null || !b.gameObject.activeSelf || b.GetComponent<NpcHealth>().IsDead);
            if (gang.Count == 0) { End(); return; }
            if (AnyFighting()) { AllFight(); return; }
            NpcCombat lead = gang[0];
            float d = Vector3.Distance(lead.transform.position, player.position);
            for (int i = 0; i < gang.Count; i++)
            {
                Vector3 side = Quaternion.Euler(0f, (i - (gang.Count - 1) * 0.5f) * 35f, 0f) * (gang[i].transform.position - player.position).normalized;
                gang[i].GetComponent<NpcAgent>().MoveTo(player.position + side * 3f, d > 15f ? gang[i].GetComponent<NpcAgent>().RunSpeed * 0.7f : gang[i].GetComponent<NpcAgent>().WalkSpeed * 1.3f);
            }
            if (Time.time - phaseStart > 60f) { StartLeave(); return; }
            if (d > 10f || !Senses.CanSee(lead.transform, player, 30f, 360f)) return;

            if (PlayerRep.Feared && Random.value < 0.7f)
            {
                Bark(lead, "bark.bandit.scared");
                StartLeave();
                return;
            }
            Bark(lead, "bark.bandit.demand");
            HudMessages.Show("msg.bandits");
            foreach (NpcCombat b in gang) b.Threaten(player);
            phase = Phase.Demand;
            demandUntil = Time.time + 14f;
            farSince = -1f;
        }

        private void Demand()
        {
            gang.RemoveAll(b => b == null || !b.gameObject.activeSelf || b.GetComponent<NpcHealth>().IsDead);
            if (gang.Count == 0) { End(); return; }
            if (AnyFighting()) { AllFight(); return; }
            float d = Vector3.Distance(gang[0].transform.position, player.position);
            // Running away: they chase for a while, then give up.
            if (d > 9f) { if (farSince < 0f) farSince = Time.time; } else farSince = -1f;
            if (farSince > 0f && Time.time - farSince > 10f) { Bark(gang[0], "bark.bandit.giveup"); StartLeave(); return; }
            // A gun pointed at them: they attack first.
            var lo = player.GetComponent<WeaponLoadout>();
            bool aimed = lo != null && lo.IsAiming && lo.Current != null && !lo.Current.IsMelee;
            if (aimed || Time.time > demandUntil) { Bark(gang[0], "bark.bandit.attack"); AllFight(); }
            else if (Time.time > demandUntil - 6f && Random.value < 0.01f) Bark(gang[0], "bark.bandit.hurry");
        }

        private void Fight()
        {
            gang.RemoveAll(b => b == null || !b.gameObject.activeSelf || b.GetComponent<NpcHealth>().IsDead);
            if (gang.Count == 0) { End(); return; }
            bool anyone = false;
            foreach (NpcCombat b in gang) if (b.Fighting || b.IsDown) anyone = true;
            var ph = player.GetComponent<Survival.Health>();
            if (!anyone || (ph != null && ph.IsDead)) StartLeave();
        }

        private void StartLeave()
        {
            phase = Phase.Leave;
            phaseStart = Time.time;
            foreach (NpcCombat b in gang)
            {
                if (b == null || b.GetComponent<NpcHealth>().IsDead) continue;
                b.Calm();
                Vector3 away = (b.transform.position - player.position); away.y = 0f;
                Vector3 to = b.transform.position + away.normalized * 60f;
                if (NavMesh.SamplePosition(to, out NavMeshHit hit, 10f, NavMesh.AllAreas)) to = hit.position;
                b.GetComponent<NpcAgent>().MoveTo(to, b.GetComponent<NpcAgent>().RunSpeed * 0.8f);
            }
        }

        private void Leave()
        {
            bool allGone = true;
            foreach (NpcCombat b in gang)
            {
                if (b == null || !b.gameObject.activeSelf || b.GetComponent<NpcHealth>().IsDead) continue;
                if (b.Fighting) { AllFight(); return; }
                float d = Vector3.Distance(b.transform.position, player.position);
                Camera cam = Camera.main;
                bool seen = cam != null && cam.WorldToViewportPoint(b.transform.position).z > 0f && d < 30f;
                if ((d > 40f && !seen) || Time.time - phaseStart > 40f) b.gameObject.SetActive(false);
                else allGone = false;
            }
            if (allGone) End();
        }

        private void End()
        {
            phase = Phase.None;
            gang.Clear();
            nextCheck = Time.time + cooldown;
        }

        private bool AnyFighting()
        {
            foreach (NpcCombat b in gang) if (b.Fighting) return true;
            return false;
        }

        private void AllFight()
        {
            phase = Phase.Fight;
            foreach (NpcCombat b in gang) if (b != null && !b.IsDown) b.StartFight(player, true);
        }

        private static void Bark(NpcCombat who, string key)
        {
            if (Dialogue.DialogueRunner.Instance == null) return;
            Dialogue.DialogueRunner.Instance.Bark(Loc.Get("npc.bandit"), Loc.Get(key + "." + Random.Range(1, 4)), 3f);
        }

        // ------------------------------------------------------------------ paying them off

        /// <summary>Lwano hands things over: they take up to two kinds of item (half of each stack) and go.</summary>
        public void HandOver(Inventory inv)
        {
            if (phase != Phase.Demand) return;
            int taken = 0;
            var wallet = KivuVita.Economy.Wallet.Instance;
            if (wallet != null && wallet.Cash >= 5)
            {
                int money = wallet.Take(Mathf.CeilToInt(wallet.Cash * Random.Range(0.5f, 0.8f)));
                HudMessages.ShowText(string.Format(Loc.Get("msg.robbed_cash"), KivuVita.Economy.Wallet.Format(money)));
                Bark(gang[0], "bark.bandit.thanks");
                StartLeave();
                return;
            }
            if (inv != null)
            {
                var slots = new List<int>();
                for (int i = 0; i < inv.SlotCount; i++) if (!inv.GetSlot(i).IsEmpty) slots.Add(i);
                for (int n = 0; n < 2 && slots.Count > 0; n++)
                {
                    int pick = slots[Random.Range(0, slots.Count)];
                    slots.Remove(pick);
                    ItemStack s = inv.GetSlot(pick);
                    int amount = Mathf.Max(1, s.count / 2);
                    inv.RemoveAt(pick, amount);
                    taken++;
                }
            }
            HudMessages.Show(taken > 0 ? "msg.robbed" : "msg.robbed_nothing");
            if (taken == 0 && Random.value < 0.6f) { Bark(gang[0], "bark.bandit.attack"); AllFight(); return; }
            Bark(gang[0], "bark.bandit.thanks");
            StartLeave();
        }
    }
}

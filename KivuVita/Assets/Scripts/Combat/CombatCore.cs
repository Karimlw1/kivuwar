using System;
using System.Collections.Generic;
using UnityEngine;
using KivuVita.Weapons;

namespace KivuVita.Combat
{
    /// <summary>Who someone is in a fight.</summary>
    public enum Faction { Civilian, Guard, Bandit, Katanyama, Player }

    /// <summary>How someone was hurt: fists start a street fight, blades and guns start a panic.</summary>
    public enum AssaultKind { Fist, Blade, Gun, Explosion }

    public static class Factions
    {
        /// <summary>Do these two attack each other on sight?</summary>
        public static bool Hostile(Faction a, Faction b)
        {
            if (a == b) return false;
            if (a == Faction.Katanyama || b == Faction.Katanyama) return true;   // the rebels threaten everyone
            return false;                                                         // everyone else only fights when provoked
        }

        public static Faction Of(GameObject go)
        {
            if (go == null) return Faction.Civilian;
            if (go.CompareTag("Player")) return Faction.Player;
            var c = go.GetComponentInParent<NpcCombat>();
            return c != null ? c.Faction : Faction.Civilian;
        }
    }

    /// <summary>
    /// What happens in a fight, so people around can react: every hit, shot and death goes through here.
    /// </summary>
    public static class CombatEvents
    {
        /// <summary>attacker, victim, kind, where.</summary>
        public static event Action<GameObject, GameObject, AssaultKind, Vector3> Assault;
        /// <summary>A loud sound: where, how far it carries, who made it, what kind.</summary>
        public static event Action<Vector3, float, GameObject, AssaultKind> Noise;
        /// <summary>killer (may be null), victim, where.</summary>
        public static event Action<GameObject, GameObject, Vector3> Killed;

        public static GameObject CurrentAttacker { get; private set; }
        public static AssaultKind CurrentKind { get; private set; } = AssaultKind.Gun;

        private static Transform player;
        public static Transform Player
        {
            get
            {
                if (player == null)
                {
                    GameObject p = GameObject.FindWithTag("Player");
                    if (p == null) p = GameObject.Find("Player_Lwano");
                    player = p != null ? p.transform : null;
                }
                return player;
            }
        }

        /// <summary>Hurt something and let the town know who did it.</summary>
        public static void Deal(IDamageable target, float damage, Vector3 point, Vector3 dir, Collider part, GameObject attacker, AssaultKind kind)
        {
            if (target == null) return;
            CurrentAttacker = attacker; CurrentKind = kind;
            try { target.TakeHit(damage, point, dir, part); }
            finally { CurrentAttacker = null; CurrentKind = AssaultKind.Gun; }
            var victim = (target as Component) != null ? ((Component)target).gameObject : null;
            if (victim != null && target.IsFlesh) Assault?.Invoke(attacker, victim, kind, point);
        }

        public static void MakeNoise(Vector3 at, float radius, GameObject source, AssaultKind kind) => Noise?.Invoke(at, radius, source, kind);

        public static void ReportKill(GameObject killer, GameObject victim, Vector3 at)
        {
            Killed?.Invoke(killer, victim, at);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Assault = null; Noise = null; Killed = null; player = null;
            PlayerRep.Reset();
        }
    }

    /// <summary>What the town has seen Lwano do. Witnessed killings make bandits careful and guards hostile.</summary>
    public static class PlayerRep
    {
        public static int WitnessedKills { get; private set; }
        public static int WitnessedAssaults { get; private set; }
        private static float lastDecay;

        public static void SawKill() { WitnessedKills++; }
        public static void SawAssault() { WitnessedAssaults++; }

        /// <summary>Bandits leave a known killer alone (most of the time).</summary>
        public static bool Feared => WitnessedKills >= 2;

        public static void Tick()
        {
            // Memories fade: one killing is forgotten every ten real minutes.
            if (Time.time - lastDecay < 600f) return;
            lastDecay = Time.time;
            if (WitnessedKills > 0) WitnessedKills--;
            if (WitnessedAssaults > 0) WitnessedAssaults--;
        }

        public static void Reset() { WitnessedKills = 0; WitnessedAssaults = 0; lastDecay = 0f; }
        public static void Load(int kills, int assaults) { WitnessedKills = kills; WitnessedAssaults = assaults; }
    }

    /// <summary>Sight and hearing.</summary>
    public static class Senses
    {
        private static readonly RaycastHit[] Hits = new RaycastHit[8];

        /// <summary>Can this person see that one? Range shrinks at night; the head turns, so the cone is wide.</summary>
        public static bool CanSee(Transform eyes, Transform target, float range, float fieldOfView = 150f)
        {
            if (eyes == null || target == null) return false;
            float night = World.TimeOfDay.Instance != null ? World.TimeOfDay.Instance.NightAmount : 0f;
            range *= Mathf.Lerp(1f, 0.45f, night);
            Vector3 from = eyes.position + Vector3.up * 1.6f;
            Vector3 to = target.position + Vector3.up * 1.2f;
            Vector3 d = to - from;
            float dist = d.magnitude;
            if (dist > range) return false;
            if (dist > 2f && Vector3.Angle(eyes.forward, new Vector3(d.x, 0f, d.z)) > fieldOfView * 0.5f) return false;
            int n = Physics.RaycastNonAlloc(from, d / dist, Hits, dist, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Transform t = Hits[i].collider.transform;
                if (t.IsChildOf(eyes) || t.IsChildOf(target)) continue;
                if (Hits[i].collider.GetComponentInParent<UnityEngine.AI.NavMeshAgent>() != null) continue;   // other people don't block
                if (Hits[i].collider.attachedRigidbody != null && !Hits[i].collider.attachedRigidbody.isKinematic) continue;
                return false;
            }
            return true;
        }

        public static bool CanHear(Transform ears, Vector3 at, float radius) =>
            ears != null && (ears.position - at).sqrMagnitude < radius * radius;
    }
}

using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using KivuVita.Weapons;
using KivuVita.Combat;

namespace KivuVita.NPC
{
    /// <summary>
    /// A person can be hurt and killed. Head hits count much more. On death the body becomes a ragdoll that
    /// falls the way the hit pushes it, blood spreads under it, and everyone around panics.
    /// </summary>
    public class NpcHealth : MonoBehaviour, IDamageable
    {
        [SerializeField] private float maxHealth = 100f;
        private float health;
        private bool dead;
        private Animator anim;

        public bool IsDead => dead;
        public bool IsFlesh => true;
        public event System.Action<NpcHealth> Died;
        /// <summary>damage, attacker (may be null), kind, direction of the blow.</summary>
        public event System.Action<float, GameObject, AssaultKind, Vector3> Damaged;
        /// <summary>Beaten with fists until they can't stand: down for a while, not dead.</summary>
        public event System.Action<GameObject> KnockedOut;
        public float Normalized => health / maxHealth;
        public void Heal(float amount) { if (!dead) health = Mathf.Min(maxHealth, health + amount); }

        private void Awake()
        {
            health = maxHealth;
            anim = GetComponentInChildren<Animator>();
        }

        public void TakeHit(float damage, Vector3 point, Vector3 direction, Collider part)
        {
            if (dead)
            {
                if (part != null && part.attachedRigidbody != null) part.attachedRigidbody.AddForceAtPosition(direction * damage * 0.15f, point, ForceMode.Impulse);
                return;
            }
            float headY = transform.position.y + 1.5f;
            if (anim != null && anim.isHuman)
            {
                Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
                if (head != null) headY = head.position.y - 0.12f;
            }
            GameObject attacker = CombatEvents.CurrentAttacker;
            AssaultKind kind = CombatEvents.CurrentKind;
            // Soldiers' stray bullets don't hit their own side.
            if (attacker != null && attacker != gameObject)
            {
                var me = Factions.Of(gameObject);
                if ((me == Faction.Katanyama || me == Faction.Bandit) && Factions.Of(attacker) == me) return;
            }
            if (point.y > headY) damage *= kind == AssaultKind.Fist ? 1.5f : 3f;
            if (kind == AssaultKind.Fist)
            {
                // Fists hurt but rarely kill: below a fifth of their health they go down instead.
                // People only notice (and gather) once the fight is serious: someone down to half health.
                if ((health - damage) / maxHealth <= 0.5f) CombatEvents.MakeNoise(transform.position, 22f, attacker, AssaultKind.Fist);
                if (health - damage < maxHealth * 0.2f)
                {
                    health = Mathf.Max(1f, maxHealth * 0.2f - 1f);
                    Damaged?.Invoke(damage, attacker, kind, direction);
                    KnockedOut?.Invoke(attacker);
                    return;
                }
                health -= damage;
                Damaged?.Invoke(damage, attacker, kind, direction);
                return;
            }
            health -= damage;
            TownAlarm.Raise(transform.position, 40f);
            CombatEvents.MakeNoise(transform.position, 40f, attacker, kind);
            Damaged?.Invoke(damage, attacker, kind, direction);
            if (health <= 0f)
            {
                Die(point, direction * Mathf.Clamp(damage, 20f, 200f) * 0.12f);
                CombatEvents.ReportKill(attacker, gameObject, transform.position);
            }
        }

        private void Die(Vector3 point, Vector3 impulse)
        {
            dead = true;
            var agent = GetComponent<NavMeshAgent>(); if (agent != null) agent.enabled = false;
            var npc = GetComponent<NpcAgent>(); if (npc != null) npc.enabled = false;
            var talk = GetComponent<StoryCharacter>(); if (talk != null) talk.enabled = false;
            var look = GetComponentInChildren<NpcLook>(); if (look != null) look.enabled = false;
            var fight = GetComponent<NpcCombat>(); if (fight != null) fight.OnDeath();
            foreach (Collider c in GetComponents<Collider>()) c.enabled = false;
            var lod = GetComponentInChildren<LODGroup>(); if (lod != null) lod.enabled = false;
            if (anim != null) RuntimeRagdoll.Activate(anim, point, impulse);
            Died?.Invoke(this);
            StartCoroutine(BloodPool());
        }

        private IEnumerator BloodPool()
        {
            yield return new WaitForSeconds(1.2f);
            Transform hips = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Hips) : transform;
            if (hips == null || !Physics.Raycast(hips.position + Vector3.up * 0.3f, Vector3.down, out RaycastHit g, 2f, ~(1 << 2), QueryTriggerInteraction.Ignore)) yield break;
            var pool = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(pool.GetComponent<Collider>());
            pool.name = "Blood_Pool";
            pool.GetComponent<Renderer>().sharedMaterial = WeaponEffects.Instance.BloodMaterial;
            pool.transform.SetPositionAndRotation(g.point + g.normal * 0.008f, Quaternion.LookRotation(-g.normal) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
            for (float t = 0f; t < 12f; t += Time.deltaTime)
            {
                float s = Mathf.Lerp(0.2f, 1.4f, Mathf.Sqrt(t / 12f));
                pool.transform.localScale = new Vector3(s, s * 0.8f, 1f);
                yield return null;
            }
        }
    }

    /// <summary>Turns an animated humanoid into a physics body (built from its bones at the moment of death).</summary>
    public static class RuntimeRagdoll
    {
        private struct Part { public HumanBodyBones bone, parent, child; public float mass, radius; public bool box; }

        private static readonly Part[] Parts =
        {
            new Part { bone = HumanBodyBones.Hips, parent = HumanBodyBones.LastBone, child = HumanBodyBones.Spine, mass = 12f, radius = 0.15f, box = true },
            new Part { bone = HumanBodyBones.Chest, parent = HumanBodyBones.Hips, child = HumanBodyBones.Neck, mass = 12f, radius = 0.16f, box = true },
            new Part { bone = HumanBodyBones.Head, parent = HumanBodyBones.Chest, child = HumanBodyBones.LastBone, mass = 5f, radius = 0.11f },
            new Part { bone = HumanBodyBones.LeftUpperArm, parent = HumanBodyBones.Chest, child = HumanBodyBones.LeftLowerArm, mass = 2.5f, radius = 0.055f },
            new Part { bone = HumanBodyBones.LeftLowerArm, parent = HumanBodyBones.LeftUpperArm, child = HumanBodyBones.LeftHand, mass = 2f, radius = 0.045f },
            new Part { bone = HumanBodyBones.RightUpperArm, parent = HumanBodyBones.Chest, child = HumanBodyBones.RightLowerArm, mass = 2.5f, radius = 0.055f },
            new Part { bone = HumanBodyBones.RightLowerArm, parent = HumanBodyBones.RightUpperArm, child = HumanBodyBones.RightHand, mass = 2f, radius = 0.045f },
            new Part { bone = HumanBodyBones.LeftUpperLeg, parent = HumanBodyBones.Hips, child = HumanBodyBones.LeftLowerLeg, mass = 7f, radius = 0.08f },
            new Part { bone = HumanBodyBones.LeftLowerLeg, parent = HumanBodyBones.LeftUpperLeg, child = HumanBodyBones.LeftFoot, mass = 4f, radius = 0.06f },
            new Part { bone = HumanBodyBones.RightUpperLeg, parent = HumanBodyBones.Hips, child = HumanBodyBones.RightLowerLeg, mass = 7f, radius = 0.08f },
            new Part { bone = HumanBodyBones.RightLowerLeg, parent = HumanBodyBones.RightUpperLeg, child = HumanBodyBones.RightFoot, mass = 4f, radius = 0.06f },
        };

        public static void Activate(Animator anim, Vector3 hitPoint, Vector3 impulse)
        {
            if (!anim.isHuman) { anim.enabled = false; return; }
            var bodies = new System.Collections.Generic.Dictionary<HumanBodyBones, Rigidbody>();
            foreach (Part p in Parts)
            {
                Transform t = anim.GetBoneTransform(p.bone);
                if (t == null && p.bone == HumanBodyBones.Chest) t = anim.GetBoneTransform(HumanBodyBones.Spine);
                if (t == null) continue;
                Transform child = p.child != HumanBodyBones.LastBone ? anim.GetBoneTransform(p.child) : null;
                Vector3 end = child != null ? child.position : t.position + t.up * p.radius * 2f;
                Vector3 local = t.InverseTransformPoint(end);
                float len = local.magnitude;
                if (p.box)
                {
                    var b = t.gameObject.AddComponent<BoxCollider>();
                    b.center = local * 0.5f;
                    Vector3 s = Abs(local) + Vector3.one * p.radius * 2f;
                    b.size = new Vector3(Mathf.Max(s.x, 0.25f), Mathf.Max(s.y, 0.12f), Mathf.Max(s.z, 0.18f));
                }
                else if (p.bone == HumanBodyBones.Head)
                {
                    var sc = t.gameObject.AddComponent<SphereCollider>();
                    sc.radius = p.radius; sc.center = t.InverseTransformDirection(Vector3.up) * p.radius * 0.8f;
                }
                else
                {
                    var c = t.gameObject.AddComponent<CapsuleCollider>();
                    Vector3 a = Abs(local);
                    c.direction = a.x > a.y && a.x > a.z ? 0 : a.y > a.z ? 1 : 2;
                    c.center = local * 0.5f;
                    c.height = len + p.radius * 2f;
                    c.radius = p.radius;
                }
                var rb = t.gameObject.AddComponent<Rigidbody>();
                rb.mass = p.mass;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                bodies[p.bone] = rb;
                if (p.parent != HumanBodyBones.LastBone && bodies.TryGetValue(p.parent, out Rigidbody parent))
                {
                    var j = t.gameObject.AddComponent<CharacterJoint>();
                    j.connectedBody = parent;
                    j.enablePreprocessing = false;
                    j.lowTwistLimit = new SoftJointLimit { limit = -30f };
                    j.highTwistLimit = new SoftJointLimit { limit = 40f };
                    j.swing1Limit = new SoftJointLimit { limit = p.bone == HumanBodyBones.Head ? 30f : 50f };
                    j.swing2Limit = new SoftJointLimit { limit = 30f };
                }
            }
            anim.enabled = false;
            Rigidbody closest = null; float best = float.MaxValue;
            foreach (Rigidbody rb in bodies.Values)
            {
                float d = (rb.worldCenterOfMass - hitPoint).sqrMagnitude;
                if (d < best) { best = d; closest = rb; }
            }
            if (closest != null) closest.AddForceAtPosition(impulse * 6f, hitPoint, ForceMode.Impulse);
        }

        private static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
    }
}

using System.Collections;
using UnityEngine;
using KivuVita.Weapons;

namespace KivuVita.Combat
{
    /// <summary>
    /// An NPC's weapon: the model in the hands (posed like Lwano's), aiming, firing with the same effects and
    /// damage as the player's guns, and the machete swing. Ammo never runs out for NPCs, but they reload.
    /// </summary>
    public class NpcArms : MonoBehaviour, IWeaponHands
    {
        [SerializeField] private WeaponDefinition weapon;
        [Tooltip("Shown at the hip until a fight starts.")]
        [SerializeField] private bool drawn;

        private Animator anim;
        private AudioSource audioSrc;
        private GameObject model;
        private Transform muzzle, gripR, gripL, eject;
        private Quaternion modelRotFix = Quaternion.identity;
        private Vector3 gripLocal;
        private float buttDistance = 0.35f;
        private int inMag;
        private float nextShot, reloadEnd, swing, readyBlend;
        private Vector3 aimPoint;
        private bool aiming;

        private static readonly int WeaponTypeId = Animator.StringToHash("WeaponType"), AimId = Animator.StringToHash("Aim"),
            MeleeId = Animator.StringToHash("Melee"), ReloadId = Animator.StringToHash("Reload"), MoveXId = Animator.StringToHash("MoveX"),
            MoveZId = Animator.StringToHash("MoveZ");

        public WeaponDefinition Current => drawn ? weapon : null;
        public WeaponDefinition Weapon => weapon;
        public bool HasGun => weapon != null && !weapon.IsMelee;
        public bool HasBlade => weapon != null && weapon.IsMelee;
        public Transform GripRight => model != null && drawn ? gripR : null;
        public Transform GripLeft => model != null && drawn && Time.time >= reloadEnd ? gripL : null;
        public bool IsAiming => aiming;
        public Vector3 LookPoint => aimPoint;
        public bool Reloading => Time.time < reloadEnd;
        public bool Drawn => drawn;

        public void Arm(WeaponDefinition w)
        {
            weapon = w;
            if (anim != null) Build();
        }

        private void Start()
        {
            anim = GetComponentInChildren<Animator>();
            audioSrc = KivuVita.Audio.QuietSource.Add(gameObject); audioSrc.playOnAwake = false;
            audioSrc.spatialBlend = 1f; audioSrc.minDistance = 4f; audioSrc.maxDistance = 120f;
            audioSrc.rolloffMode = AudioRolloffMode.Linear; audioSrc.playOnAwake = false;
            if (anim != null && anim.GetComponent<WeaponIK>() == null) anim.gameObject.AddComponent<WeaponIK>().Bind(this);
            Build();
        }

        public void Draw(bool on)
        {
            drawn = on && weapon != null;
            if (model != null) model.SetActive(drawn || (weapon != null && weapon.IsMelee));
            if (!drawn) aiming = false;
        }

        public void AimAt(Vector3 point, bool aim)
        {
            aimPoint = point;
            aiming = aim && drawn && HasGun;
        }

        // ------------------------------------------------------------------ model

        private void Build()
        {
            if (model != null) Destroy(model);
            model = null;
            if (weapon == null || weapon.model == null) return;
            model = Instantiate(weapon.model, transform);
            model.name = "Held_" + weapon.id;
            foreach (Collider c in model.GetComponentsInChildren<Collider>()) Destroy(c);
            foreach (Rigidbody r in model.GetComponentsInChildren<Rigidbody>()) Destroy(r);
            model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            muzzle = Find("Muzzle"); gripR = Find("Grip_R"); gripL = Find("Grip_L"); eject = Find("Eject");
            if (gripR == null) gripR = model.transform;
            gripLocal = model.transform.InverseTransformPoint(gripR.position);
            Vector3 fwd = muzzle != null ? model.transform.InverseTransformPoint(muzzle.position) - gripLocal : Vector3.forward;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            modelRotFix = Quaternion.Inverse(Quaternion.LookRotation(fwd.normalized, Vector3.up));
            float rear = 0f; Vector3 f = fwd.normalized;
            foreach (MeshFilter mf in model.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                Bounds b = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    rear = Mathf.Min(rear, Vector3.Dot(model.transform.InverseTransformPoint(mf.transform.TransformPoint(c)) - gripLocal, f));
                }
            }
            buttDistance = Mathf.Clamp(-rear, 0.05f, 0.7f);
            inMag = weapon.magazineSize;
            Draw(drawn);
        }

        private Transform Find(string name)
        {
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
                if (t.name == name || t.name.EndsWith("." + name) || t.name.StartsWith(name + ".")) return t;
            return null;
        }

        private void LateUpdate()
        {
            if (anim == null || anim.runtimeAnimatorController == null) return;
            float dt = Time.deltaTime;
            int type = !drawn || weapon == null ? 0 : weapon.kind == WeaponKind.Pistol ? 2 : weapon.IsMelee ? 3 : 1;
            anim.SetInteger(WeaponTypeId, type);
            anim.SetBool(AimId, aiming);
            var agent = GetComponent<UnityEngine.AI.NavMeshAgent>();
            Vector3 v = agent != null && agent.enabled ? agent.velocity : Vector3.zero;
            Vector3 local = transform.InverseTransformDirection(new Vector3(v.x, 0f, v.z));
            anim.SetFloat(MoveXId, local.x, 0.12f, dt);
            anim.SetFloat(MoveZId, local.z, 0.12f, dt);
            swing = Mathf.MoveTowards(swing, 0f, dt * 3.5f);
            Pose(dt);
        }

        private void Pose(float dt)
        {
            if (model == null || !model.activeSelf) return;
            Transform chest = anim.GetBoneTransform(HumanBodyBones.UpperChest) ?? anim.GetBoneTransform(HumanBodyBones.Chest);
            Transform shoulder = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
            Transform hips = anim.GetBoneTransform(HumanBodyBones.Hips);
            if (chest == null || shoulder == null) return;
            Quaternion body = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            if (!drawn)
            {
                // A machete hangs at the left hip, blade down.
                Vector3 at = (hips != null ? hips.position : transform.position + Vector3.up) + body * new Vector3(-0.2f, -0.05f, 0.02f);
                Quaternion r = body * Quaternion.Euler(95f, 0f, 0f) * modelRotFix;
                model.transform.SetPositionAndRotation(at - r * gripLocal, r);
                return;
            }
            Vector3 aimDir = aimPoint - chest.position;
            if (aimDir.sqrMagnitude < 0.01f) aimDir = transform.forward;
            Quaternion aimRot = Quaternion.LookRotation(aimDir.normalized);
            readyBlend = Mathf.MoveTowards(readyBlend, aiming ? 1f : 0f, dt * 5f);
            Quaternion hold; Vector3 grip;
            if (weapon.IsMelee)
            {
                hold = body * Quaternion.Euler(70f - swing * 140f, swing * 50f, 0f);
                grip = shoulder.position + body * new Vector3(0.12f, -0.5f + swing * 0.35f, 0.18f + swing * 0.3f);
            }
            else
            {
                hold = Quaternion.Slerp(body * Quaternion.Euler(28f, -25f, 0f), aimRot, readyBlend);
                Vector3 pocket = shoulder.position - transform.right * 0.06f + Vector3.down * 0.06f + transform.forward * 0.03f;
                if (weapon.kind == WeaponKind.Pistol)
                    grip = chest.position + hold * new Vector3(0.1f, 0.06f, 0.4f) + Vector3.down * (1f - readyBlend) * 0.25f;
                else
                    grip = pocket + hold * Vector3.forward * (buttDistance - 0.02f);
            }
            Quaternion rot = hold * modelRotFix;
            model.transform.SetPositionAndRotation(grip - rot * gripLocal, rot);
        }

        // ------------------------------------------------------------------ attacking

        public bool CanFire => drawn && weapon != null && Time.time >= nextShot && Time.time >= reloadEnd;

        /// <summary>Fire one shot (or burst) at a point. Accuracy gets worse with distance, movement and darkness.</summary>
        public void Fire(Vector3 target, float skill)
        {
            if (!CanFire || !HasGun) return;
            if (inMag <= 0) { StartCoroutine(Reload()); return; }
            inMag--;
            float rpm = weapon.automatic ? Mathf.Min(weapon.roundsPerMinute, 500f) : Mathf.Min(weapon.roundsPerMinute, 70f);
            nextShot = Time.time + 60f / rpm * Random.Range(1f, 1.6f);
            Vector3 origin = muzzle != null ? muzzle.position : transform.position + Vector3.up * 1.45f + transform.forward * 0.5f;
            Vector3 baseDir = (target - origin).normalized;
            float night = World.TimeOfDay.Instance != null ? World.TimeOfDay.Instance.NightAmount : 0f;
            float spread = Mathf.Lerp(7f, 1.5f, skill) * (1f + night * 0.8f);
            WeaponEffects fx = WeaponEffects.Instance;
            for (int p = 0; p < Mathf.Max(1, weapon.pellets); p++)
            {
                Vector3 dir = Spread(baseDir, weapon.pellets > 1 ? Mathf.Max(spread, 4f) : spread);
                Vector3 end = Shoot(origin, dir);
                if (weapon.pellets == 1 && Random.value < 0.3f) fx.Tracer(origin, end);
            }
            fx.MuzzleFlash(muzzle != null ? muzzle : model.transform, weapon.kind);
            if (eject != null) fx.Shell(eject.position, eject.right * 1.6f + Vector3.up * 1.2f, weapon.kind == WeaponKind.Shotgun);
            if (weapon.fireSounds != null && weapon.fireSounds.Length > 0)
            {
                audioSrc.pitch = Random.Range(0.95f, 1.05f);
                audioSrc.PlayOneShot(weapon.fireSounds[Random.Range(0, weapon.fireSounds.Length)], 1.3f);
            }
            CombatEvents.MakeNoise(transform.position, 90f, gameObject, AssaultKind.Gun);
            NPC.TownAlarm.Raise(transform.position, 60f);
        }

        private Vector3 Shoot(Vector3 origin, Vector3 dir)
        {
            RaycastHit[] hits = Physics.RaycastAll(origin, dir, weapon.range, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (RaycastHit h in hits)
            {
                if (h.collider.transform.IsChildOf(transform)) continue;
                IDamageable target = h.collider.GetComponentInParent<IDamageable>();
                float falloff = Mathf.Lerp(1f, 0.55f, h.distance / weapon.range);
                CombatEvents.Deal(target, weapon.damage * falloff, h.point, dir, h.collider, gameObject, AssaultKind.Gun);
                if (h.rigidbody != null) h.rigidbody.AddForceAtPosition(dir * weapon.damage * 0.6f, h.point, ForceMode.Impulse);
                WeaponEffects.Instance.Impact(h, dir, target != null && target.IsFlesh);
                return h.point;
            }
            return origin + dir * weapon.range;
        }

        private IEnumerator Reload()
        {
            reloadEnd = Time.time + weapon.reloadTime * 1.2f;
            if (anim != null) anim.SetTrigger(ReloadId);
            if (weapon.reloadSound != null) audioSrc.PlayOneShot(weapon.reloadSound, 0.8f);
            yield return new WaitForSeconds(weapon.reloadTime * 1.2f);
            inMag = weapon.magazineSize;
        }

        /// <summary>Machete swing at whoever is in front (within reach).</summary>
        public void Swing(Transform victim)
        {
            if (!CanFire || !HasBlade) return;
            nextShot = Time.time + Mathf.Max(0.9f, 60f / weapon.roundsPerMinute) * Random.Range(1f, 1.5f);
            StartCoroutine(SwingRoutine(victim));
        }

        private IEnumerator SwingRoutine(Transform victim)
        {
            swing = 1f;
            if (anim != null) anim.SetTrigger(MeleeId);
            if (weapon.fireSounds != null && weapon.fireSounds.Length > 0) audioSrc.PlayOneShot(weapon.fireSounds[Random.Range(0, weapon.fireSounds.Length)], 0.9f);
            yield return new WaitForSeconds(0.25f);
            if (victim == null) yield break;
            Vector3 to = victim.position - transform.position; to.y = 0f;
            if (to.magnitude > 1.8f || Vector3.Angle(transform.forward, to) > 60f) yield break;   // dodged or out of reach
            IDamageable target = victim.GetComponentInParent<IDamageable>();
            Vector3 point = victim.position + Vector3.up * 1.3f;
            CombatEvents.Deal(target, weapon.damage, point, to.normalized, null, gameObject, AssaultKind.Blade);
            if (weapon.hitSounds != null && weapon.hitSounds.Length > 0) audioSrc.PlayOneShot(weapon.hitSounds[Random.Range(0, weapon.hitSounds.Length)], 1f);
        }

        private static Vector3 Spread(Vector3 dir, float degrees)
        {
            Vector2 r = Random.insideUnitCircle * Mathf.Tan(degrees * 0.5f * Mathf.Deg2Rad);
            return (Quaternion.LookRotation(dir) * new Vector3(r.x, r.y, 1f)).normalized;
        }
    }
}

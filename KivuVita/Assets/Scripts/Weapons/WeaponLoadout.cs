using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using KivuVita.Audio;
using KivuVita.Cameras;
using KivuVita.Items;
using KivuVita.NPC;
using KivuVita.Player;
using KivuVita.UI;

namespace KivuVita.Weapons
{
    [Serializable]
    public class WeaponSlot
    {
        public WeaponDefinition def;
        public int inMag;
        public bool IsEmpty => def == null;
    }

    /// <summary>
    /// Lwano's weapons: one slot per tier (1 heavy, 2 assault, 3 rifle/shotgun, 4 handgun, 5 melee), five at most.
    /// 1-5 = take out that tier (again = put away), mouse wheel = next, H = put away, G = drop.
    /// Left mouse = fire, right mouse = aim, R = reload from the ammo in the inventory (it runs out).
    /// Gamepad: RT fire, LT aim, Y reload, d-pad left = next weapon.
    /// </summary>
    public class WeaponLoadout : MonoBehaviour, IWeaponHands
    {
        public const int Tiers = 5;

        [SerializeField] private PlayerInputReader input;
        [SerializeField] private float gunshotAlarmRadius = 90f;
        [SerializeField] private bool devKeys = true;

        private readonly WeaponSlot[] slots = new WeaponSlot[Tiers];
        private int current = -1;
        private CameraModeController cam;
        private PlayerMotor motor;
        private KivuVita.Items.Inventory inventory;
        private Animator anim;
        private AudioSource audioSrc;

        private GameObject model;
        private Transform muzzle, gripR, gripL, magPoint, eject;
        private Quaternion modelRotFix = Quaternion.identity;
        private Vector3 gripLocal;
        private float buttDistance = 0.4f;   // grip to the back of the stock, along the barrel

        private bool aiming, reloading;
        private Vector3 lastPos;
        private KivuVita.Survival.Health health;
        private static readonly int WeaponTypeId = Animator.StringToHash("WeaponType"), MoveXId = Animator.StringToHash("MoveX"),
            MoveZId = Animator.StringToHash("MoveZ"), AimId = Animator.StringToHash("Aim"), ReloadId = Animator.StringToHash("Reload"),
            MeleeId = Animator.StringToHash("Melee"), ReloadSpeedId = Animator.StringToHash("ReloadSpeed"), DeadId = Animator.StringToHash("Dead");
        private float reloadClipLength = 2.6f;
        private float nextShot, lastShot = -99f, reloadStart, reloadEnd, switchEnd, readyBlend, kick, swing, bloom, lastAlarm = -99f;

        public event Action Changed;
        public WeaponSlot Slot(int tierIndex) => slots[tierIndex];
        public int CurrentIndex => current;
        public WeaponDefinition Current => current >= 0 ? slots[current].def : null;
        public int CurrentMag => current >= 0 ? slots[current].inMag : 0;
        public bool IsAiming => aiming;
        public bool IsReloading => reloading;
        public float ReloadProgress => reloading ? Mathf.InverseLerp(reloadStart, reloadEnd, Time.time) : 0f;
        public float CurrentSpread { get; private set; }
        public Transform GripRight => model != null ? gripR : null;
        public Transform GripLeft => model != null && !reloading ? gripL : (model != null ? magPoint : null);
        public Vector3 AimTarget { get; private set; }
        public Vector3 LookPoint
        {
            get
            {
                Camera c = Camera.main;
                return c != null ? c.transform.position + c.transform.forward * 20f : transform.position + transform.forward * 20f + Vector3.up * 1.5f;
            }
        }

        private void Awake()
        {
            for (int i = 0; i < Tiers; i++) slots[i] = new WeaponSlot();
            if (input == null) input = GetComponent<PlayerInputReader>();
            motor = GetComponent<PlayerMotor>();
            inventory = GetComponent<KivuVita.Items.Inventory>();
            if (inventory == null) inventory = FindFirstObjectByType<KivuVita.Items.Inventory>();
            audioSrc = KivuVita.Audio.QuietSource.Add(gameObject); audioSrc.playOnAwake = false;
            audioSrc.spatialBlend = 0.1f;
            audioSrc.playOnAwake = false;
            audioSrc.priority = 0;
            gameObject.AddComponent<WeaponHUD>().Bind(this);
        }

        private void Start()
        {
            cam = FindFirstObjectByType<CameraModeController>();
            anim = GetComponentInChildren<Animator>();
            if (anim != null && anim.GetComponent<WeaponIK>() == null) anim.gameObject.AddComponent<WeaponIK>().Bind(this);
            health = GetComponent<KivuVita.Survival.Health>();
            lastPos = transform.position;
            if (anim != null && anim.runtimeAnimatorController != null)
                foreach (AnimationClip c in anim.runtimeAnimatorController.animationClips)
                    if (c.name == "Reloading") reloadClipLength = c.length;
        }

        public int Reserve(WeaponDefinition d) => d == null || !d.UsesAmmo || inventory == null ? 0 : inventory.CountOf(d.ammoItemId);

        // ------------------------------------------------------------------ per frame

        private void Update()
        {
            // Driving: the gun is put away (not floating through the car roof).
            bool inCar = KivuVita.Vehicles.CarController.Driving != null;
            if (model != null && model.activeSelf == inCar) model.SetActive(!inCar);
            if (inCar) return;
            float dt = Time.deltaTime;
            bool gameplay = input != null && input.GameplayEnabled;
            Keyboard k = Keyboard.current; Mouse m = Mouse.current; Gamepad g = Gamepad.current;

            if (gameplay && k != null)
            {
                for (int i = 0; i < Tiers; i++)
                    if (k[Key.Digit1 + i].wasPressedThisFrame) { if (i == current) Holster(); else Select(i); }
                if (k.hKey.wasPressedThisFrame) Holster();
                if (k.gKey.wasPressedThisFrame) DropCurrent();
                if (k.rKey.wasPressedThisFrame) StartReload();
                if (devKeys && k.f11Key.wasPressedThisFrame) GiveEverything();
            }
            if (gameplay && m != null)
            {
                float wheel = m.scroll.ReadValue().y;
                if (wheel > 0.1f) Cycle(-1); else if (wheel < -0.1f) Cycle(1);
            }
            if (gameplay && g != null)
            {
                if (g.dpad.left.wasPressedThisFrame) Cycle(1);
                if (g.buttonNorth.wasPressedThisFrame) StartReload();
            }

            WeaponDefinition w = Current;
            bool sprinting = motor != null && motor.IsSprinting && motor.HorizontalSpeed > 2.5f;
            aiming = gameplay && w != null && !w.IsMelee && !sprinting &&
                     ((m != null && m.rightButton.isPressed) || (g != null && g.leftTrigger.isPressed));
            if (cam != null)
            {
                cam.AimAmount = Mathf.MoveTowards(cam.AimAmount, aiming ? 1f : 0f, dt * 6f);
                if (w != null) cam.AimFieldOfView = w.aimFieldOfView;
            }
            if (motor != null) motor.StrafeMode = w != null && !sprinting;

            if (reloading && Time.time >= reloadEnd) FinishReload();

            bool held = gameplay && ((m != null && m.leftButton.isPressed) || (g != null && g.rightTrigger.isPressed));
            bool pressed = gameplay && ((m != null && m.leftButton.wasPressedThisFrame) || (g != null && g.rightTrigger.wasPressedThisFrame));
            if (w != null && !reloading && Time.time >= switchEnd && !sprinting && (w.automatic ? held : pressed)) TryFire();

            bloom = Mathf.MoveTowards(bloom, 0f, dt * 4f);
            if (w != null)
            {
                float move = motor != null ? Mathf.Clamp01(motor.HorizontalSpeed / 4f) : 0f;
                CurrentSpread = Mathf.Lerp(w.hipSpread, w.aimSpread, cam != null ? cam.AimAmount : 0f) * (1f + move * 1.2f) + bloom;
            }
            kick = Mathf.MoveTowards(kick, 0f, dt * 0.6f);
            Animate(dt);
            swing = Mathf.MoveTowards(swing, 0f, dt * 3.5f);
            PoseWeapon(dt, sprinting);
        }

        // ------------------------------------------------------------------ body animation

        /// <summary>What Lwano holds, which way he moves relative to where he faces, aiming and death.</summary>
        private void Animate(float dt)
        {
            if (anim == null || anim.runtimeAnimatorController == null) return;
            WeaponDefinition w = Current;
            int type = w == null ? 0 : w.kind == WeaponKind.Pistol ? 2 : w.IsMelee ? 3 : 1;
            Vector3 v = dt > 0f ? (transform.position - lastPos) / dt : Vector3.zero;
            lastPos = transform.position;
            Vector3 local = transform.InverseTransformDirection(new Vector3(v.x, 0f, v.z));
            anim.SetInteger(WeaponTypeId, type);
            anim.SetFloat(MoveXId, local.x, 0.12f, dt);
            anim.SetFloat(MoveZId, local.z, 0.12f, dt);
            anim.SetBool(AimId, aiming || (w != null && !w.IsMelee && Time.time - lastShot < 0.6f));
            if (health != null && health.IsDead) anim.SetBool(DeadId, true);
        }

        // ------------------------------------------------------------------ holding

        private Vector3 AimDirection() => cam != null ? cam.transform.forward : transform.forward;

        private void PoseWeapon(float dt, bool sprinting)
        {
            if (model == null || anim == null) return;
            WeaponDefinition w = Current;
            Transform chest = anim.GetBoneTransform(HumanBodyBones.UpperChest) ?? anim.GetBoneTransform(HumanBodyBones.Chest);
            Transform shoulder = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
            if (chest == null || shoulder == null) return;

            Quaternion aimRot = Quaternion.LookRotation(AimDirection());
            bool ready = aiming || Time.time - lastShot < 1.2f;
            readyBlend = Mathf.MoveTowards(readyBlend, ready ? 1f : 0f, dt * 5f);
            Quaternion body = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            Quaternion hold;
            Vector3 grip;
            if (w.IsMelee)
            {
                hold = body * Quaternion.Euler(70f - swing * 140f, swing * 50f, 0f);
                grip = shoulder.position + body * new Vector3(0.12f, -0.5f + swing * 0.35f, 0.18f + swing * 0.3f);
            }
            else if (sprinting)
            {
                hold = body * Quaternion.Euler(30f, -45f, 0f);
                grip = shoulder.position + body * new Vector3(-0.05f, -0.22f, 0.15f);
            }
            else
            {
                hold = Quaternion.Slerp(aimRot * Quaternion.Euler(28f, -25f, 0f), aimRot, readyBlend);
                // The shoulder pocket: just inside and below the right shoulder joint.
                Vector3 pocket = shoulder.position - transform.right * 0.06f + Vector3.down * 0.06f + transform.forward * 0.03f;
                if (w.kind == WeaponKind.Pistol)
                    grip = chest.position + hold * new Vector3(0.1f, 0.06f, 0.4f) + Vector3.down * (1f - readyBlend) * 0.18f;
                else if (w.kind == WeaponKind.Launcher)
                    grip = pocket + Vector3.up * 0.1f + hold * new Vector3(0f, -0.11f, 0.12f);     // tube over the shoulder
                else
                    grip = pocket + hold * Vector3.forward * (buttDistance - 0.02f);                  // butt in the shoulder
            }
            if (Time.time < switchEnd) grip += Vector3.down * (switchEnd - Time.time) * 0.8f;
            grip -= hold * Vector3.forward * kick;
            Quaternion rot = hold * modelRotFix;
            model.transform.SetPositionAndRotation(grip - rot * gripLocal, rot);
        }

        // ------------------------------------------------------------------ selecting

        public void Select(int i)
        {
            if (i < 0 || i >= Tiers) return;
            if (slots[i].IsEmpty) { HudMessages.Show("msg.no_weapon_tier." + (i + 1)); return; }
            CancelReload();
            current = i;
            BuildModel(slots[i].def);
            switchEnd = Time.time + 0.45f;
            GameSounds.PickupSound();
            Changed?.Invoke();
        }

        public void Holster()
        {
            CancelReload();
            current = -1;
            if (model != null) Destroy(model);
            model = null;
            if (motor != null) motor.StrafeMode = false;
            if (cam != null) cam.AimAmount = 0f;
            Changed?.Invoke();
        }

        private void Cycle(int dir)
        {
            for (int n = 1; n <= Tiers; n++)
            {
                int i = ((current < 0 ? (dir > 0 ? -1 : 0) : current) + dir * n + Tiers * 2) % Tiers;
                if (!slots[i].IsEmpty) { if (i != current) Select(i); return; }
            }
        }

        private void BuildModel(WeaponDefinition w)
        {
            if (model != null) Destroy(model);
            model = null; muzzle = gripR = gripL = magPoint = eject = null;
            if (w.model == null) return;
            model = Instantiate(w.model);
            model.name = "Held_" + w.id;
            foreach (Collider c in model.GetComponentsInChildren<Collider>()) Destroy(c);
            foreach (Rigidbody r in model.GetComponentsInChildren<Rigidbody>()) Destroy(r);
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            muzzle = Find(model.transform, "Muzzle"); gripR = Find(model.transform, "Grip_R"); gripL = Find(model.transform, "Grip_L");
            magPoint = Find(model.transform, "Mag"); eject = Find(model.transform, "Eject");
            if (gripR == null) gripR = model.transform;
            gripLocal = model.transform.InverseTransformPoint(gripR.position);
            Vector3 fwd = muzzle != null ? model.transform.InverseTransformPoint(muzzle.position) - gripLocal : Vector3.forward;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            modelRotFix = Quaternion.Inverse(Quaternion.LookRotation(fwd.normalized, Vector3.up));
            // How far the stock reaches behind the grip: that part goes into Lwano's shoulder.
            Vector3 f = fwd.normalized;
            float rear = 0f;
            foreach (MeshFilter mf in model.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                Bounds b = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 p = model.transform.InverseTransformPoint(mf.transform.TransformPoint(c));
                    rear = Mathf.Min(rear, Vector3.Dot(p - gripLocal, f));
                }
            }
            buttDistance = Mathf.Clamp(-rear, 0.05f, 0.7f);
        }

        private static Transform Find(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name || t.name.EndsWith("." + name) || t.name.StartsWith(name + ".")) return t;
            return null;
        }

        // ------------------------------------------------------------------ firing

        private void TryFire()
        {
            WeaponSlot s = slots[current];
            WeaponDefinition w = s.def;
            if (Time.time < nextShot) return;
            if (w.IsMelee) { nextShot = Time.time + 60f / w.roundsPerMinute; StartCoroutine(Melee(w)); return; }
            if (s.inMag <= 0)
            {
                nextShot = Time.time + 0.35f;
                if (w.emptySound != null) audioSrc.PlayOneShot(w.emptySound, 0.8f);
                if (Reserve(w) > 0) StartReload(); else HudMessages.Show("msg.no_ammo");
                return;
            }

            s.inMag--;
            nextShot = Time.time + 60f / w.roundsPerMinute;
            lastShot = Time.time;
            Vector3 origin = muzzle != null ? muzzle.position : AimDirection() + transform.position + Vector3.up * 1.5f;
            Vector3 target = AimPoint(w.range);
            AimTarget = target;
            Vector3 baseDir = (target - origin).normalized;
            if (Vector3.Dot(baseDir, AimDirection()) < 0.3f) baseDir = AimDirection();   // muzzle behind a wall corner

            WeaponEffects fx = WeaponEffects.Instance;
            if (w.kind == WeaponKind.Launcher) fx.FireRocket(origin, baseDir, w, transform);
            else
            {
                float each = w.damage;
                for (int p = 0; p < Mathf.Max(1, w.pellets); p++)
                {
                    Vector3 dir = Spread(baseDir, w.pellets > 1 ? Mathf.Max(CurrentSpread, 4f) : CurrentSpread);
                    Vector3 end = Shoot(origin, dir, w, each);
                    if (w.pellets == 1 && (w.kind == WeaponKind.MachineGun || UnityEngine.Random.value < 0.35f)) fx.Tracer(origin, end);
                }
            }
            fx.MuzzleFlash(muzzle != null ? muzzle : model.transform, w.kind);
            if (eject != null && w.kind != WeaponKind.Launcher) fx.Shell(eject.position, eject.right * 1.6f + Vector3.up * 1.2f, w.kind == WeaponKind.Shotgun);

            float r = w.recoil * (aiming ? 0.55f : 1f) * UnityEngine.Random.Range(0.8f, 1.2f);
            if (cam != null)
            {
                cam.AddRecoil(r, UnityEngine.Random.Range(-0.35f, 0.35f) * w.recoil);
                if (w.kind == WeaponKind.MachineGun || w.kind == WeaponKind.Launcher || w.kind == WeaponKind.Shotgun) cam.AddShake(w.kind == WeaponKind.Launcher ? 0.6f : 0.15f);
            }
            kick = Mathf.Min(0.09f, kick + 0.035f * w.recoil);
            bloom = Mathf.Min(6f, bloom + 0.6f * w.recoil);

            if (w.fireSounds != null && w.fireSounds.Length > 0)
            {
                audioSrc.pitch = UnityEngine.Random.Range(0.95f, 1.05f);
                audioSrc.PlayOneShot(w.fireSounds[UnityEngine.Random.Range(0, w.fireSounds.Length)], 1.6f);
            }
            if (w.tailSound != null) StartCoroutine(Tail(w.tailSound));
            KivuVita.Combat.CombatEvents.MakeNoise(transform.position, gunshotAlarmRadius, gameObject, KivuVita.Combat.AssaultKind.Gun);
            if (Time.time - lastAlarm > 4f)
            {
                lastAlarm = Time.time;
                TownAlarm.Raise(transform.position, gunshotAlarmRadius);
            }
            Changed?.Invoke();
        }

        private IEnumerator Tail(AudioClip clip)
        {
            yield return new WaitForSeconds(0.12f);
            AudioSource.PlayClipAtPoint(clip, transform.position + Vector3.up * 2f, 0.55f);
        }

        /// <summary>What the centre of the screen points at (so bullets go where the crosshair is).</summary>
        private Vector3 AimPoint(float range)
        {
            Camera c = cam != null ? cam.GetComponent<Camera>() : Camera.main;
            Ray ray = c != null ? c.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f)) : new Ray(transform.position + Vector3.up * 1.5f, transform.forward);
            float best = range; Vector3 point = ray.GetPoint(range);
            foreach (RaycastHit h in Physics.RaycastAll(ray, range, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider.transform.IsChildOf(transform) || h.distance >= best) continue;
                if (Vector3.Dot(h.point - transform.position, ray.direction) < 0.5f) continue;   // things behind Lwano
                best = h.distance; point = h.point;
            }
            return point;
        }

        private static Vector3 Spread(Vector3 dir, float degrees)
        {
            Vector2 r = UnityEngine.Random.insideUnitCircle * Mathf.Tan(degrees * 0.5f * Mathf.Deg2Rad);
            Quaternion q = Quaternion.LookRotation(dir);
            return (q * new Vector3(r.x, r.y, 1f)).normalized;
        }

        /// <summary>One bullet: hurts what it hits, pushes loose objects, leaves the right mark.</summary>
        private Vector3 Shoot(Vector3 origin, Vector3 dir, WeaponDefinition w, float damage)
        {
            RaycastHit[] hits = Physics.RaycastAll(origin, dir, w.range, ~0, QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (RaycastHit h in hits)
            {
                if (h.collider.transform.IsChildOf(transform)) continue;
                IDamageable target = h.collider.GetComponentInParent<IDamageable>();
                float falloff = Mathf.Lerp(1f, 0.55f, h.distance / w.range);
                KivuVita.Combat.CombatEvents.Deal(target, damage * falloff, h.point, dir, h.collider, gameObject, KivuVita.Combat.AssaultKind.Gun);
                if (h.rigidbody != null) h.rigidbody.AddForceAtPosition(dir * damage * 0.6f, h.point, ForceMode.Impulse);
                WeaponEffects.Instance.Impact(h, dir, target != null && target.IsFlesh);
                return h.point;
            }
            return origin + dir * w.range;
        }

        private IEnumerator Melee(WeaponDefinition w)
        {
            swing = 1f;
            if (anim != null) anim.SetTrigger(MeleeId);
            if (w.fireSounds != null && w.fireSounds.Length > 0) audioSrc.PlayOneShot(w.fireSounds[UnityEngine.Random.Range(0, w.fireSounds.Length)], 0.9f);
            yield return new WaitForSeconds(0.12f);
            Vector3 from = transform.position + Vector3.up * 1.3f;
            Vector3 dir = transform.forward;
            foreach (RaycastHit h in Physics.SphereCastAll(from, 0.35f, dir, 1.5f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider.transform.IsChildOf(transform)) continue;
                IDamageable target = h.collider.GetComponentInParent<IDamageable>();
                if (target == null && h.distance > 1.2f) continue;
                KivuVita.Combat.CombatEvents.Deal(target, w.damage, h.point == Vector3.zero ? from + dir : h.point, dir, h.collider, gameObject, KivuVita.Combat.AssaultKind.Blade);
                if (target != null && target.IsFlesh && w.hitSounds != null && w.hitSounds.Length > 0)
                    audioSrc.PlayOneShot(w.hitSounds[UnityEngine.Random.Range(0, w.hitSounds.Length)], 1f);
                if (h.point != Vector3.zero) WeaponEffects.Instance.Impact(h, dir, target != null && target.IsFlesh, true);
                if (cam != null) cam.AddShake(0.08f);
                break;
            }
        }

        // ------------------------------------------------------------------ reloading

        public void StartReload()
        {
            WeaponDefinition w = Current;
            if (w == null || !w.UsesAmmo || reloading) return;
            WeaponSlot s = slots[current];
            if (s.inMag >= w.magazineSize) return;
            if (Reserve(w) <= 0) { HudMessages.Show("msg.no_ammo"); return; }
            reloading = true;
            reloadStart = Time.time;
            reloadEnd = Time.time + w.reloadTime;
            if (anim != null)
            {
                anim.SetFloat(ReloadSpeedId, reloadClipLength / Mathf.Max(0.3f, w.reloadTime));
                anim.SetTrigger(ReloadId);
            }
            if (w.reloadSound != null) audioSrc.PlayOneShot(w.reloadSound, 0.9f);
            Changed?.Invoke();
        }

        private void FinishReload()
        {
            reloading = false;
            WeaponDefinition w = Current;
            if (w == null) return;
            WeaponSlot s = slots[current];
            int want = w.magazineSize - s.inMag;
            s.inMag += inventory != null ? inventory.RemoveById(w.ammoItemId, want) : 0;
            Changed?.Invoke();
        }

        private void CancelReload()
        {
            if (!reloading) return;
            reloading = false;
            audioSrc.Stop();
        }

        // ------------------------------------------------------------------ picking up and dropping

        /// <summary>Takes a weapon. If Lwano already has one of that tier, the old one is dropped here.</summary>
        public void Pickup(WeaponDefinition w, int inMag, Vector3 dropOldAt)
        {
            if (w == null) return;
            int i = Mathf.Clamp(w.tier, 1, Tiers) - 1;
            if (!slots[i].IsEmpty)
            {
                WeaponPickup.Spawn(slots[i].def, slots[i].inMag, dropOldAt + Vector3.up * 0.3f, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 90f));
                if (current == i) { current = -1; if (model != null) Destroy(model); }
            }
            slots[i].def = w;
            slots[i].inMag = w.UsesAmmo ? (inMag < 0 ? w.magazineSize : inMag) : 0;
            Select(i);
        }

        public void DropCurrent()
        {
            if (current < 0) return;
            int i = current;
            Vector3 at = transform.position + transform.forward * 0.8f + Vector3.up * 0.6f;
            WeaponPickup.Spawn(slots[i].def, slots[i].inMag, at, Quaternion.Euler(0f, transform.eulerAngles.y + 90f, 90f));
            slots[i].def = null; slots[i].inMag = 0;
            Holster();
        }

        /// <summary>Dev: one weapon of each tier and plenty of ammunition.</summary>
        public void GiveEverything()
        {
            foreach (string id in new[] { "pkm", "ak47", "shotgun", "makarov", "machete" })
            {
                var w = Resources.Load<WeaponDefinition>("Weapons/Weapon_" + id);
                if (w == null) continue;
                int i = w.tier - 1;
                slots[i].def = w; slots[i].inMag = w.magazineSize;
                var ammo = w.UsesAmmo ? Resources.Load<ItemDefinition>("Items/Item_" + w.ammoItemId) : null;
                if (ammo != null && inventory != null) inventory.TryAdd(ammo, w.magazineSize * 3);
            }
            Select(1);
        }

        // ------------------------------------------------------------------ saving

        public List<string> SaveIds()
        {
            var l = new List<string>();
            foreach (WeaponSlot s in slots) l.Add(s.IsEmpty ? "" : s.def.id + ":" + s.inMag);
            return l;
        }

        public void LoadIds(List<string> saved, int selected)
        {
            for (int i = 0; i < Tiers; i++) { slots[i].def = null; slots[i].inMag = 0; }
            if (saved != null)
                for (int i = 0; i < saved.Count && i < Tiers; i++)
                {
                    if (string.IsNullOrEmpty(saved[i])) continue;
                    string[] p = saved[i].Split(':');
                    var def = Resources.Load<WeaponDefinition>("Weapons/Weapon_" + p[0]);
                    if (def == null) continue;
                    slots[i].def = def;
                    slots[i].inMag = p.Length > 1 && int.TryParse(p[1], out int m) ? m : def.magazineSize;
                }
            if (selected >= 0 && selected < Tiers && !slots[selected].IsEmpty) Select(selected); else Holster();
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using KivuVita.Cameras;
using KivuVita.Combat;
using KivuVita.NPC;
using KivuVita.Player;
using KivuVita.Weapons;

namespace KivuVita.Vehicles
{
    /// <summary>
    /// A car Lwano can drive. E to get in (look at it), E again to get out.
    /// Keyboard: W/S or arrows = gas/brake-reverse, A/D = steer, Space = handbrake, H = horn, mouse = look around.
    /// Controller: RT = gas, LT = brake/reverse, left stick = steer, A = handbrake, LB = horn, Y = get out, right stick = look.
    /// Arcade physics: four spring rays hold the body up, grip kills sideways slide, so it handles well on dirt roads.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class CarController : MonoBehaviour, IInteractable, IPromptText
    {
        // Static state lives on when the scene reloads (death, failed mission, loading a save): start clean.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void HookStaticReset()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= ResetOnLoad;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += ResetOnLoad;
        }
        private static void ResetOnLoad(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m) => ResetForReload();
        private static void ResetForReload() { Driving = null; }

        [Header("Engine")]
        [SerializeField] private float topSpeed = 22f;          // m/s, about 80 km/h
        [SerializeField] private float reverseSpeed = 6f;
        [SerializeField] private float acceleration = 6.5f;     // m/s²
        [SerializeField] private float brake = 12f;
        [SerializeField] private float steerRate = 70f;         // degrees per second at speed
        [SerializeField] private float grip = 7f;

        [Header("Suspension")]
        [SerializeField] private float rayLength = 0.9f;        // rays start 0.6 m up; rest when the wheels touch the ground
        [SerializeField] private float rideHeight = 0.6f;

        private Rigidbody body;
        private BoxCollider box;
        private Vector3[] corners;
        private bool grounded;
        private float steer, throttle;
        private bool handbrake;

        // Driver
        private GameObject driver;
        private CharacterController driverController;
        private PlayerMotor driverMotor;
        private PlayerInputReader driverInput;
        private CameraModeController cam;
        private readonly List<Renderer> hidden = new List<Renderer>();
        private Transform camRig;
        private float orbit, orbitPitch = 12f, enteredAt;

        // Sound
        private AudioSource engine, horn;

        private static NpcAgent[] npcs = new NpcAgent[0];
        private static float npcsAt = -10f;

        public bool Occupied => driver != null;
        public float SpeedKmh => body != null ? body.linearVelocity.magnitude * 3.6f : 0f;
        public static CarController Driving { get; private set; }

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            body.mass = 1200f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.linearDamping = 0.05f; body.angularDamping = 2f;

            box = GetComponent<BoxCollider>();
            if (box != null)
            {
                // Lift the box off the ground: the spring rays carry the car, so it never snags on bumps.
                float lift = Mathf.Min(0.35f, box.size.y * 0.3f);
                box.center += Vector3.up * lift / 2f; box.size -= Vector3.up * lift;
                var mat = new PhysicsMaterial("Car") { dynamicFriction = 0.2f, staticFriction = 0.2f, frictionCombine = PhysicsMaterialCombine.Minimum };
                box.material = mat;
                Vector3 c = box.center, e = box.size * 0.5f;
                corners = new[]
                {
                    new Vector3(c.x - e.x * 0.8f, 0f, c.z + e.z * 0.7f), new Vector3(c.x + e.x * 0.8f, 0f, c.z + e.z * 0.7f),
                    new Vector3(c.x - e.x * 0.8f, 0f, c.z - e.z * 0.7f), new Vector3(c.x + e.x * 0.8f, 0f, c.z - e.z * 0.7f),
                };
                body.centerOfMass = new Vector3(c.x, 0.45f, c.z);
            }
            else corners = new[] { new Vector3(-0.8f, 0f, 1.4f), new Vector3(0.8f, 0f, 1.4f), new Vector3(-0.8f, 0f, -1.4f), new Vector3(0.8f, 0f, -1.4f) };

            var obs = GetComponent<UnityEngine.AI.NavMeshObstacle>();
            if (obs != null) obs.carveOnlyStationary = true;
            gameObject.isStatic = false;
            foreach (Transform t in GetComponentsInChildren<Transform>()) t.gameObject.isStatic = false;

            engine = KivuVita.Audio.QuietSource.Add(gameObject); engine.playOnAwake = false;
            engine.clip = EngineClip(); engine.loop = true; engine.spatialBlend = 1f; engine.volume = 0f; engine.minDistance = 3f; engine.maxDistance = 60f;
            horn = KivuVita.Audio.QuietSource.Add(gameObject); horn.playOnAwake = false;
            horn.clip = HornClip(); horn.loop = true; horn.spatialBlend = 1f; horn.volume = 0.8f; horn.minDistance = 5f; horn.maxDistance = 120f;
        }

        // ------------------------------------------------------------------ interact

        public string GetPromptKey() => "interact.car";
        public string GetPromptText() => KivuVita.Localization.Loc.Get("interact.car");
        public bool CanInteract(Interactor interactor) => !Occupied && Driving == null;

        public void Interact(Interactor interactor)
        {
            if (Occupied || interactor == null) return;
            driverMotor = interactor.GetComponentInParent<PlayerMotor>();
            if (driverMotor == null) driverMotor = FindFirstObjectByType<PlayerMotor>();
            if (driverMotor == null) return;
            Enter(driverMotor.gameObject);
        }

        /// <summary>Puts the player straight in the driver's seat (cheat console "drive").</summary>
        public void DriveNow(PlayerMotor motor)
        {
            if (Occupied || motor == null || Driving != null) return;
            driverMotor = motor;
            Enter(motor.gameObject);
        }

        private void Enter(GameObject who)
        {
            driver = who;
            Driving = this;
            enteredAt = Time.time;
            driverController = who.GetComponent<CharacterController>();
            driverInput = who.GetComponentInChildren<PlayerInputReader>();
            if (driverInput == null) driverInput = FindFirstObjectByType<PlayerInputReader>();
            if (driverController != null) driverController.enabled = false;
            driverMotor.enabled = false;
            if (driverInput != null) driverInput.SetGameplayInputEnabled(false);

            who.transform.SetParent(transform, true);
            who.transform.localPosition = new Vector3(-0.4f, 0.3f, 0.2f);
            who.transform.localRotation = Quaternion.identity;
            hidden.Clear();
            foreach (Renderer r in who.GetComponentsInChildren<Renderer>()) if (r.enabled) { r.enabled = false; hidden.Add(r); }

            cam = FindFirstObjectByType<CameraModeController>();
            camRig = new GameObject("Car_Camera").transform;
            orbit = 0f; orbitPitch = 12f;
            PlaceCamera(1f);
            if (cam != null) cam.SetStoryOverride(camRig, 0.5f);
            body.isKinematic = false;
            engine.volume = 0.35f; engine.Play();
            KivuVita.UI.HudMessages.Show("hint.car");
        }

        /// <summary>Takes the driver out at once (story scenes).</summary>
        public void ForceExit() => Exit();

        private void Exit()
        {
            if (driver == null) return;
            // Get out on the driver's side, or the other side if that is blocked.
            Vector3 left = transform.position - transform.right * 1.9f + Vector3.up * 0.2f;
            Vector3 right = transform.position + transform.right * 1.9f + Vector3.up * 0.2f;
            Vector3 spot = Physics.CheckCapsule(left + Vector3.up * 0.4f, left + Vector3.up * 1.5f, 0.35f, ~0, QueryTriggerInteraction.Ignore) ? right : left;
            if (Physics.Raycast(spot + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 6f, ~0, QueryTriggerInteraction.Ignore)) spot = hit.point;

            driver.transform.SetParent(null, true);
            driver.transform.SetPositionAndRotation(spot, Quaternion.Euler(0f, transform.eulerAngles.y, 0f));
            foreach (Renderer r in hidden) if (r != null) r.enabled = true;
            hidden.Clear();
            if (driverController != null) driverController.enabled = true;
            if (driverMotor != null) driverMotor.enabled = true;
            if (driverInput != null) driverInput.SetGameplayInputEnabled(true);
            if (cam != null) cam.ClearStoryOverride(0.4f);
            if (camRig != null) Destroy(camRig.gameObject);
            driver = null; Driving = null;
            throttle = 0f; steer = 0f; handbrake = true;
            horn.Stop();
        }

        // ------------------------------------------------------------------ input and camera

        private void Update()
        {
            float speed = body.linearVelocity.magnitude;
            if (engine.isPlaying)
            {
                engine.pitch = Mathf.Lerp(engine.pitch, 0.7f + speed / topSpeed * 1.4f + Mathf.Abs(throttle) * 0.25f, Time.deltaTime * 4f);
                if (!Occupied) { engine.volume = Mathf.MoveTowards(engine.volume, 0f, Time.deltaTime * 0.3f); if (engine.volume <= 0f) engine.Stop(); }
            }
            if (!Occupied) return;
            if (KivuVita.Settings.PauseMenu.IsOpen || KivuVita.DebugTools.CheatConsole.IsOpen) { throttle = 0f; return; }

            var kb = Keyboard.current; var pad = Gamepad.current;
            float gas = 0f, back = 0f, turn = 0f; bool hb = false, honk = false, exit = false;
            Vector2 look = Vector2.zero;
            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) gas = 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) back = 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) turn -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) turn += 1f;
                hb |= kb.spaceKey.isPressed; honk |= kb.hKey.isPressed; exit |= kb.eKey.wasPressedThisFrame;
            }
            if (Mouse.current != null) look += Mouse.current.delta.ReadValue() * 0.12f;
            if (pad != null)
            {
                gas = Mathf.Max(gas, pad.rightTrigger.ReadValue()); back = Mathf.Max(back, pad.leftTrigger.ReadValue());
                if (Mathf.Abs(pad.leftStick.x.ReadValue()) > 0.15f) turn = pad.leftStick.x.ReadValue();
                hb |= pad.buttonSouth.isPressed; honk |= pad.leftShoulder.isPressed; exit |= pad.buttonNorth.wasPressedThisFrame;
                look += pad.rightStick.ReadValue() * 140f * Time.deltaTime;
            }

            float forward = Vector3.Dot(body.linearVelocity, transform.forward);
            // S/LT brakes while rolling forward, then reverses.
            throttle = gas - (forward > 1f ? 0f : back);
            handbrake = hb || (back > 0.1f && forward > 1f);
            steer = Mathf.MoveTowards(steer, turn, Time.deltaTime * 4f);

            if (honk && !horn.isPlaying) { horn.Play(); CombatEvents.MakeNoise(transform.position, 25f, driver, AssaultKind.Fist); }
            if (!honk && horn.isPlaying) horn.Stop();

            if (look.sqrMagnitude > 0.01f) { orbit += look.x; orbitPitch = Mathf.Clamp(orbitPitch - look.y, -5f, 45f); }
            else if (speed > 3f) { orbit = Mathf.MoveTowards(orbit, 0f, Time.deltaTime * 60f); orbitPitch = Mathf.MoveTowards(orbitPitch, 12f, Time.deltaTime * 20f); }

            if (exit && Time.time - enteredAt > 0.3f && speed < 4f) Exit();
            else if (exit && speed >= 4f) KivuVita.UI.HudMessages.Show("hint.car_slow");
        }

        private void LateUpdate()
        {
            if (Occupied) PlaceCamera(Time.deltaTime * 6f);
        }

        private void PlaceCamera(float t)
        {
            if (camRig == null) return;
            Quaternion yaw = Quaternion.Euler(orbitPitch, transform.eulerAngles.y + orbit, 0f);
            Vector3 target = transform.position + Vector3.up * 1.3f;
            float dist = 6.5f + body.linearVelocity.magnitude * 0.06f;
            Vector3 want = target - yaw * Vector3.forward * dist + Vector3.up * 0.6f;
            // Keep the camera out of walls and roofs.
            if (Physics.SphereCast(target, 0.3f, (want - target).normalized, out RaycastHit hit, Vector3.Distance(target, want), ~0, QueryTriggerInteraction.Ignore)
                && !hit.collider.transform.IsChildOf(transform))
                want = target + (want - target).normalized * Mathf.Max(1.5f, hit.distance - 0.2f);
            camRig.position = Vector3.Lerp(camRig.position, want, Mathf.Clamp01(t));
            camRig.rotation = Quaternion.LookRotation(target + transform.forward * 2f - camRig.position);
        }

        // ------------------------------------------------------------------ physics

        private float runOverCheck;
        private static AudioClip thudClip;
        private AudioSource thud;

        /// <summary>
        /// Someone in front of the car when it is moving fast enough is hit: they die and fall (ragdoll), and the car
        /// feels it: a jolt, a heavy thud, it loses some speed. People still jump aside when they can (WarnPedestrians).
        /// </summary>
        private void RunOver()
        {
            if (!Occupied || Time.time < runOverCheck) return;
            runOverCheck = Time.time + 0.05f;
            float speed = Vector3.Dot(body.linearVelocity, transform.forward);
            if (Mathf.Abs(speed) < 3.5f || box == null) return;
            Vector3 half = new Vector3(box.size.x * 0.5f + 0.1f, 0.9f, 0.6f);
            Vector3 front = transform.TransformPoint(box.center + Vector3.forward * (box.size.z * 0.5f + 0.3f) * Mathf.Sign(speed));
            front.y = transform.position.y + 0.9f;
            foreach (Collider c in Physics.OverlapBox(front, half, transform.rotation, ~0, QueryTriggerInteraction.Collide))
            {
                var npc = c.GetComponentInParent<KivuVita.NPC.NpcHealth>();
                if (npc == null || npc.IsDead) continue;
                Vector3 dir = (transform.forward * Mathf.Sign(speed) + Vector3.up * 0.35f).normalized;
                CombatEvents.Deal(npc, 1000f, c.ClosestPoint(front), dir, c, driver != null ? driver : gameObject, AssaultKind.Gun);
                Hit(speed);
            }
        }

        /// <summary>The car feels a body: jolt, thud, speed lost.</summary>
        public void Hit(float speed)
        {
            body.linearVelocity *= 0.82f;
            body.AddTorque(transform.right * -body.mass * 1.2f, ForceMode.Impulse);
            if (cam != null) cam.AddShake(Mathf.Clamp01(Mathf.Abs(speed) / 12f) + 0.25f);
            if (thudClip == null)
            {
                const int rate = 22050; var d = new float[rate / 2]; var r = new System.Random(5);
                for (int i = 0; i < d.Length; i++) { float t = i / (float)rate; d[i] = (Mathf.Sin(2f * Mathf.PI * 70f * t) * 0.9f + ((float)r.NextDouble() * 2f - 1f) * 0.4f) * Mathf.Exp(-t * 14f); }
                thudClip = AudioClip.Create("Car_Thud", d.Length, 1, rate, false); thudClip.SetData(d, 0);
            }
            if (thud == null) { thud = KivuVita.Audio.QuietSource.Add(gameObject); thud.spatialBlend = 0f; }
            thud.PlayOneShot(thudClip, 1f);
        }

        private void FixedUpdate()
        {
            RunOver();
            grounded = false;
            float k = body.mass * -Physics.gravity.y / (4f * (rayLength - rideHeight)) ;
            float damper = 2f * Mathf.Sqrt(k * body.mass / 4f) * 0.6f;
            foreach (Vector3 c in corners)
            {
                Vector3 origin = transform.TransformPoint(c + Vector3.up * rideHeight);
                if (!Physics.Raycast(origin, -transform.up, out RaycastHit hit, rayLength, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (hit.collider.transform.IsChildOf(transform) || (driver != null && hit.collider.transform.IsChildOf(driver.transform))) continue;
                grounded = true;
                float compression = rayLength - hit.distance;
                float vel = Vector3.Dot(body.GetPointVelocity(origin), transform.up);
                body.AddForceAtPosition(transform.up * (compression * k - vel * damper), origin);
            }
            if (!grounded) return;

            Vector3 v = body.linearVelocity;
            float forward = Vector3.Dot(v, transform.forward);
            float side = Vector3.Dot(v, transform.right);

            if (Occupied)
            {
                if (throttle > 0f && forward < topSpeed) body.AddForce(transform.forward * throttle * acceleration * body.mass * Mathf.Lerp(1f, 0.35f, forward / topSpeed));
                if (throttle < 0f && forward > -reverseSpeed) body.AddForce(transform.forward * throttle * acceleration * 0.6f * body.mass);
            }
            if (handbrake || !Occupied) body.AddForce(-transform.forward * Mathf.Clamp(forward, -1f, 1f) * brake * body.mass);
            else if (Mathf.Approximately(throttle, 0f)) body.AddForce(-transform.forward * forward * 0.4f * body.mass);   // engine braking

            // Grip: tyres stop the car sliding sideways (less with the handbrake, for skids).
            body.AddForce(-transform.right * side * (handbrake ? grip * 0.25f : grip) * body.mass);

            // Steering turns faster at speed, reversed when backing up.
            float turnFactor = Mathf.Clamp01(Mathf.Abs(forward) / 4f) * Mathf.Sign(forward);
            Vector3 av = body.angularVelocity;
            float wantYaw = steer * steerRate * Mathf.Deg2Rad * turnFactor * Mathf.Lerp(1f, 0.55f, Mathf.Abs(forward) / topSpeed);
            av.y = Mathf.Lerp(av.y, wantYaw, Time.fixedDeltaTime * 8f);
            body.angularVelocity = av;

            if (Occupied && Mathf.Abs(forward) > 3f) WarnPedestrians(forward);
        }

        /// <summary>People in front of a moving car jump out of the way.</summary>
        private void WarnPedestrians(float forward)
        {
            if (Time.time - npcsAt > 1f) { npcs = FindObjectsByType<NpcAgent>(FindObjectsSortMode.None); npcsAt = Time.time; }
            Vector3 dir = transform.forward * Mathf.Sign(forward);
            float reach = 4f + Mathf.Abs(forward) * 0.8f;
            foreach (NpcAgent a in npcs)
            {
                if (a == null || !a.isActiveAndEnabled) continue;
                Vector3 to = a.transform.position - transform.position;
                float ahead = Vector3.Dot(to, dir);
                if (ahead < 0f || ahead > reach || Mathf.Abs(Vector3.Dot(to, transform.right)) > 2.5f) continue;
                a.FleeFrom(transform.position);
            }
        }

        private void OnCollisionEnter(Collision c)
        {
            float speed = c.relativeVelocity.magnitude;
            if (speed < 5f) return;
            var target = c.collider.GetComponentInParent<IDamageable>();
            if (target != null && target.IsFlesh)
            {
                Vector3 dir = body.linearVelocity.normalized;
                CombatEvents.Deal(target, speed * 7f, c.GetContact(0).point, dir, c.collider, driver != null ? driver : gameObject, AssaultKind.Gun);
            }
            if (cam != null && Occupied) cam.AddShake(Mathf.Clamp01(speed / 20f));
        }

        private void OnDisable() { if (Occupied) Exit(); }

        // ------------------------------------------------------------------ generated sounds (no audio files needed)

        private static AudioClip EngineClip()
        {
            const int rate = 22050; int n = rate * 4;   // 4 second loop (a 1 s loop was heard as a tick)
            var d = new float[n];
            var rng = new System.Random(7);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float firing = Mathf.Sin(2f * Mathf.PI * 40f * t) * 0.5f + Mathf.Sin(2f * Mathf.PI * 80f * t) * 0.25f + Mathf.Sin(2f * Mathf.PI * 120f * t) * 0.12f;
                float pulse = Mathf.Pow(Mathf.Abs(Mathf.Sin(Mathf.PI * 20f * t)), 6f);      // cylinder thumps
                float rough = ((float)rng.NextDouble() * 2f - 1f) * 0.15f;
                d[i] = (firing * 0.6f + pulse * 0.5f + rough) * 0.5f;
            }
            var clip = AudioClip.Create("Engine", n, 1, rate, false);
            clip.SetData(d, 0);
            return clip;
        }

        private static AudioClip HornClip()
        {
            const int rate = 22050; int n = rate / 2;
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float a = Mathf.Sin(2f * Mathf.PI * 400f * t), b = Mathf.Sin(2f * Mathf.PI * 500f * t);
                d[i] = Mathf.Clamp((a + b) * 0.9f, -0.6f, 0.6f);    // clipped two-tone, like an old car horn
            }
            var clip = AudioClip.Create("Horn", n, 1, rate, false);
            clip.SetData(d, 0);
            return clip;
        }
    }
}

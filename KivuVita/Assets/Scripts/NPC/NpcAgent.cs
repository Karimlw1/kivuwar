using System.Collections;
using UnityEngine;
using UnityEngine.AI;

namespace KivuVita.NPC
{
    public enum NpcRole { Wanderer, Idler, Vendor, Story }

    /// <summary>
    /// A person in town. Wanderers stroll between places near their spot, idlers stand and chat, vendors stay at
    /// their stall, story characters stay where the story puts them. When the town alarm goes off they run away
    /// from it and crouch down to hide. Uses Lwano's animations (idle / walk / run / crouch).
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class NpcAgent : MonoBehaviour
    {
        [SerializeField] private NpcRole role = NpcRole.Wanderer;
        [SerializeField] private float wanderRadius = 16f;
        [SerializeField] private float walkSpeed = 1.25f;
        [SerializeField] private float runSpeed = 4.3f;
        [Tooltip("Plays this person's animations a little faster or slower (and moves to match), so a crowd never walks in step.")]
        [SerializeField] private float pace = 1f;
        [Tooltip("Story characters ignore the alarm unless this is on (the story moves them itself).")]
        [SerializeField] private bool reactsToAlarm = true;
        [Tooltip("Goes inside (disappears) late at night.")]
        [SerializeField] private bool goesInsideAtNight = true;
        [Tooltip("Someone to face while standing (a chat partner).")]
        [SerializeField] private Transform faceTarget;

        private enum State { Idle, Walking, Panic, Cower, Scripted }
        private State state = State.Idle;
        private NavMeshAgent agent;
        private Animator anim;
        private Vector3 home;
        private Quaternion homeRotation;
        private float timer;
        private Coroutine pending;
        private Transform lookAt;
        private float talkTimer;
        private static readonly int TalkA = Animator.StringToHash("Talking"), TalkB = Animator.StringToHash("Talking (1)");
        private float lookUntil;

        public NpcRole Role => role;
        public bool GoesInsideAtNight => goesInsideAtNight && role != NpcRole.Story;
        public bool Panicking => state == State.Panic || state == State.Cower;
        public bool Scripted => state == State.Scripted;
        public float WalkSpeed => walkSpeed * pace;
        public float RunSpeed => runSpeed * pace;
        public Vector3 Home => home;
        public bool ReactsToAlarm { get => reactsToAlarm; set => reactsToAlarm = value; }
        public bool GoesInside { set => goesInsideAtNight = value; }

        /// <summary>Run away from something (one person, not the whole town).</summary>
        public void FleeFrom(Vector3 origin)
        {
            if (!isActiveAndEnabled) return;
            if (pending != null) StopCoroutine(pending);
            pending = StartCoroutine(Flee(origin));
        }

        private static readonly int LocomotionId = Animator.StringToHash("Locomotion");
        private static readonly int SittingId = Animator.StringToHash("Sitting Idle");
        public bool Sitting { get; private set; }

        /// <summary>Sit down here (the seat's pose clip "Sitting Idle"). Returns false if there is no such animation.</summary>
        public bool SitDown(Vector3 at, Quaternion facing)
        {
            if (anim == null || !anim.HasState(0, SittingId)) return false;
            Hold();
            if (agent.isOnNavMesh) agent.Warp(at);
            transform.SetPositionAndRotation(at, facing);
            homeRotation = facing;
            anim.CrossFadeInFixedTime(SittingId, 0.4f, 0);
            Sitting = true;
            return true;
        }

        /// <summary>Back on his feet (before walking anywhere).</summary>
        public void StandUp()
        {
            if (!Sitting) return;
            Sitting = false;
            if (anim != null && anim.isActiveAndEnabled) anim.CrossFadeInFixedTime(LocomotionId, 0.35f, 0);
        }

        /// <summary>Fights and the story: stand still here (turning is up to the caller).</summary>
        public void Hold()
        {
            state = State.Scripted;
            if (pending != null) { StopCoroutine(pending); pending = null; }
            if (agent.isOnNavMesh) agent.ResetPath();
        }

        /// <summary>Fights: move towards a point (repeated calls just update the target).</summary>
        public void MoveTo(Vector3 position, float speed)
        {
            StandUp();
            state = State.Scripted;
            if (pending != null) { StopCoroutine(pending); pending = null; }
            if (anim != null) anim.SetBool(CrouchId, false);
            agent.speed = speed;
            if (agent.isOnNavMesh) agent.SetDestination(position);
        }

        private static readonly int SpeedId = Animator.StringToHash("Speed");
        private static readonly int TurnId = Animator.StringToHash("Turn");
        private float lastYaw;
        private static readonly int CrouchId = Animator.StringToHash("Crouch");

        private void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            anim = GetComponentInChildren<Animator>();
            if (anim != null) anim.applyRootMotion = false;
            agent.updateRotation = false;          // turned smoothly below, like Lwano
            if (anim != null) anim.speed = pace;
            home = transform.position;
            homeRotation = transform.rotation;
            timer = Random.Range(1f, 8f);
            agent.speed = walkSpeed * pace;
        }

        private void OnEnable()
        {
            TownAlarm.Raised += OnAlarm;
            TownAlarm.Calmed += OnCalm;
            if (agent != null && !agent.isOnNavMesh && NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 3f, NavMesh.AllAreas))
                agent.Warp(hit.position);
        }

        private void OnDisable()
        {
            TownAlarm.Raised -= OnAlarm;
            TownAlarm.Calmed -= OnCalm;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            // The blend tree is set up for Lwano's real speeds: divide by pace so the feet match the ground.
            float speed = agent.enabled ? agent.velocity.magnitude : 0f;
            if (anim != null) anim.SetFloat(SpeedId, speed / Mathf.Max(0.5f, pace), 0.1f, dt);
            if (anim != null && dt > 0f)
            {
                float yaw = transform.eulerAngles.y;
                float turn = speed > 0.4f ? Mathf.Clamp(Mathf.DeltaAngle(lastYaw, yaw) / dt / 90f, -1f, 1f) : 0f;
                lastYaw = yaw;
                anim.SetFloat(TurnId, turn, 0.2f, dt);
            }
            if (!agent.enabled || !agent.isOnNavMesh) return;
            Vector3 dir = agent.desiredVelocity; dir.y = 0f;
            if (dir.sqrMagnitude > 0.04f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), (state == State.Panic ? 540f : 300f) * dt);

            switch (state)
            {
                case State.Idle:
                    FaceIdleDirection(dt);
                    if (role == NpcRole.Idler && faceTarget != null && anim != null)
                    {
                        talkTimer -= dt;
                        if (talkTimer <= 0f)
                        {
                            talkTimer = Random.Range(5f, 12f);
                            int s = Random.value < 0.5f ? TalkA : TalkB;
                            if (!anim.HasState(0, s)) s = TalkA;
                            if (anim.HasState(0, s)) anim.CrossFadeInFixedTime(s, 0.35f, 0, Random.Range(0f, 2f));
                        }
                    }
                    if (role != NpcRole.Wanderer) break;
                    timer -= dt;
                    if (timer <= 0f && RandomPoint(home, wanderRadius, out Vector3 p))
                    {
                        agent.speed = walkSpeed * pace;
                        agent.SetDestination(p);
                        state = State.Walking;
                    }
                    break;
                case State.Walking:
                    if (Arrived()) { state = State.Idle; timer = Random.Range(4f, 15f); }
                    break;
                case State.Panic:
                    if (Arrived())
                    {
                        state = State.Cower;
                        if (anim != null) anim.SetBool(CrouchId, true);
                    }
                    break;
            }
        }

        private void FaceIdleDirection(float dt)
        {
            Quaternion want = homeRotation;
            if (lookAt != null && Time.time < lookUntil)
            {
                Vector3 l = lookAt.position - transform.position; l.y = 0f;
                if (l.sqrMagnitude > 0.01f)
                {
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(l), 240f * dt);
                    return;
                }
            }
            if (faceTarget != null)
            {
                Vector3 d = faceTarget.position - transform.position; d.y = 0f;
                if (d.sqrMagnitude > 0.01f) want = Quaternion.LookRotation(d);
            }
            if (role == NpcRole.Wanderer) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, want, 90f * dt);
        }

        private bool Arrived() => !agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.2f;

        private static NavMeshPath path;

        /// <summary>A random spot on the ground near centre that this person can actually walk to.</summary>
        private bool RandomPoint(Vector3 centre, float radius, out Vector3 result)
        {
            if (path == null) path = new NavMeshPath();
            for (int i = 0; i < 8; i++)
            {
                Vector2 r = Random.insideUnitCircle * radius;
                if (!NavMesh.SamplePosition(centre + new Vector3(r.x, 0f, r.y), out NavMeshHit hit, 2.5f, NavMesh.AllAreas)) continue;
                if (Mathf.Abs(hit.position.y - transform.position.y) > 2.5f) continue;            // never up on a roof
                if (!NavMesh.CalculatePath(transform.position, hit.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                result = hit.position; return true;
            }
            result = centre; return false;
        }

        // ------------------------------------------------------------------ alarm

        private void OnAlarm(Vector3 origin, float radius)
        {
            if (!reactsToAlarm || state == State.Scripted || !isActiveAndEnabled) return;
            if ((transform.position - origin).sqrMagnitude > radius * radius) return;
            if (pending != null) StopCoroutine(pending);
            pending = StartCoroutine(Flee(origin));
        }

        private IEnumerator Flee(Vector3 origin)
        {
            StandUp();
            yield return new WaitForSeconds(Random.Range(0f, 1.2f));   // people don't all react at once
            if (!agent.isOnNavMesh) yield break;
            Vector3 away = transform.position - origin; away.y = 0f;
            if (away.sqrMagnitude < 0.01f) away = Random.insideUnitSphere;
            away.y = 0f;
            away = Quaternion.Euler(0f, Random.Range(-40f, 40f), 0f) * away.normalized;
            Vector3 target = transform.position + away * Random.Range(25f, 45f);
            if (!RandomPoint(target, 6f, out Vector3 p)) RandomPoint(transform.position, 20f, out p);
            if (anim != null) anim.SetBool(CrouchId, false);
            agent.speed = runSpeed * pace;
            agent.SetDestination(p);
            state = State.Panic;
            pending = null;
        }

        private void OnCalm()
        {
            if (!Panicking) return;
            if (anim != null) anim.SetBool(CrouchId, false);
            agent.speed = walkSpeed * pace;
            if (agent.isOnNavMesh) agent.SetDestination(home);
            state = State.Walking;
        }

        // ------------------------------------------------------------------ story control

        /// <summary>Turn to face someone for a while (talking to Lwano).</summary>
        public void FaceFor(Transform who, float seconds)
        {
            lookAt = who;
            lookUntil = Time.time + seconds;
        }

        /// <summary>Story: walk or run somewhere and stay there until Release().</summary>
        public void GoTo(Vector3 position, bool run = false)
        {
            StandUp();
            state = State.Scripted;
            if (anim != null) anim.SetBool(CrouchId, false);
            agent.speed = (run ? runSpeed : walkSpeed) * pace;
            if (agent.isOnNavMesh) agent.SetDestination(position);
        }

        /// <summary>Story: crouch (or stand up) where they are.</summary>
        public void SetCrouch(bool crouch)
        {
            if (anim != null) anim.SetBool(CrouchId, crouch);
        }

        /// <summary>Story: back to the normal routine around a (new) spot.</summary>
        public void Release(Vector3? newHome = null)
        {
            if (newHome.HasValue) home = newHome.Value;
            homeRotation = transform.rotation;
            state = State.Idle;
            timer = Random.Range(2f, 6f);
        }
    }
}

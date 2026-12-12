using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using KivuVita.NPC;
using KivuVita.Weapons;
using KivuVita.Dialogue;

namespace KivuVita.Combat
{
    /// <summary>
    /// How one person behaves when violence starts. Civilians run from blades and guns; brave ones punch back;
    /// the rest gather round a street fight and shout. Guards defend people near their post. Bandits threaten,
    /// rob and attack. Katanyama attack on sight. Everyone remembers who they saw attacking.
    /// Works with NpcAgent (walking), NpcHealth (damage) and NpcArms (weapon, optional).
    /// </summary>
    [RequireComponent(typeof(NpcAgent))]
    public class NpcCombat : MonoBehaviour
    {
        // Static state lives on when the scene reloads (death, failed mission, loading a save): start clean.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void HookStaticReset()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= ResetOnLoad;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += ResetOnLoad;
        }
        private static void ResetOnLoad(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m) => ResetForReload();
        private static void ResetForReload() { PlayerWanted = false; }

        [SerializeField] private Faction faction = Faction.Civilian;
        [Tooltip("Civilians only: punches back instead of running.")]
        [SerializeField] private bool brave;
        [Range(0f, 1f)] [SerializeField] private float skill = 0.5f;
        [SerializeField] private float sightRange = 35f;
        public float SightRange => sightRange;
        [Tooltip("Guards: only defend people this close to their post.")]
        [SerializeField] private float guardRadius = 35f;
        [SerializeField] private string speakerKey = "npc.townsperson";
        [Tooltip("Soldiers: walk these points in a loop while calm.")]
        [SerializeField] private Vector3[] patrol;

        // Stealth: how sure this soldier is that he saw Lwano (0..1). At 0.5 he comes to look, at 1 he attacks.
        private float suspicion;
        private Vector3 lastSuspect;
        private bool investigating;
        private int patrolIndex;
        private float patrolWait;
        private static float detectionFrameMax, detectionShown;
        private static int detectionFrame = -1;
        /// <summary>The highest suspicion of any soldier right now (for the HUD eye).</summary>
        public static float Detection => detectionShown;
        /// <summary>How close this soldier is to spotting Lwano (0-1), 1 while fighting him (sensor HUD).</summary>
        public float Awareness => state == State.Fight ? 1f : suspicion;

        private enum State { Calm, Fight, Spectate, Threaten, Down, Surrender, Dead }
        private State state = State.Calm;

        private NpcAgent npc;
        private NavMeshAgent nav;
        private NpcHealth health;
        private NpcArms arms;
        private Animator anim;
        private Transform target;
        private float lastSeen, nextAttack, attackLock, aimSince, stateUntil, nextShout, think;
        private Vector3 crowdCentre, crowdSpot;
        private bool inStance;
        private readonly Dictionary<GameObject, float> grudges = new Dictionary<GameObject, float>();

        private static float lastFightNoise = -99f;
        private static Vector3 lastFightAt;
        private static GameObject lastCountedVictim;
        private static int countedAssaultFrame = -1;

        public Faction Faction => faction;
        public bool Fighting => state == State.Fight;
        public bool Busy => state != State.Calm;
        public Transform Target => target;
        public bool IsDown => state == State.Down;
        public bool Threatening => state == State.Threaten;
        /// <summary>A young man: the Katanyama take these by force.</summary>
        public bool Young { get; private set; }
        [SerializeField] private bool young;
        public void SetYoung(bool y) { young = y; }
        /// <summary>Lwano refused or escaped the Katanyama once: from then on they shoot on sight.</summary>
        public static bool PlayerWanted;
        private float arrestUntil;
        public bool Arresting => state == State.Threaten && faction == Faction.Katanyama;
        /// <summary>Omari and Jeanbeck after Lwano calls them: they defend him instead of running or watching.</summary>
        public bool AllyMode { get; set; }

        public void Configure(Faction f, bool isBrave, float skillLevel, string speaker)
        {
            faction = f; brave = isBrave; skill = skillLevel; speakerKey = speaker;
        }

        public void SetPatrol(Vector3[] points) { patrol = points; patrolIndex = 0; }

        private void Awake()
        {
            npc = GetComponent<NpcAgent>();
            nav = GetComponent<NavMeshAgent>();
            health = GetComponent<NpcHealth>();
            arms = GetComponent<NpcArms>();
            anim = GetComponentInChildren<Animator>();
            think = Random.Range(0f, 0.5f);
            Young = young;
        }

        private void OnEnable()
        {
            CombatEvents.Assault += OnAssault;
            CombatEvents.Noise += OnNoise;
            CombatEvents.Killed += OnKilled;
            if (health != null) { health.Damaged += OnDamaged; health.KnockedOut += OnKnockedOut; }
        }

        private void OnDisable()
        {
            CombatEvents.Assault -= OnAssault;
            CombatEvents.Noise -= OnNoise;
            CombatEvents.Killed -= OnKilled;
            if (health != null) { health.Damaged -= OnDamaged; health.KnockedOut -= OnKnockedOut; }
            if (state != State.Dead && state != State.Calm) Calm();
        }

        public void OnDeath()
        {
            state = State.Dead;
            target = null;
            if (arms != null) arms.Draw(false);
            enabled = false;
        }

        // ------------------------------------------------------------------ what they notice

        /// <summary>A fist fight only draws attention once someone is down to half health.</summary>
        private static bool Serious(GameObject victim)
        {
            if (victim == null) return true;
            var nh = victim.GetComponent<NpcHealth>();
            if (nh != null) return nh.Normalized <= 0.5f;
            var ph = victim.GetComponent<Survival.Health>();
            return ph == null || ph.Normalized <= 0.5f;
        }

        private void OnAssault(GameObject attacker, GameObject victim, AssaultKind kind, Vector3 at)
        {
            if (state == State.Dead || attacker == gameObject) return;
            if (kind == AssaultKind.Fist && !AllyMode && faction != Faction.Bandit && faction != Faction.Katanyama && !Serious(victim)) return;
            if (victim == gameObject) return;                   // handled by OnDamaged (knows the damage)
            float d = Vector3.Distance(transform.position, at);
            if (d > 40f || attacker == null) return;
            bool saw = d < 8f || Senses.CanSee(transform, attacker.transform, sightRange);
            if (!saw) return;
            Remember(attacker, 120f);

            bool attackerIsPlayer = attacker.CompareTag("Player");
            if (attackerIsPlayer && countedAssaultFrame != Time.frameCount) { countedAssaultFrame = Time.frameCount; PlayerRep.SawAssault(); }

            Faction af = Factions.Of(attacker), vf = Factions.Of(victim);
            switch (faction)
            {
                case Faction.Guard:
                    // Protect townspeople and Lwano; ignore fights between armed men and the rebels.
                    if (af == Faction.Guard) break;
                    if ((transform.position - npc.Home).magnitude > guardRadius && state == State.Calm) break;
                    if (vf == Faction.Civilian || vf == Faction.Guard || vf == Faction.Player) StartFight(attacker.transform, true);
                    break;
                case Faction.Bandit:
                    if (vf == Faction.Bandit && af != Faction.Bandit) StartFight(attacker.transform, true);
                    break;
                case Faction.Katanyama:
                    if (vf == Faction.Katanyama && af != Faction.Katanyama) StartFight(attacker.transform, true);   // never their own men
                    break;
                default:
                    if (AllyMode)
                    {
                        if (vf == Faction.Player && state != State.Fight) StartFight(attacker.transform, true);
                        break;
                    }
                    if (kind == AssaultKind.Fist) { if (state == State.Calm) Spectate(at); }
                    else if (state == State.Calm || state == State.Spectate) Flee(at);
                    break;
            }
        }

        private void OnNoise(Vector3 at, float radius, GameObject source, AssaultKind kind)
        {
            if (state == State.Dead || source == gameObject) return;
            if (kind == AssaultKind.Fist) { lastFightNoise = Time.time; lastFightAt = at; }
            if (!Senses.CanHear(transform, at, radius)) return;
            if (kind == AssaultKind.Fist)
            {
                if (faction == Faction.Civilian && !AllyMode && state == State.Calm && Random.value < 0.75f) Spectate(at);
                return;
            }
            // Gunfire: civilians already run (town alarm). Armed men look for the shooter.
            if ((faction == Faction.Guard || faction == Faction.Katanyama) && state == State.Calm && source != null)
            {
                Faction sf = Factions.Of(source);
                if (sf == faction) return;
                if (Senses.CanSee(transform, source.transform, sightRange * 1.5f, 360f) && (faction == Faction.Katanyama || IsGrudge(source)))
                    StartFight(source.transform, true);
                else
                {
                    if (arms != null) arms.Draw(true);
                    if (faction == Faction.Katanyama) { suspicion = Mathf.Max(suspicion, 0.6f); lastSuspect = at; investigating = false; }
                }
            }
            if (faction == Faction.Civilian && !AllyMode && state == State.Spectate) Flee(at);
        }

        private void OnKilled(GameObject killer, GameObject victim, Vector3 at)
        {
            if (killer == null || state == State.Dead || victim == lastCountedVictim) return;
            if (killer.CompareTag("Player") && Vector3.Distance(transform.position, at) < 40f && Senses.CanSee(transform, killer.transform, sightRange))
            {
                lastCountedVictim = victim;
                PlayerRep.SawKill();
            }
            if (target != null && victim != null && target == victim.transform) EndFight();
        }

        private void OnDamaged(float damage, GameObject attacker, AssaultKind kind, Vector3 dir)
        {
            if (state == State.Dead) return;
            if (state != State.Down) Play(kind == AssaultKind.Fist && damage > 12f ? "Stunned" : "Taking Punch", 0.08f);
            attackLock = Time.time + 0.55f;
            if (attacker == null) { if (faction == Faction.Civilian) Flee(transform.position - dir * 5f); return; }
            // Hit by one of his own (a stray bullet): no fight between comrades.
            if ((faction == Faction.Katanyama || faction == Faction.Bandit) && Factions.Of(attacker) == faction) return;
            Remember(attacker, 300f);
            if (faction == Faction.Katanyama && attacker.CompareTag("Player")) PlayerWanted = true;
            if (state == State.Down) return;
            switch (faction)
            {
                case Faction.Civilian:
                    if (AllyMode && !attacker.CompareTag("Player")) StartFight(attacker.transform, true);
                    else if (kind == AssaultKind.Fist && brave && health.Normalized > 0.35f) StartFight(attacker.transform, false);
                    else Flee(attacker.transform.position);
                    break;
                default:
                    if (health.Normalized < 0.2f && faction == Faction.Bandit) Flee(attacker.transform.position);
                    else StartFight(attacker.transform, true);
                    break;
            }
        }

        private void OnKnockedOut(GameObject attacker)
        {
            if (state == State.Dead) return;
            StopAllCoroutines();
            StartCoroutine(KnockedDown(attacker));
        }

        private IEnumerator KnockedDown(GameObject attacker)
        {
            state = State.Down;
            target = null;
            if (arms != null) arms.Draw(false);
            npc.Hold();
            Play("Shoved Reaction With Spin", 0.05f);
            yield return new WaitForSeconds(1.1f);
            Play("Defeated", 0.25f);
            if (Random.value < 0.6f) Shout("bark.fight.down");
            yield return new WaitForSeconds(Random.Range(5f, 8f));
            Play("Getting Up", 0.25f);
            yield return new WaitForSeconds(2.2f);
            if (health != null) health.Heal(25f);
            state = State.Calm;
            if (attacker != null && faction == Faction.Civilian) Flee(attacker.transform.position);
            else if (attacker != null && Random.value < 0.5f) StartFight(attacker.transform, true);
            else Calm();
        }

        private void Remember(GameObject who, float seconds)
        {
            if (who == null) return;
            grudges[who] = Time.time + seconds;
        }

        private bool IsGrudge(GameObject who) => who != null && grudges.TryGetValue(who, out float until) && Time.time < until;

        // ------------------------------------------------------------------ states

        public void StartFight(Transform who, bool armed)
        {
            if (state == State.Dead || state == State.Down || who == null || who == transform) return;
            if (state != State.Fight) Shout(faction == Faction.Guard ? "bark.guard.stop" : faction == Faction.Bandit ? "bark.bandit.attack" :
                                            faction == Faction.Katanyama ? "bark.katanyama.attack" : "bark.fight.start");
            state = State.Fight;
            target = who;
            lastSeen = Time.time;
            aimSince = Time.time;
            nextAttack = Time.time + Random.Range(0.3f, 0.9f);
            if (arms != null) arms.Draw(armed && arms.Weapon != null);
        }

        public void Threaten(Transform who)
        {
            if (state == State.Dead || state == State.Down) return;
            state = State.Threaten;
            target = who;
            if (arms != null) arms.Draw(true);
        }

        public void Spectate(Vector3 centre)
        {
            if (faction != Faction.Civilian || state == State.Dead) return;
            if (Vector3.Distance(transform.position, centre) > 25f) return;
            state = State.Spectate;
            crowdCentre = centre;
            Vector3 from = transform.position - centre; from.y = 0f;
            if (from.sqrMagnitude < 0.1f) from = Random.insideUnitSphere;
            from.y = 0f;
            from = Quaternion.Euler(0f, Random.Range(-25f, 25f), 0f) * from.normalized;
            crowdSpot = centre + from * Random.Range(3.5f, 5.5f);
            if (NavMesh.SamplePosition(crowdSpot, out NavMeshHit hit, 2f, NavMesh.AllAreas)) crowdSpot = hit.position;
            npc.MoveTo(crowdSpot, npc.WalkSpeed * 1.4f);
            nextShout = Time.time + Random.Range(1f, 4f);
        }

        /// <summary>A stranger walked into their house.</summary>
        public void Intruder(Transform who, int peopleHome)
        {
            if (state == State.Dead || who == null) return;
            Face(who.position - transform.position);
            if (brave || (faction == Faction.Civilian && speakerKey == "npc.townsperson" && peopleHome > 1 && Random.value < 0.5f))
            {
                Shout("bark.home.out");
                StartFight(who, true);
            }
            else
            {
                Shout("bark.home.scared");
                state = State.Calm;
                Surrender(Random.Range(8f, 14f));
            }
        }

        public void Surrender(float seconds)
        {
            if (state != State.Calm) return;
            state = State.Surrender;
            stateUntil = Time.time + seconds;
            npc.Hold();
            Play("Defeated", 0.2f);
            Shout("bark.civ.dont_shoot");
        }

        private void Flee(Vector3 from)
        {
            if (state == State.Dead || state == State.Down) return;
            state = State.Calm;
            target = null;
            BackToLocomotion();
            npc.Release();
            npc.FleeFrom(from);
            if (Random.value < 0.35f) Shout("bark.civ.flee");
        }

        public void Calm()
        {
            if (state == State.Dead) return;
            state = State.Calm;
            target = null;
            if (arms != null) { arms.AimAt(transform.position + transform.forward * 5f, false); arms.Draw(false); }
            BackToLocomotion();
            if (npc != null && npc.isActiveAndEnabled) npc.Release();
        }

        private void EndFight()
        {
            if (state != State.Fight) return;
            Calm();
            if (nav != null && nav.isOnNavMesh) npc.MoveTo(npc.Home, npc.WalkSpeed);
            StartCoroutine(ReleaseLater(8f));
        }

        private IEnumerator ReleaseLater(float s)
        {
            yield return new WaitForSeconds(s);
            if (state == State.Calm) npc.Release();
        }

        // ------------------------------------------------------------------ every frame

        private void Update()
        {
            if (state == State.Dead) return;
            PlayerRep.Tick();
            if (faction == Faction.Katanyama)
            {
                if (detectionFrame != Time.frameCount) { detectionShown = detectionFrameMax; detectionFrameMax = 0f; detectionFrame = Time.frameCount; }
                detectionFrameMax = Mathf.Max(detectionFrameMax, state == State.Fight ? 1f : suspicion);
            }
            switch (state)
            {
                case State.Calm: CalmUpdate(); break;
                case State.Fight: FightUpdate(); break;
                case State.Spectate: SpectateUpdate(); break;
                case State.Threaten: ThreatenUpdate(); break;
                case State.Surrender:
                    if (Time.time > stateUntil) Flee(CombatEvents.Player != null ? CombatEvents.Player.position : transform.position);
                    break;
            }
        }

        private void CalmUpdate()
        {
            if (faction == Faction.Katanyama) { SoldierUpdate(); return; }
            think -= Time.deltaTime;
            if (think > 0f) return;
            think = 0.4f;
            Transform p = CombatEvents.Player;
            if (p == null) return;
            // Rebels (and anyone holding a grudge with a weapon) attack Lwano on sight.
            if (Factions.Hostile(faction, Faction.Player) || (faction != Faction.Civilian && IsGrudge(p.gameObject)))
            {
                if (Senses.CanSee(transform, p, sightRange)) { StartFight(p, true); return; }
            }
            // A gun pointed at a civilian: hands up, then run.
            if (faction == Faction.Civilian && !AllyMode)
            {
                var lo = p.GetComponent<WeaponLoadout>();
                if (lo != null && lo.IsAiming && lo.Current != null && !lo.Current.IsMelee && Camera.main != null)
                {
                    Vector3 to = transform.position + Vector3.up * 1.2f - Camera.main.transform.position;
                    float dist = to.magnitude;
                    if (dist < 18f && Vector3.Angle(Camera.main.transform.forward, to) < Mathf.Atan2(0.6f, dist) * Mathf.Rad2Deg + 2f)
                        Surrender(Random.Range(3f, 6f));
                }
            }
        }

        /// <summary>
        /// Patrol, notice, investigate, attack. Lwano is spotted faster when close, standing tall, running or
        /// with his torch on; crouching, staying still and the dark keep him hidden.
        /// </summary>
        private void SoldierUpdate()
        {
            float dt = Time.deltaTime;
            Transform p = CombatEvents.Player;
            bool sees = false;
            think -= dt;
            if (p != null && think <= 0f)
            {
                think = 0.2f;
                sees = Senses.CanSee(transform, p, sightRange);
                if (sees)
                {
                    float dist = Vector3.Distance(transform.position, p.position);
                    var motor = p.GetComponent<KivuVita.Player.PlayerMotor>();
                    var torch = p.GetComponentInChildren<KivuVita.Player.Flashlight>();
                    float rate = 1f / (0.5f + dist / 10f);
                    if (motor != null)
                    {
                        if (motor.IsCrouching) rate *= 0.35f;
                        if (motor.HorizontalSpeed < 0.3f) rate *= 0.5f;
                        else if (motor.IsSprinting) rate *= 1.8f;
                    }
                    if (torch != null && torch.IsOn) rate *= 2.5f;
                    if (dist < 3f) rate = 10f;                               // right in front of him
                    suspicion += rate * 0.2f;
                    lastSuspect = p.position;
                }
                else suspicion -= 0.05f;
                suspicion = Mathf.Clamp01(suspicion);
            }

            if (suspicion >= 1f)
            {
                suspicion = 0f; investigating = false;
                if (PlayerWanted) StartFight(p, true); else Arrest(p);
                return;
            }
            if (suspicion >= 0.5f)
            {
                if (!investigating) { investigating = true; Shout("bark.katanyama.suspect"); if (arms != null) arms.Draw(true); }
                npc.MoveTo(lastSuspect, npc.WalkSpeed);
                if (arms != null) arms.AimAt(lastSuspect + Vector3.up * 1.2f, false);
                return;
            }
            if (investigating && suspicion < 0.25f)
            {
                investigating = false;
                Shout("bark.katanyama.nothing");
                if (arms != null) arms.Draw(false);
            }
            if (investigating) { npc.Hold(); return; }   // looking around where he lost him

            if (patrol == null || patrol.Length == 0 || nav == null || !nav.isOnNavMesh) return;
            if (nav.pathPending || nav.remainingDistance > 0.6f && nav.hasPath) return;
            if (patrolWait <= 0f) patrolWait = Time.time + Random.Range(2f, 5f);
            if (Time.time < patrolWait) { npc.Hold(); return; }
            patrolWait = 0f;
            patrolIndex = (patrolIndex + 1) % patrol.Length;
            Vector3 to = patrol[patrolIndex];
            if (NavMesh.SamplePosition(to, out NavMeshHit hit, 4f, NavMesh.AllAreas)) to = hit.position;
            npc.MoveTo(to, npc.WalkSpeed * 0.9f);
        }

        private void FightUpdate()
        {
            if (!TargetAlive()) { if (target != null && target.CompareTag("Player")) Shout("bark.fight.won"); EndFight(); return; }
            Vector3 to = target.position - transform.position; to.y = 0f;
            float dist = to.magnitude;
            bool sees = Senses.CanSee(transform, target, sightRange * 1.3f, 360f);
            if (sees) lastSeen = Time.time;
            if (Time.time - lastSeen > 12f || dist > 70f) { EndFight(); return; }
            Face(to);

            bool gun = arms != null && arms.Drawn && arms.HasGun;
            bool blade = arms != null && arms.Drawn && arms.HasBlade;
            if (gun)
            {
                Vector3 aimAt = target.position + Vector3.up * 1.3f;
                if (!sees || dist > 18f) { npc.MoveTo(target.position, npc.RunSpeed); arms.AimAt(aimAt, false); aimSince = Time.time; return; }
                if (dist < 4f)
                {
                    Vector3 back = transform.position - to.normalized * 4f;   // step back to shoot
                    npc.MoveTo(back, npc.WalkSpeed);
                }
                else npc.Hold();
                arms.AimAt(aimAt, true);
                if (Time.time - aimSince > Mathf.Lerp(1.2f, 0.4f, skill) && Time.time >= attackLock) arms.Fire(aimAt, skill);
                return;
            }

            float reach = blade ? 1.5f : 1.15f;
            if (dist > reach)
            {
                inStance = false;
                npc.MoveTo(target.position - to.normalized * (reach * 0.8f), dist > 4f ? npc.RunSpeed : npc.WalkSpeed * 1.3f);
                return;
            }
            npc.Hold();
            if (!blade && !inStance && Time.time >= attackLock) { Play("Idle", 0.2f); inStance = true; }
            if (Time.time < nextAttack || Time.time < attackLock) return;
            if (blade) { arms.Swing(target); nextAttack = Time.time + Random.Range(1.1f, 2f); return; }
            StartCoroutine(Punch());
        }

        private IEnumerator Punch()
        {
            float r = Random.value;
            string clip = r < 0.5f ? "Punching" : r < 0.8f ? "Hook Punch" : "Side Kick";
            float dmg = (r < 0.5f ? 8f : r < 0.8f ? 14f : 12f) * Mathf.Lerp(0.8f, 1.3f, skill);
            float hitAt = r < 0.5f ? 0.3f : r < 0.8f ? 0.45f : 0.5f;
            nextAttack = Time.time + Random.Range(0.9f, 1.8f) * Mathf.Lerp(1.3f, 0.8f, skill);
            inStance = false;
            Play(clip, 0.08f);
            yield return new WaitForSeconds(hitAt);
            if (state != State.Fight || target == null) yield break;
            Vector3 to = target.position - transform.position; to.y = 0f;
            if (to.magnitude > 1.6f || Vector3.Angle(transform.forward, to) > 55f) yield break;   // missed
            var pf = target.GetComponent<PlayerFists>();
            if (pf != null && pf.TryDefend(transform)) yield break;
            var other = target.GetComponent<NpcCombat>();
            if (other != null && other.TryDefend()) yield break;
            CombatEvents.Deal(target.GetComponentInParent<IDamageable>(), dmg, target.position + Vector3.up * 1.4f, to.normalized, null, gameObject, AssaultKind.Fist);
            PlayHitSound();
        }

        /// <summary>A punch is coming: sometimes block or dodge it (only when facing the attacker in a fight).</summary>
        public bool TryDefend()
        {
            if (state != State.Fight || Time.time < attackLock) return false;
            if (Random.value > Mathf.Lerp(0.15f, 0.45f, skill)) return false;
            Play(Random.value < 0.6f ? "Body Block" : "Dodging", 0.06f);
            attackLock = Time.time + 0.5f;
            inStance = false;
            return true;
        }

        private void SpectateUpdate()
        {
            if (Time.time - lastFightNoise > 7f) { Calm(); return; }
            Vector3 to = (Time.time - lastFightNoise < 1f ? lastFightAt : crowdCentre) - transform.position; to.y = 0f;
            bool arrived = nav != null && nav.isOnNavMesh && !nav.pathPending && nav.remainingDistance < 0.6f;
            if (!arrived) return;
            npc.Hold();
            Face(to);
            if (Time.time < nextShout) return;
            nextShout = Time.time + Random.Range(2.5f, 5f);
            float r = Random.value;
            Play(r < 0.45f ? "Cheering" : r < 0.8f ? "Clapping" : "Pointing", 0.2f);
            if (Random.value < 0.3f) Shout("bark.crowd");
        }

        /// <summary>Katanyama: "Stop! You're coming with us." Give up (E) or run, and they shoot.</summary>
        public void Arrest(Transform who)
        {
            if (state == State.Dead || state == State.Down) return;
            state = State.Threaten;
            target = who;
            arrestUntil = Time.time + 9f;
            if (arms != null) arms.Draw(true);
            lastShout = -99f;
            Shout("bark.katanyama.arrest");
            UI.HudMessages.Show("msg.katanyama_arrest");
        }

        private void ThreatenUpdate()
        {
            if (target == null) { Calm(); return; }
            if (faction == Faction.Katanyama && target == CombatEvents.Player)
            {
                float d = Vector3.Distance(target.position, transform.position);
                var lo = target.GetComponent<WeaponLoadout>();
                bool resisting = lo != null && lo.IsAiming && lo.Current != null && !lo.Current.IsMelee;
                if (d > 11f || resisting || Time.time > arrestUntil)
                {
                    PlayerWanted = true;
                    lastShout = -99f;
                    Shout("bark.katanyama.attack");
                    StartFight(target, true);
                    return;
                }
            }
            Vector3 to = target.position - transform.position; to.y = 0f;
            if (to.magnitude > 3f) npc.MoveTo(target.position - to.normalized * 2.5f, npc.WalkSpeed * 1.5f);
            else npc.Hold();
            Face(to);
            if (arms != null) arms.AimAt(target.position + Vector3.up * 1.3f, arms.HasGun);
            if (Time.time > nextShout) { nextShout = Time.time + Random.Range(3.5f, 5f); Play("Pointing", 0.2f); }
        }

        private bool TargetAlive()
        {
            if (target == null || !target.gameObject.activeInHierarchy) return false;
            var nh = target.GetComponent<NpcHealth>();
            if (nh != null) return !nh.IsDead && !(target.GetComponent<NpcCombat>()?.IsDown ?? false);
            var ph = target.GetComponent<Survival.Health>();
            return ph == null || !ph.IsDead;
        }

        private void Face(Vector3 dir)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), 420f * Time.deltaTime);
        }

        // ------------------------------------------------------------------ animation and voice

        private void Play(string stateName, float fade)
        {
            if (anim == null || !anim.isActiveAndEnabled) return;
            int h = Animator.StringToHash(stateName);
            if (anim.HasState(0, h)) anim.CrossFadeInFixedTime(h, fade, 0);
        }

        private void BackToLocomotion()
        {
            inStance = false;
            if (anim == null || !anim.isActiveAndEnabled) return;
            AnimatorStateInfo s = anim.GetCurrentAnimatorStateInfo(0);
            if (!s.IsName("Locomotion")) Play("Locomotion", 0.25f);
        }

        private static AudioClip[] punchSounds;
        private void PlayHitSound()
        {
            if (punchSounds == null) punchSounds = Resources.LoadAll<AudioClip>("FightAudio/Hits");
            if (punchSounds.Length == 0) return;
            AudioSource.PlayClipAtPoint(punchSounds[Random.Range(0, punchSounds.Length)], transform.position + Vector3.up * 1.4f, 0.9f);
        }

        private float lastShout = -99f;
        /// <summary>Say one of the bark lines (key.1 - key.3) above the head.</summary>
        public void Say(string key) { lastShout = -99f; Shout(key); }

        private void Shout(string key)
        {
            if (Time.time - lastShout < 4f) return;
            if (CombatEvents.Player != null && Vector3.Distance(CombatEvents.Player.position, transform.position) > 25f) return;
            lastShout = Time.time;
            if (DialogueRunner.Instance != null && !DialogueRunner.InCinematic)
                DialogueRunner.Instance.Bark(Localization.Loc.Get(speakerKey), Localization.Loc.Get(key + "." + Random.Range(1, 4)), 2.5f);
        }
    }
}

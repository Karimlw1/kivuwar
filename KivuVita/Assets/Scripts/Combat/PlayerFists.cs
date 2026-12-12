using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using KivuVita.Cameras;
using KivuVita.NPC;
using KivuVita.Player;
using KivuVita.Weapons;

namespace KivuVita.Combat
{
    /// <summary>
    /// Lwano fights with his fists when no weapon is out (H holsters).
    /// Left mouse = punch (jab, then hook), Z = kick, right mouse (hold) = block, Q = dodge.
    /// Gamepad: right trigger punch, left trigger block, right stick press = kick.
    /// </summary>
    public class PlayerFists : MonoBehaviour
    {
        [SerializeField] private float jabDamage = 10f, hookDamage = 17f, kickDamage = 14f;

        private PlayerInputReader input;
        private WeaponLoadout loadout;
        private Animator anim;
        private CameraModeController cam;
        private float next, dodgeUntil, blockAnimAt;
        private int combo;
        private bool blocking;
        private static readonly System.Collections.Generic.Dictionary<string, AudioClip[]> Sounds = new System.Collections.Generic.Dictionary<string, AudioClip[]>();

        public bool Blocking => blocking;

        private void Start()
        {
            input = GetComponent<PlayerInputReader>();
            loadout = GetComponent<WeaponLoadout>();
            anim = GetComponentInChildren<Animator>();
            cam = FindFirstObjectByType<CameraModeController>();
            if (GetComponent<PlayerDamageable>() == null) gameObject.AddComponent<PlayerDamageable>();
        }

        private void Update()
        {
            bool free = input != null && input.GameplayEnabled && input.CursorLocked && !Dialogue.DialogueRunner.InCinematic
                        && (loadout == null || loadout.Current == null);
            Mouse m = Mouse.current; Keyboard k = Keyboard.current; Gamepad g = Gamepad.current;
            bool blockHeld = free && ((m != null && m.rightButton.isPressed) || (g != null && g.leftTrigger.isPressed));
            if (blockHeld && (!blocking || Time.time - blockAnimAt > 0.9f)) { Play("Body Block", 0.08f); blockAnimAt = Time.time; }
            blocking = blockHeld;
            if (!free || blocking || Time.time < next) return;

            if (k != null && k.qKey.wasPressedThisFrame)
            {
                Play("Dodging", 0.06f);
                dodgeUntil = Time.time + 0.55f;
                next = Time.time + 0.7f;
                return;
            }
            bool punch = (m != null && m.leftButton.wasPressedThisFrame) || (g != null && g.rightTrigger.wasPressedThisFrame);
            bool kick = (k != null && k.zKey.wasPressedThisFrame) || (g != null && g.rightStickButton.wasPressedThisFrame);
            if (kick) StartCoroutine(Strike("Side Kick", kickDamage, 0.45f, 1.35f, 1.0f));
            else if (punch)
            {
                bool hook = combo % 2 == 1;
                combo++;
                if (hook) StartCoroutine(Strike("Hook Punch", hookDamage, 0.4f, 1.15f, 0.75f));
                else StartCoroutine(Strike("Punching", jabDamage, 0.25f, 1.1f, 0.45f));
            }
        }

        private IEnumerator Strike(string clip, float damage, float hitAt, float reach, float cooldown)
        {
            next = Time.time + cooldown;
            // Punch where the camera looks.
            Transform c = cam != null ? cam.transform : (Camera.main != null ? Camera.main.transform : null);
            if (c != null)
            {
                Vector3 f = c.forward; f.y = 0f;
                if (f.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(f);
            }
            Play(clip, 0.06f);
            Sound("FightAudio/Swing", 0.5f);
            yield return new WaitForSeconds(hitAt);
            Vector3 from = transform.position + Vector3.up * 1.3f;
            Vector3 dir = transform.forward;
            foreach (RaycastHit h in Physics.SphereCastAll(from - dir * 0.2f, 0.4f, dir, reach, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider.transform.IsChildOf(transform)) continue;
                IDamageable target = h.collider.GetComponentInParent<IDamageable>();
                if (target == null) continue;
                var comp = target as Component;
                var npc = comp != null ? comp.GetComponent<NpcCombat>() : null;
                if (npc != null && npc.TryDefend()) { Sound("FightAudio/Block", 0.7f); yield break; }
                Vector3 p = h.point == Vector3.zero ? from + dir * 0.6f : h.point;
                CombatEvents.Deal(target, damage, p, dir, h.collider, gameObject, AssaultKind.Fist);
                Sound("FightAudio/Hits", 1f);
                if (cam != null) cam.AddShake(0.06f);
                yield break;
            }
        }

        /// <summary>An NPC's punch is coming in: blocked or dodged?</summary>
        public bool TryDefend(Transform attacker)
        {
            if (Time.time < dodgeUntil) return true;
            if (!blocking || attacker == null) return false;
            Vector3 to = attacker.position - transform.position; to.y = 0f;
            if (Vector3.Angle(transform.forward, to) > 75f) return false;
            Play("Body Block", 0.05f);
            Sound("FightAudio/Block", 0.7f);
            return true;
        }

        private void Play(string state, float fade)
        {
            if (anim == null) return;
            int h = Animator.StringToHash(state);
            if (anim.HasState(0, h)) anim.CrossFadeInFixedTime(h, fade, 0);
        }

        private void Sound(string path, float volume)
        {
            if (!Sounds.TryGetValue(path, out AudioClip[] clips)) Sounds[path] = clips = Resources.LoadAll<AudioClip>(path);
            if (clips.Length == 0) return;
            AudioSource.PlayClipAtPoint(clips[Random.Range(0, clips.Length)], transform.position + Vector3.up * 1.4f, volume);
        }
    }
}

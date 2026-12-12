using UnityEngine;
using KivuVita.Cameras;
using KivuVita.Weapons;

namespace KivuVita.Combat
{
    /// <summary>Lwano can be hit by fists, blades and bullets (forwards to his Health).</summary>
    public class PlayerDamageable : MonoBehaviour, IDamageable
    {
        // Static state lives on when the scene reloads (death, failed mission, loading a save): start clean.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void HookStaticReset()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= ResetOnLoad;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += ResetOnLoad;
        }
        private static void ResetOnLoad(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m) => ResetForReload();
        private static void ResetForReload() { DamageTaken = 1f; }

        private Survival.Health health;
        private PlayerFists fists;
        private Animator anim;
        private CameraModeController cam;

        public bool IsFlesh => true;
        /// <summary>Settings difficulty: how much damage Lwano takes.</summary>
        public static float DamageTaken = 1f;
        /// <summary>Lwano was hurt; where the attack came from (sensor HUD shows a red marker).</summary>
        public static event System.Action<Vector3> HitFrom;

        private void Start()
        {
            health = GetComponent<Survival.Health>();
            fists = GetComponent<PlayerFists>();
            anim = GetComponentInChildren<Animator>();
            cam = FindFirstObjectByType<CameraModeController>();
        }

        public void TakeHit(float damage, Vector3 point, Vector3 direction, Collider part)
        {
            if (health == null || health.IsDead) return;
            AssaultKind kind = CombatEvents.CurrentKind;
            if (kind == AssaultKind.Blade && fists != null && fists.Blocking) damage *= 0.5f;
            if (kind == AssaultKind.Gun) damage *= 0.6f;
            health.Damage(damage * DamageTaken);
            Vector3 from = CombatEvents.CurrentAttacker != null ? CombatEvents.CurrentAttacker.transform.position : point - direction * 5f;
            HitFrom?.Invoke(from);
            if (kind == AssaultKind.Fist && health.Normalized <= 0.5f) CombatEvents.MakeNoise(transform.position, 22f, CombatEvents.CurrentAttacker, AssaultKind.Fist);
            KivuVita.Settings.GameSettings.Rumble(kind == AssaultKind.Gun ? 0.6f : 0.35f, kind == AssaultKind.Gun ? 0.8f : 0.4f, 0.18f);
            if (cam != null) cam.AddShake(kind == AssaultKind.Gun ? 0.25f : 0.12f);
            if (anim != null && kind != AssaultKind.Gun)
            {
                int h = Animator.StringToHash(damage > 13f ? "Stunned" : "Taking Punch");
                if (anim.HasState(0, h)) anim.CrossFadeInFixedTime(h, 0.06f, 0);
            }
        }
    }
}

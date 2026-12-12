using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using KivuVita.World;

namespace KivuVita.NPC
{
    /// <summary>
    /// Keeps the town light on the computer: people far from Lwano are switched off, and late at night most
    /// townsfolk go inside (they come back in the morning). Plays crowd panic when the alarm goes off.
    /// Dev key: F10 = alarm at Lwano's position, Shift+F10 = calm down.
    /// </summary>
    public class NpcPopulation : MonoBehaviour
    {
        // Static state lives on when the scene reloads (death, failed mission, loading a save): start clean.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void HookStaticReset()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= ResetOnLoad;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += ResetOnLoad;
        }
        private static void ResetOnLoad(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m) => ResetForReload();
        private static void ResetForReload() { KeepActive.Clear(); KeepHidden.Clear(); }

        [SerializeField] private float activeDistance = 55f;
        [Tooltip("People are only switched on or off out of sight, at least this far away.")]
        [SerializeField] private float popDistance = 22f;
        [SerializeField] private Vector2 insideHours = new Vector2(22f, 5f);
        [SerializeField] private AudioClip[] panicSounds;
        [SerializeField] private bool devKeys = true;

        private readonly List<NpcAgent> people = new List<NpcAgent>();
        /// <summary>People who must stay switched on wherever they are (Omari and Jeanbeck when called).</summary>
        /// <summary>Settings: how far away people stay switched on (more = livelier, slower).</summary>
        public static float DistanceOverride = -1f;
        public static readonly HashSet<NpcAgent> KeepActive = new HashSet<NpcAgent>();
        /// <summary>People who are inside their house (switched off until they come out).</summary>
        public static readonly HashSet<NpcAgent> KeepHidden = new HashSet<NpcAgent>();
        private Transform player;
        private float tick;

        private void Start()
        {
            people.AddRange(GetComponentsInChildren<NpcAgent>(true));
            GameObject p = GameObject.FindWithTag("Player");
            if (p == null) p = GameObject.Find("Player_Lwano");
            player = p != null ? p.transform : null;
            TownAlarm.Raised += OnAlarm;
        }

        private void OnDestroy() => TownAlarm.Raised -= OnAlarm;

        private void Update()
        {
            if (devKeys && Keyboard.current != null && Keyboard.current.f10Key.wasPressedThisFrame && player != null)
            {
                if (Keyboard.current.shiftKey.isPressed) TownAlarm.CalmDown();
                else TownAlarm.Raise(player.position + player.forward * 8f, 80f);
            }

            tick -= Time.deltaTime;
            if (tick > 0f || player == null) return;
            tick = 0.5f;

            float h = TimeOfDay.Instance != null ? TimeOfDay.Instance.Hour : 19f;
            bool lateNight = h >= insideHours.x || h < insideHours.y;
            foreach (NpcAgent n in people)
            {
                if (n == null || KeepActive.Contains(n) || KeepHidden.Contains(n)) continue;
                float d = Vector3.Distance(n.transform.position, player.position);
                float range = DistanceOverride > 0f ? DistanceOverride : activeDistance;
                bool want = d < range && !(lateNight && n.GoesInsideAtNight && !TownAlarm.Active);
                if (want == n.gameObject.activeSelf) continue;
                if (d > popDistance || (!want && d > range)) n.gameObject.SetActive(want);
            }
        }

        private void OnAlarm(Vector3 origin, float radius)
        {
            if (panicSounds == null || panicSounds.Length == 0) return;
            AudioSource.PlayClipAtPoint(panicSounds[Random.Range(0, panicSounds.Length)], origin + Vector3.up, 0.9f);
        }
    }
}

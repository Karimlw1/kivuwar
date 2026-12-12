using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using KivuVita.Combat;
using KivuVita.Localization;
using KivuVita.NPC;
using KivuVita.Player;

namespace KivuVita.Life
{
    /// <summary>
    /// A house Lwano can walk into (E at the door). Inside is a real room; whoever lives there and is home
    /// is inside too, and is not happy to see a stranger: the brave throw him out, the others beg or shout.
    /// The same component on the inside doorway takes him back out.
    /// </summary>
    public class HomeDoor : MonoBehaviour, IInteractable, IPromptText
    {
        // Static state lives on when the scene reloads (death, failed mission, loading a save): start clean.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void HookStaticReset()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= ResetOnLoad;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += ResetOnLoad;
        }
        private static void ResetOnLoad(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m) => ResetForReload();
        private static void ResetForReload() { current = null; }

        [SerializeField] private bool isExit;
        [Tooltip("Outside the front door (where Lwano stands and where people come out).")]
        [SerializeField] private Vector3 doorPoint;
        [SerializeField] private float doorYaw;

        private static HomeDoor current;           // the house Lwano is in
        private static HomeInterior interior;
        private static readonly List<NpcLife> guests = new List<NpcLife>();
        private static CanvasGroup fade;
        private static bool busy;
        [SerializeField] private List<NpcLife> residents = new List<NpcLife>();

        public Vector3 DoorPoint => doorPoint;
        public float DoorYaw => doorYaw;
        public static bool PlayerInside => current != null;
        public List<NpcLife> Residents => residents;

        public void Setup(Vector3 point, float yaw, bool exit) { doorPoint = point; doorYaw = yaw; isExit = exit; }
        public void AddResident(NpcLife who) { if (!residents.Contains(who)) residents.Add(who); }

        public string GetPromptKey() => isExit ? "interact.leave_house" : "interact.enter_house";
        public string GetPromptText() => Loc.Get(GetPromptKey());

        public bool CanInteract(Interactor interactor)
        {
            if (busy || interactor == null || Dialogue.DialogueRunner.InCinematic) return false;
            if (isExit) return current != null;
            if (current != null) return false;
            Vector3 p = interactor.transform.position;
            return Vector3.Distance(new Vector3(p.x, doorPoint.y, p.z), doorPoint) < 2.6f;
        }

        public void Interact(Interactor interactor)
        {
            if (busy) return;
            var motor = interactor.GetComponentInParent<PlayerMotor>();
            if (motor == null) return;
            if (isExit) StaticRunner.Run(Leave(motor));
            else StaticRunner.Run(Enter(this, motor));
        }

        // ------------------------------------------------------------------ in and out

        private static IEnumerator Enter(HomeDoor house, PlayerMotor motor)
        {
            if (interior == null) interior = FindFirstObjectByType<HomeInterior>(FindObjectsInactive.Include);
            if (interior == null) yield break;
            busy = true;
            yield return Fade(1f);
            current = house;
            motor.Teleport(interior.PlayerSpot, interior.PlayerYaw);

            // Who is home: everyone who lives here and is inside, plus (by day) the homebodies.
            guests.Clear();
            float hour = World.TimeOfDay.Instance != null ? World.TimeOfDay.Instance.Hour : 12f;
            foreach (NpcLife r in house.residents)
            {
                if (r == null || r.GetComponent<NpcHealth>().IsDead) continue;
                bool home = r.Inside || (r.Homebody && Random.value < 0.6f && !r.gameObject.activeSelf);
                if (!home || guests.Count >= interior.Spots.Length) continue;
                guests.Add(r);
            }
            for (int i = 0; i < guests.Count; i++)
            {
                NpcLife g = guests[i];
                NpcPopulation.KeepActive.Add(g.GetComponent<NpcAgent>());
                LifeDirector.Show(g);
                g.gameObject.SetActive(true);
                var agent = g.GetComponent<UnityEngine.AI.NavMeshAgent>();
                Vector3 at = interior.Spots[i];
                g.transform.position = at;
                if (agent != null && agent.isOnNavMesh) agent.Warp(at);
                g.transform.rotation = Quaternion.LookRotation(interior.PlayerSpot - at, Vector3.up);
                g.GetComponent<NpcAgent>().Hold();
            }
            yield return Fade(0f);
            busy = false;
            yield return new WaitForSeconds(0.6f);
            // A stranger in the house.
            if (guests.Count > 0) PlayerRep.SawAssault();
            foreach (NpcLife g in guests)
            {
                var fight = g.GetComponent<NpcCombat>();
                if (fight != null) fight.Intruder(motor.transform, guests.Count);
            }
        }

        private static IEnumerator Leave(PlayerMotor motor)
        {
            HomeDoor house = current;
            if (house == null) yield break;
            busy = true;
            yield return Fade(1f);
            Vector3 outside = house.doorPoint - Quaternion.Euler(0f, house.doorYaw, 0f) * Vector3.forward * 0.6f;
            motor.Teleport(outside, house.doorYaw + 180f);
            foreach (NpcLife g in guests)
            {
                if (g == null || g.GetComponent<NpcHealth>().IsDead) continue;
                var fight = g.GetComponent<NpcCombat>();
                if (fight != null) fight.Calm();
                NpcPopulation.KeepActive.Remove(g.GetComponent<NpcAgent>());
                LifeDirector.SendInside(g);   // back to their place inside the house
            }
            guests.Clear();
            current = null;
            yield return Fade(0f);
            busy = false;
        }

        private static IEnumerator Fade(float to)
        {
            if (fade == null)
            {
                var go = new GameObject("Door_Fade", typeof(Canvas), typeof(CanvasGroup));
                DontDestroyOnLoad(go);
                go.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                go.GetComponent<Canvas>().sortingOrder = 200;
                fade = go.GetComponent<CanvasGroup>();
                fade.blocksRaycasts = false;
                var img = new GameObject("Black", typeof(RectTransform), typeof(Image));
                img.transform.SetParent(go.transform, false);
                var rt = (RectTransform)img.transform;
                rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
                img.GetComponent<Image>().color = Color.black;
                fade.alpha = 0f;
            }
            while (!Mathf.Approximately(fade.alpha, to))
            {
                fade.alpha = Mathf.MoveTowards(fade.alpha, to, Time.unscaledDeltaTime * 3f);
                yield return null;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { current = null; interior = null; guests.Clear(); busy = false; }

        /// <summary>Runs the door coroutines even if the door object gets switched off.</summary>
        private class StaticRunner : MonoBehaviour
        {
            private static StaticRunner instance;
            public static void Run(IEnumerator routine)
            {
                if (instance == null) { var go = new GameObject("HomeDoor_Runner"); DontDestroyOnLoad(go); instance = go.AddComponent<StaticRunner>(); }
                instance.StartCoroutine(routine);
            }
        }
    }
}

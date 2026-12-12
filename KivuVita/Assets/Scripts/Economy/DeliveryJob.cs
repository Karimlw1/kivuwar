using UnityEngine;
using KivuVita.Localization;
using KivuVita.Story;
using KivuVita.UI;

namespace KivuVita.Economy
{
    /// <summary>
    /// Work: carry a package from one vendor to another before the time runs out. Pays $10-20 (more for far ones).
    /// Uses the objective marker, then gives the story objective back.
    /// </summary>
    public static class DeliveryJob
    {
        // Static state lives on when the scene reloads (death, failed mission, loading a save): start clean.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void HookStaticReset()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= ResetOnLoad;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += ResetOnLoad;
        }
        private static void ResetOnLoad(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m) => ResetForReload();
        private static void ResetForReload() { from = null; to = null; }

        private static VendorShop from, to;
        private static float deadline;
        private static int pay;
        private static string savedObjective, savedTarget;

        public static bool Active => to != null;
        public static bool IsTarget(VendorShop v) => to != null && v == to;

        public static void Offer(VendorShop giver)
        {
            if (Active) { HudMessages.Show("msg.job_busy"); return; }
            VendorShop[] all = Object.FindObjectsByType<VendorShop>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            VendorShop best = null; float bestScore = -1f;
            foreach (VendorShop v in all)
            {
                if (v == giver) continue;
                float d = Vector3.Distance(v.transform.position, giver.transform.position);
                if (d < 25f || d > 160f) continue;
                float score = Random.value * 50f + Mathf.Min(d, 100f);
                if (score > bestScore) { bestScore = score; best = v; }
            }
            if (best == null) { HudMessages.Show("msg.job_none"); return; }
            from = giver; to = best;
            float dist = Vector3.Distance(from.transform.position, to.transform.position);
            pay = Mathf.RoundToInt(Mathf.Lerp(10f, 20f, Mathf.InverseLerp(25f, 140f, dist)));
            deadline = Time.time + 60f + dist * 2.2f;
            ObjectiveManager om = ObjectiveManager.Instance;
            if (om != null)
            {
                savedObjective = om.CurrentId; savedTarget = om.TargetName;
                om.Set("job_delivery", to.name);
            }
            HudMessages.ShowText(string.Format(Loc.Get("msg.job_taken"), Wallet.Format(pay), Mathf.RoundToInt(deadline - Time.time)));
            Ticker.Ensure();
        }

        public static void Deliver(VendorShop at)
        {
            if (!IsTarget(at)) return;
            bool late = Time.time > deadline;
            int earned = late ? Mathf.Max(3, pay / 3) : pay;
            Finish();
            if (Wallet.Instance != null) Wallet.Instance.Add(earned, late ? "job.paid_late" : "job.paid");
        }

        public static void Cancel(string reasonKey)
        {
            if (!Active) return;
            Finish();
            HudMessages.Show(reasonKey);
        }

        private static void Finish()
        {
            to = null; from = null;
            ObjectiveManager om = ObjectiveManager.Instance;
            if (om != null && om.IsCurrent("job_delivery"))
            {
                if (!string.IsNullOrEmpty(savedObjective)) om.Set(savedObjective, savedTarget);
                else om.Complete("job_delivery");
            }
        }

        /// <summary>Gives up the job if the receiver dies or the time runs far out.</summary>
        private class Ticker : MonoBehaviour
        {
            private static Ticker instance;
            public static void Ensure()
            {
                if (instance != null) return;
                var go = new GameObject("DeliveryJob_Ticker");
                Object.DontDestroyOnLoad(go);
                instance = go.AddComponent<Ticker>();
            }

            private void Update()
            {
                if (!Active) return;
                var h = to.GetComponent<NPC.NpcHealth>();
                if (h != null && h.IsDead) { Cancel("msg.job_failed"); return; }
                if (Time.time > deadline + 120f) Cancel("msg.job_failed");
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { from = null; to = null; savedObjective = null; savedTarget = null; }
    }
}

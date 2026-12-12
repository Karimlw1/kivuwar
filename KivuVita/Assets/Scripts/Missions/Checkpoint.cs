using UnityEngine;
using KivuVita.Saving;
using KivuVita.UI;

namespace KivuVita.Missions
{
    /// <summary>
    /// An invisible trigger area. The first time Lwano walks in, the game saves.
    /// Needs a Collider with "Is Trigger" ticked.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class Checkpoint : MonoBehaviour
    {
        [SerializeField] private bool onlyOnce = true;

        private bool used;

        private void Reset()
        {
            GetComponent<Collider>().isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (used && onlyOnce) return;
            if (!other.CompareTag("Player")) return;
            if (SaveManager.Instance == null) return;

            used = true;
            SaveManager.Instance.Save(false);
            HudMessages.Show("msg.checkpoint");
        }
    }
}

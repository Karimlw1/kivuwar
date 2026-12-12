using UnityEngine;

namespace KivuVita.Story
{
    /// <summary>
    /// An invisible area: when Lwano walks in (while the right objective is active, if one is set), it completes
    /// that objective and/or runs story commands (see StoryCommands), then optionally starts a dialogue.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class ObjectiveZone : MonoBehaviour
    {
        [Tooltip("Only reacts while this objective is the current one (empty = always).")]
        [SerializeField] private string whileObjective;
        [SerializeField] private bool completeIt = true;
        [Tooltip("Story commands to run, e.g. objective:talk_omari@Omari;flag:arrived")]
        [SerializeField] private string run;
        [SerializeField] private string startDialogue;
        [SerializeField] private bool once = true;
        [Tooltip("Where Lwano stands for the scene (the screen fades while he is moved), and what he faces.")]
        [SerializeField] private bool placePlayer;
        [SerializeField] private Vector3 standAt;
        [SerializeField] private Vector3 faceTowards;
        private bool used;

        public void Setup(string objective, bool complete, string commands, string dialogue = null)
        {
            whileObjective = objective; completeIt = complete; run = commands; startDialogue = dialogue;
        }

        public void PlacePlayer(Vector3 stand, Vector3 face)
        {
            placePlayer = true; standAt = stand; faceTowards = face;
        }

        private void Reset() => GetComponent<Collider>().isTrigger = true;

        private void OnTriggerEnter(Collider other)
        {
            if (other.CompareTag("Player")) Fire();
        }

        private float nextCheck;
        private static Transform player;

        /// <summary>
        /// Back-up for the trigger: a few times a second, is Lwano standing inside the area (seen from above, with
        /// some height tolerance)? Physics triggers can miss (teleports, slopes, a controller switched off and on).
        /// </summary>
        private void Update()
        {
            if ((used && once) || Time.time < nextCheck) return;
            nextCheck = Time.time + 0.2f;
            if (player == null) { var p = GameObject.FindWithTag("Player"); if (p == null) return; player = p.transform; }
            if (!player.gameObject.activeInHierarchy) return;
            Bounds b = GetComponent<Collider>().bounds;
            Vector3 at = player.position;
            if (at.x < b.min.x || at.x > b.max.x || at.z < b.min.z || at.z > b.max.z) return;
            if (at.y < b.min.y - 3f || at.y > b.max.y + 3f) return;
            Fire();
        }

        private float nextNote;

        private void OnEnable() => KivuVita.Saving.SaveManager.Restored += OnRestored;
        private void OnDisable() => KivuVita.Saving.SaveManager.Restored -= OnRestored;

        /// <summary>Back at a checkpoint: a scene that belongs to the objective we are back on can play again.</summary>
        private void OnRestored()
        {
            if (ObjectiveManager.Instance != null && !string.IsNullOrEmpty(whileObjective) && ObjectiveManager.Instance.IsCurrent(whileObjective)) used = false;
        }

        /// <summary>Lwano is inside but the zone can't fire: say why in the Console (at most every 5 s).</summary>
        private void Note(string why)
        {
            if (Time.time < nextNote) return;
            nextNote = Time.time + 5f;
            Debug.Log($"[NSG] {name}: Lwano is inside but nothing starts: {why}");
        }

        private void Fire()
        {
            if (used && once) return;
            if (ObjectiveManager.Instance == null) { Note("no ObjectiveManager in the scene"); return; }
            if (!string.IsNullOrEmpty(whileObjective) && !ObjectiveManager.Instance.IsCurrent(whileObjective))
            {
                if (!string.IsNullOrEmpty(startDialogue)) Note($"waits for objective '{whileObjective}', current is '{ObjectiveManager.Instance.CurrentId}'");
                return;
            }
            var runner = KivuVita.Dialogue.DialogueRunner.Instance;
            if (!string.IsNullOrEmpty(startDialogue) && runner == null) { Note("no DialogueRunner in the scene"); return; }
            if (!string.IsNullOrEmpty(startDialogue) && runner.IsPlaying) { Note("another conversation is still playing"); return; }   // try again when it ends
            Debug.Log($"[NSG] {name}: starts ({startDialogue})");
            used = true;
            if (completeIt && !string.IsNullOrEmpty(whileObjective)) ObjectiveManager.Instance.Complete(whileObjective);
            StoryCommands.Run(run);
            if (!string.IsNullOrEmpty(startDialogue) && runner != null)
            {
                if (placePlayer) runner.Play(startDialogue, null, standAt, faceTowards);
                else runner.Play(startDialogue);
            }
        }
    }
}

using UnityEngine;
using KivuVita.Player;

namespace KivuVita.Environment
{
    /// <summary>
    /// A hinged door. Put this on an empty GameObject at the hinge;
    /// the door panel (with its collider) is a child that extends along the hinge's local +X.
    /// The door opens away from the player.
    /// </summary>
    public class Door : MonoBehaviour, IInteractable
    {
        [SerializeField] private float openAngle = 100f;
        [Tooltip("Degrees per second.")]
        [SerializeField] private float swingSpeed = 160f;
        [SerializeField] private bool isLocked = false;
        [SerializeField] private bool openAwayFromPlayer = true;

        [Header("Prompt keys")]
        [SerializeField] private string openKey = "interact.door.open";
        [SerializeField] private string closeKey = "interact.door.close";
        [SerializeField] private string lockedKey = "interact.door.locked";

        [Header("Audio (optional)")]
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip openClip;
        [SerializeField] private AudioClip closeClip;
        [SerializeField] private AudioClip lockedClip;

        private Quaternion closedRotation;
        private bool isOpen;
        private float openSign = 1f;

        public bool IsOpen => isOpen;
        public bool IsLocked => isLocked;

        private void Awake()
        {
            closedRotation = transform.localRotation;
        }

        private void Update()
        {
            Quaternion target = closedRotation * Quaternion.Euler(0f, isOpen ? openAngle * openSign : 0f, 0f);
            if (transform.localRotation != target)
            {
                transform.localRotation = Quaternion.RotateTowards(transform.localRotation, target, swingSpeed * Time.deltaTime);
            }
        }

        public string GetPromptKey()
        {
            if (isLocked) return lockedKey;
            return isOpen ? closeKey : openKey;
        }

        public bool CanInteract(Interactor interactor) => true;

        public void Interact(Interactor interactor)
        {
            if (isLocked)
            {
                Play(lockedClip);
                return;
            }

            if (!isOpen && openAwayFromPlayer && interactor != null)
            {
                // A positive angle swings the panel toward the hinge's -Z side.
                Vector3 toPlayer = interactor.transform.position - transform.position;
                openSign = Vector3.Dot(toPlayer, transform.forward) > 0f ? 1f : -1f;
            }

            isOpen = !isOpen;
            Play(isOpen ? openClip : closeClip);
        }

        /// <summary>Used by story scripts to lock or unlock the door.</summary>
        public void SetLocked(bool locked)
        {
            isLocked = locked;
        }

        /// <summary>Used by story scripts to open or close the door without the player.</summary>
        public void SetOpen(bool open)
        {
            isOpen = open;
        }

        private void Play(AudioClip clip)
        {
            if (audioSource != null && clip != null)
            {
                audioSource.PlayOneShot(clip);
            }
        }
    }
}

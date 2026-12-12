using UnityEngine;
using KivuVita.Cameras;

namespace KivuVita.Player
{
    /// <summary>
    /// Finds the interactable object under the centre of the screen and uses it when the player presses Interact.
    /// Works in both camera modes: in third person the reach is still measured from Lwano's head.
    /// </summary>
    public class Interactor : MonoBehaviour
    {
        [SerializeField] private PlayerInputReader input;
        [SerializeField] private CameraModeController cameraController;
        [Tooltip("Lwano's head (use the first-person camera anchor). Reach is measured from here.")]
        [SerializeField] private Transform head;
        [SerializeField] private float reach = 2.2f;
        [Tooltip("Layers that can be interacted with or block the view. Exclude the player's layer.")]
        [SerializeField] private LayerMask interactionMask = ~(1 << 2);

        /// <summary>The object currently in focus, or null.</summary>
        public IInteractable Current { get; private set; }

        public Transform Head => head != null ? head : transform;

        /// <summary>Raised after the player uses something (animation uses it).</summary>
        public event System.Action<IInteractable> Interacted;

        private void Update()
        {
            Current = FindTarget();

            if (Current != null && input != null && input.InteractPressed && Current.CanInteract(this))
            {
                IInteractable used = Current;
                used.Interact(this);
                Interacted?.Invoke(used);
            }
        }

        private IInteractable FindTarget()
        {
            if (cameraController == null || cameraController.HasStoryOverride) return null;
            if (input != null && !input.GameplayEnabled) return null;

            Transform cam = cameraController.transform;
            float extra = cameraController.IsFirstPerson ? 0f : Vector3.Distance(cam.position, Head.position);

            if (!Physics.Raycast(cam.position, cam.forward, out RaycastHit hit, reach + extra, interactionMask, QueryTriggerInteraction.Ignore))
            {
                return null;
            }

            if (Vector3.Distance(hit.point, Head.position) > reach + 0.25f)
            {
                return null;
            }

            return hit.collider.GetComponentInParent<IInteractable>();
        }
    }
}

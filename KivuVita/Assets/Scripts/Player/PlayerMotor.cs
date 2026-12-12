using UnityEngine;
using KivuVita.Cameras;
using KivuVita.Survival;

namespace KivuVita.Player
{
    /// <summary>
    /// Moves Lwano: walking, running, crouching, jumping and gravity.
    /// Movement is relative to the camera direction.
    /// In first person the body faces where the camera looks;
    /// in third person the body turns toward the direction of movement.
    /// The GameObject's pivot must be at the feet.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMotor : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private PlayerInputReader input;
        [SerializeField] private CameraModeController cameraController;
        [SerializeField] private Stamina stamina;
        [Tooltip("First-person camera position. Moves down when crouching.")]
        [SerializeField] private Transform firstPersonAnchor;
        [Tooltip("Third-person orbit point. Moves down when crouching.")]
        [SerializeField] private Transform thirdPersonPivot;
        [Tooltip("Temporary body mesh. Squashed when crouching. Leave empty once a real animated model is used.")]
        [SerializeField] private Transform bodyVisual;

        [Header("Speeds (metres per second)")]
        [SerializeField] private float walkSpeed = 2.2f;
        [SerializeField] private float runSpeed = 4.6f;
        [SerializeField] private float crouchSpeed = 1.2f;
        #pragma warning disable 0414
        [SerializeField] private float exhaustedSpeedMultiplier = 1f;   // no longer used: exhausted = no sprint, normal walk
#pragma warning restore 0414
        [SerializeField] private float groundAcceleration = 14f;
        [SerializeField] private float airAcceleration = 3f;
        [SerializeField] private float turnSpeed = 12f;

        [Header("Jump and gravity")]
        [SerializeField] private float jumpHeight = 0.9f;
        [SerializeField] private float gravity = -20f;

        [Header("Crouch")]
        [SerializeField] private float standHeight = 1.8f;
        [SerializeField] private float crouchHeight = 1.1f;
        [SerializeField] private float crouchTransitionSpeed = 6f;
        [Tooltip("Layers checked above the head before standing up.")]
        [SerializeField] private LayerMask ceilingMask = ~(1 << 2);

        [Header("Stamina costs")]
        [SerializeField] private float sprintCostPerSecond = 16f;
        [SerializeField] private float jumpCost = 10f;

        private CharacterController controller;
        private Vector3 horizontalVelocity;
        private float verticalVelocity;
        private bool isCrouching;
        private bool isSprinting;
        private bool movementEnabled = true;
        private float currentHeight;

        private float firstPersonAnchorDrop;
        private float thirdPersonPivotDrop;
        private Vector3 bodyBaseScale;
        private Vector3 bodyBasePosition;

        public bool IsGrounded => controller != null && controller.isGrounded;
        public bool IsCrouching => isCrouching;
        public bool IsSprinting => isSprinting;
        public float HorizontalSpeed => horizontalVelocity.magnitude;
        public float NormalizedSpeed => runSpeed > 0f ? HorizontalSpeed / runSpeed : 0f;
        public bool MovementEnabled => movementEnabled;

        /// <summary>Raised on the frame Lwano leaves the ground in a jump (animation uses it).</summary>
        public event System.Action Jumped;

        private void Awake()
        {
            controller = GetComponent<CharacterController>();

            // Remember how far below the top of the head each camera point sits,
            // so they move down correctly while crouching.
            if (firstPersonAnchor != null) firstPersonAnchorDrop = standHeight - firstPersonAnchor.localPosition.y;
            if (thirdPersonPivot != null) thirdPersonPivotDrop = standHeight - thirdPersonPivot.localPosition.y;
            if (bodyVisual != null)
            {
                bodyBaseScale = bodyVisual.localScale;
                bodyBasePosition = bodyVisual.localPosition;
            }

            currentHeight = standHeight;
            ApplyHeight(currentHeight);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            bool grounded = controller.isGrounded;
            bool canAct = movementEnabled && input != null;

            if (grounded && verticalVelocity < 0f)
            {
                verticalVelocity = -2f; // keeps the controller pressed onto slopes and steps
            }

            Vector2 move = canAct ? input.Move : Vector2.zero;
            if (move.sqrMagnitude > 1f) move.Normalize();

            // Crouch toggle. Only stand up if there is room above the head.
            if (canAct && input.CrouchPressed)
            {
                if (!isCrouching) isCrouching = true;
                else if (HasHeadroom()) isCrouching = false;
            }

            // Sprint only while moving forward, standing, and with stamina.
            bool wantsSprint = canAct && input.SprintHeld && move.y > 0.1f && !isCrouching;
            isSprinting = wantsSprint && (stamina == null || stamina.CanSprint);
            if (isSprinting && stamina != null)
            {
                stamina.Drain(sprintCostPerSecond * dt);
            }

            float speed = isCrouching ? crouchSpeed : (isSprinting ? runSpeed : walkSpeed);
            // Out of breath: no sprinting until stamina is back (Stamina.CanSprint), but he still walks at a normal pace.

            float yaw = cameraController != null ? cameraController.Yaw : transform.eulerAngles.y;
            Vector3 desiredVelocity = Quaternion.Euler(0f, yaw, 0f) * new Vector3(move.x, 0f, move.y) * speed;
            float acceleration = grounded ? groundAcceleration : airAcceleration;
            horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, desiredVelocity, acceleration * dt);

            // Jump costs stamina, and is not possible while crouching.
            if (canAct && grounded && !isCrouching && input.JumpPressed)
            {
                if (stamina == null || stamina.TryConsume(jumpCost))
                {
                    verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
                    Jumped?.Invoke();
                }
            }

            verticalVelocity += gravity * dt;

            CollisionFlags flags = controller.Move((horizontalVelocity + Vector3.up * verticalVelocity) * dt);
            if ((flags & CollisionFlags.Above) != 0 && verticalVelocity > 0f)
            {
                verticalVelocity = 0f; // hit the ceiling
            }

            UpdateHeight(dt);
            UpdateRotation(yaw, dt);
        }

        /// <summary>Stops or allows player movement (dialogue, cutscenes). Gravity still applies.</summary>
        public void SetMovementEnabled(bool enabled)
        {
            movementEnabled = enabled;
            if (!enabled)
            {
                horizontalVelocity = Vector3.zero;
                isSprinting = false;
            }
        }

        /// <summary>Moves the player instantly, for checkpoints and story transitions.</summary>
        public void Teleport(Vector3 position, float yaw)
        {
            controller.enabled = false;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            controller.enabled = true;
            horizontalVelocity = Vector3.zero;
            verticalVelocity = 0f;
            if (cameraController != null)
            {
                cameraController.SetLook(yaw, 0f);
            }
        }

        private void UpdateHeight(float dt)
        {
            float targetHeight = isCrouching ? crouchHeight : standHeight;
            if (Mathf.Approximately(currentHeight, targetHeight)) return;

            currentHeight = Mathf.MoveTowards(currentHeight, targetHeight, crouchTransitionSpeed * dt);
            ApplyHeight(currentHeight);
        }

        /// <summary>With a weapon out, Lwano keeps facing where the camera looks (he can walk sideways and back).</summary>
        public bool StrafeMode { get; set; }

        private void UpdateRotation(float yaw, float dt)
        {
            if (StrafeMode && cameraController != null && !cameraController.IsFirstPerson && !cameraController.HasStoryOverride)
            {
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, yaw, 0f), 14f * dt);
                return;
            }
            if (cameraController == null || cameraController.IsFirstPerson)
            {
                transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                return;
            }

            Vector3 flat = horizontalVelocity;
            flat.y = 0f;
            if (flat.sqrMagnitude > 0.04f)
            {
                Quaternion target = Quaternion.LookRotation(flat);
                transform.rotation = Quaternion.Slerp(transform.rotation, target, turnSpeed * dt);
            }
        }

        private void ApplyHeight(float height)
        {
            controller.height = height;
            controller.center = new Vector3(0f, height * 0.5f, 0f);

            if (firstPersonAnchor != null)
            {
                Vector3 p = firstPersonAnchor.localPosition;
                p.y = height - firstPersonAnchorDrop;
                firstPersonAnchor.localPosition = p;
            }

            if (thirdPersonPivot != null)
            {
                Vector3 p = thirdPersonPivot.localPosition;
                p.y = height - thirdPersonPivotDrop;
                thirdPersonPivot.localPosition = p;
            }

            if (bodyVisual != null)
            {
                float ratio = height / standHeight;
                bodyVisual.localScale = new Vector3(bodyBaseScale.x, bodyBaseScale.y * ratio, bodyBaseScale.z);
                bodyVisual.localPosition = new Vector3(bodyBasePosition.x, bodyBasePosition.y * ratio, bodyBasePosition.z);
            }
        }

        private bool HasHeadroom()
        {
            float radius = controller.radius * 0.9f;
            Vector3 origin = transform.position + Vector3.up * (currentHeight - controller.radius);
            float distance = standHeight - currentHeight + 0.05f;
            return !Physics.SphereCast(origin, radius, Vector3.up, out _, distance, ceilingMask, QueryTriggerInteraction.Ignore);
        }
    }
}

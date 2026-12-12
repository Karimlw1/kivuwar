using System;
using UnityEngine;
using UnityEngine.Rendering;
using KivuVita.Player;

namespace KivuVita.Cameras
{
    public enum CameraMode
    {
        FirstPerson,
        ThirdPerson
    }

    /// <summary>
    /// Owns the camera. Handles first-person and third-person views, smooth switching,
    /// third-person wall collision, and story overrides (cutscene shots that temporarily take control).
    /// The camera only changes mode when the player presses the toggle key or a story script asks for it.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class CameraModeController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private PlayerInputReader input;
        [SerializeField] private Transform player;
        [SerializeField] private Transform firstPersonAnchor;
        [SerializeField] private Transform thirdPersonPivot;
        [Tooltip("Body meshes hidden in first person. They still cast shadows.")]
        [SerializeField] private Renderer[] hideInFirstPerson = new Renderer[0];

        [Header("Mode")]
        [SerializeField] private CameraMode startMode = CameraMode.FirstPerson;
        [SerializeField] private bool playerCanToggle = true;
        [SerializeField] private float modeBlendTime = 0.3f;

        [Header("Pitch limits")]
        [SerializeField] private float firstPersonMinPitch = -80f;
        [SerializeField] private float firstPersonMaxPitch = 80f;
        [SerializeField] private float thirdPersonMinPitch = -35f;
        [SerializeField] private float thirdPersonMaxPitch = 70f;

        [Header("Third person")]
        [SerializeField] private float thirdPersonDistance = 3f;
        [SerializeField] private float shoulderOffset = 0.4f;
        [SerializeField] private float collisionRadius = 0.2f;
        [SerializeField] private float minimumDistance = 0.4f;
        [Tooltip("Layers the third-person camera cannot pass through. Exclude the player's layer.")]
        [SerializeField] private LayerMask collisionMask = ~(1 << 2);
        [SerializeField] private float distanceRecoverSpeed = 4f;

        [Header("Field of view")]
        [SerializeField] private float firstPersonFieldOfView = 70f;
        [SerializeField] private float thirdPersonFieldOfView = 60f;

        private Camera cam;
        private float yaw;
        private float pitch;
        private CameraMode mode;
        private float currentDistance;

        private Vector3 blendFromPosition;
        private Quaternion blendFromRotation;
        private float blendFromFieldOfView;
        private float blendProgress = 1f;
        private float blendDuration;

        private Transform storyShot;

        public float Yaw => yaw;
        public float Pitch => pitch;
        public CameraMode Mode => mode;
        public bool IsFirstPerson => mode == CameraMode.FirstPerson;
        public bool HasStoryOverride => storyShot != null;

        public event Action<CameraMode> ModeChanged;

        private void Awake()
        {
            cam = GetComponent<Camera>();
            mode = startMode;
            currentDistance = thirdPersonDistance;
        }

        private void Start()
        {
            if (player != null)
            {
                yaw = player.eulerAngles.y;
            }
            pitch = 0f;
            SnapToDesiredPose();
            ApplyBodyVisibility();
        }

        private void LateUpdate()
        {
            if (!HasStoryOverride)
            {
                if (input != null)
                {
                    Vector2 look = input.LookDelta;
                    yaw = Mathf.Repeat(yaw + look.x, 360f);
                    pitch -= look.y;
                }
                ClampPitch();

                if (input != null && playerCanToggle && input.ToggleViewPressed)
                {
                    SetMode(IsFirstPerson ? CameraMode.ThirdPerson : CameraMode.FirstPerson);
                }
            }

            GetDesiredPose(out Vector3 position, out Quaternion rotation, out float fieldOfView);

            if (blendProgress < 1f)
            {
                blendProgress += Time.deltaTime / Mathf.Max(0.0001f, blendDuration);
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(blendProgress));
                position = Vector3.Lerp(blendFromPosition, position, k);
                rotation = Quaternion.Slerp(blendFromRotation, rotation, k);
                fieldOfView = Mathf.Lerp(blendFromFieldOfView, fieldOfView, k);

                if (blendProgress >= 1f)
                {
                    ApplyBodyVisibility();
                }
            }

            transform.SetPositionAndRotation(position, rotation);
            cam.fieldOfView = fieldOfView;
        }

        /// <summary>Switches between first and third person with a short blend.</summary>
        public void SetMode(CameraMode newMode)
        {
            if (newMode == mode) return;

            BeginBlend(modeBlendTime);
            mode = newMode;
            ClampPitch();

            // Show the body straight away when leaving first person.
            // When entering first person it is hidden at the end of the blend.
            if (mode == CameraMode.ThirdPerson)
            {
                currentDistance = minimumDistance;
                ApplyBodyVisibility();
            }

            ModeChanged?.Invoke(mode);
        }

        /// <summary>Allows or blocks the player's view toggle (for example during scripted moments).</summary>
        public void SetPlayerToggleAllowed(bool allowed)
        {
            playerCanToggle = allowed;
        }

        /// <summary>Sets the look direction directly, for checkpoints and story moments.</summary>
        public void SetLook(float newYaw, float newPitch)
        {
            yaw = Mathf.Repeat(newYaw, 360f);
            pitch = newPitch;
            ClampPitch();
        }

        /// <summary>
        /// Lets a story sequence take the camera. Pass an empty GameObject placed where the shot should be.
        /// Player look input is ignored until ClearStoryOverride is called.
        /// </summary>
        public void SetStoryOverride(Transform shot, float blendTime = 1f)
        {
            if (shot == null) return;
            BeginBlend(blendTime);
            storyShot = shot;
            ApplyBodyVisibility();
        }

        /// <summary>Returns the camera to the player.</summary>
        public void ClearStoryOverride(float blendTime = 1f)
        {
            if (storyShot == null) return;
            BeginBlend(blendTime);
            storyShot = null;
            if (blendProgress >= 1f)
            {
                ApplyBodyVisibility();
            }
        }

        private void GetDesiredPose(out Vector3 position, out Quaternion rotation, out float fieldOfView)
        {
            if (storyShot != null)
            {
                position = storyShot.position;
                rotation = storyShot.rotation;
                fieldOfView = thirdPersonFieldOfView;
                return;
            }

            rotation = Quaternion.Euler(pitch, yaw, 0f);

            if (mode == CameraMode.FirstPerson)
            {
                position = firstPersonAnchor != null ? firstPersonAnchor.position : transform.position;
                fieldOfView = firstPersonFieldOfView;
                return;
            }

            Vector3 pivot = thirdPersonPivot != null ? thirdPersonPivot.position : transform.position;
            Vector3 offset = rotation * new Vector3(shoulderOffset, 0f, -thirdPersonDistance);
            float fullDistance = offset.magnitude;
            Vector3 direction = offset / fullDistance;

            float targetDistance = fullDistance;
            if (Physics.SphereCast(pivot, collisionRadius, direction, out RaycastHit hit, fullDistance, collisionMask, QueryTriggerInteraction.Ignore))
            {
                targetDistance = Mathf.Max(minimumDistance, hit.distance);
            }

            // Pull in instantly when blocked, ease back out when the space clears.
            currentDistance = targetDistance < currentDistance
                ? targetDistance
                : Mathf.MoveTowards(currentDistance, targetDistance, distanceRecoverSpeed * Time.deltaTime);

            position = pivot + direction * currentDistance;
            fieldOfView = thirdPersonFieldOfView;
        }

        private void BeginBlend(float duration)
        {
            blendFromPosition = transform.position;
            blendFromRotation = transform.rotation;
            blendFromFieldOfView = cam != null ? cam.fieldOfView : firstPersonFieldOfView;
            blendDuration = duration;
            blendProgress = duration <= 0f ? 1f : 0f;
        }

        private void SnapToDesiredPose()
        {
            GetDesiredPose(out Vector3 position, out Quaternion rotation, out float fieldOfView);
            transform.SetPositionAndRotation(position, rotation);
            cam.fieldOfView = fieldOfView;
            blendProgress = 1f;
        }

        private void ClampPitch()
        {
            float min = IsFirstPerson ? firstPersonMinPitch : thirdPersonMinPitch;
            float max = IsFirstPerson ? firstPersonMaxPitch : thirdPersonMaxPitch;
            pitch = Mathf.Clamp(pitch, min, max);
        }

        private void ApplyBodyVisibility()
        {
            bool hide = IsFirstPerson && !HasStoryOverride;
            foreach (Renderer r in hideInFirstPerson)
            {
                if (r == null) continue;
                r.shadowCastingMode = hide ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
            }
        }
    }
}

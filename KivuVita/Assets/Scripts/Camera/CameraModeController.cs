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

        [Header("Sprint framing (third person)")]
        [Tooltip("While sprinting the camera moves in and up, framing him from the knees up.")]
        [SerializeField] private bool sprintFraming = true;
        [SerializeField] private float sprintDistance = 1.9f;
        [SerializeField] private float sprintPivotLift = 0.15f;
        [SerializeField] private float sprintFieldOfView = 57f;
        [SerializeField] private float sprintBlendSpeed = 2.5f;

        [Header("Field of view")]
        [SerializeField] private float firstPersonFieldOfView = 70f;
        [SerializeField] private float thirdPersonFieldOfView = 60f;

        private Camera cam;
        private float yaw;
        private float pitch;
        private CameraMode mode;
        private float currentDistance;
        private PlayerMotor motor;
        private float sprintBlend;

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

        /// <summary>0-1, set by the weapons: closer over the shoulder and a narrower view while aiming.</summary>
        public float AimAmount { get; set; }
        public float AimFieldOfView { get; set; } = 42f;
        private float shake;

        /// <summary>A shot pushes the view up (and a little sideways).</summary>
        public void AddRecoil(float upDegrees, float sideDegrees)
        {
            pitch -= upDegrees;
            yaw += sideDegrees;
            ClampPitch();
        }

        /// <summary>Short camera shake (explosions, heavy guns, hits).</summary>
        /// <summary>Settings: added to every field of view (degrees).</summary>
        public static float FovOffset = 0f;

        public void AddShake(float amount) => shake = Mathf.Min(1.2f, shake + amount);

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

            if (shake > 0.001f)
            {
                float t = Time.time * 38f;
                rotation *= Quaternion.Euler((Mathf.PerlinNoise(t, 0.3f) - 0.5f) * 4f * shake, (Mathf.PerlinNoise(0.7f, t) - 0.5f) * 4f * shake, 0f);
                shake = Mathf.MoveTowards(shake, 0f, Time.deltaTime * 2.5f);
            }
            transform.SetPositionAndRotation(position, rotation);
            cam.fieldOfView = fieldOfView + FovOffset;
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
                fieldOfView = Mathf.Lerp(firstPersonFieldOfView, AimFieldOfView, Mathf.SmoothStep(0f, 1f, AimAmount));
                return;
            }

            if (motor == null && player != null) motor = player.GetComponent<PlayerMotor>();
            bool sprinting = sprintFraming && motor != null && motor.IsSprinting && motor.HorizontalSpeed > 2f;
            sprintBlend = Mathf.MoveTowards(sprintBlend, sprinting ? 1f : 0f, sprintBlendSpeed * Time.deltaTime);
            float s = Mathf.SmoothStep(0f, 1f, sprintBlend);

            Vector3 pivot = thirdPersonPivot != null ? thirdPersonPivot.position : transform.position;
            pivot += Vector3.up * (sprintPivotLift * s);
            float distance = Mathf.Lerp(thirdPersonDistance, sprintDistance, s);
            float aim = Mathf.SmoothStep(0f, 1f, AimAmount);
            distance = Mathf.Lerp(distance, 1.35f, aim);
            Vector3 offset = rotation * new Vector3(Mathf.Lerp(shoulderOffset, 0.55f, aim), Mathf.Lerp(0f, 0.08f, aim), -distance);
            float fullDistance = offset.magnitude;
            Vector3 direction = offset / fullDistance;

            // Inside a house (a ceiling or roof above): stay close, with a fatter probe, so the camera never
            // ends up outside a wall, under the floor or above the roof.
            bool indoors = Physics.Raycast(pivot, Vector3.up, 4f, collisionMask, QueryTriggerInteraction.Ignore);
            float probe = indoors ? Mathf.Max(collisionRadius, 0.32f) : collisionRadius;
            if (indoors) fullDistance = Mathf.Min(fullDistance, 1.9f);
            float targetDistance = fullDistance;
            if (Physics.SphereCast(pivot, probe, direction, out RaycastHit hit, fullDistance, collisionMask, QueryTriggerInteraction.Ignore))
            {
                targetDistance = Mathf.Max(minimumDistance, hit.distance);
            }

            // Pull in instantly when blocked, ease back out when the space clears.
            currentDistance = targetDistance < currentDistance
                ? targetDistance
                : Mathf.MoveTowards(currentDistance, targetDistance, distanceRecoverSpeed * Time.deltaTime);

            position = pivot + direction * currentDistance;
            // Under a roof or ceiling: the camera stays below it (never pops out through the roof of a house).
            if (Physics.Raycast(pivot, Vector3.up, out RaycastHit roof, 3f, collisionMask, QueryTriggerInteraction.Ignore))
                position.y = Mathf.Min(position.y, roof.point.y - 0.18f);
            if (indoors) position.y = Mathf.Max(position.y, pivot.y - 0.6f);         // never under the floor
            fieldOfView = Mathf.Lerp(Mathf.Lerp(thirdPersonFieldOfView, sprintFieldOfView, s), AimFieldOfView, aim);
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

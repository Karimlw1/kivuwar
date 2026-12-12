using System.Collections.Generic;
using UnityEngine;
using KivuVita.Environment;
using KivuVita.Items;

namespace KivuVita.Player
{
    /// <summary>
    /// Feeds the movement state into Lwano's Animator: Speed, Crouch, Grounded and Jump.
    /// Also plays one-off actions: picking up items and opening doors.
    /// Any parameter or state missing from the controller is simply skipped.
    /// </summary>
    public class PlayerAnimatorBridge : MonoBehaviour
    {
        [SerializeField] private PlayerMotor motor;
        [SerializeField] private Interactor interactor;
        [SerializeField] private Animator animator;

        [Header("Action states (names of states in the controller)")]
        [SerializeField] private string pickUpState = "Picking Up";
        [SerializeField] private string doorState = "Opening Door Inwards";
        [SerializeField] private float actionFade = 0.1f;
        [Tooltip("Smoothing of the Speed parameter, in seconds. Higher = softer idle/walk/run blends.")]
        [SerializeField] private float speedDamping = 0.15f;
        [Tooltip("Above this speed, actions play on the upper body only so the legs keep moving.")]
        [SerializeField] private float movingThreshold = 0.5f;

        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int TurnHash = Animator.StringToHash("Turn");
        private float lastYaw;
        private static readonly int CrouchHash = Animator.StringToHash("Crouch");
        private static readonly int GroundedHash = Animator.StringToHash("Grounded");
        private static readonly int JumpHash = Animator.StringToHash("Jump");
        private static readonly int CrouchStateHash = Animator.StringToHash("Crouch");

        private readonly HashSet<int> parameters = new HashSet<int>();

        public Animator Animator => animator;

        private void Start()
        {
            CacheParameters();
        }

        private void OnEnable()
        {
            if (motor != null) motor.Jumped += OnJumped;
            if (interactor != null) interactor.Interacted += OnInteracted;
        }

        private void OnDisable()
        {
            if (motor != null) motor.Jumped -= OnJumped;
            if (interactor != null) interactor.Interacted -= OnInteracted;
        }

        private void Update()
        {
            if (!Ready() || motor == null) return;

            if (parameters.Contains(SpeedHash)) animator.SetFloat(SpeedHash, motor.HorizontalSpeed, speedDamping, Time.deltaTime);
            if (parameters.Contains(TurnHash))
            {
                // How fast he is turning while walking: 90 degrees a second = a full arc.
                float yaw = transform.eulerAngles.y;
                float rate = Time.deltaTime > 0f ? Mathf.DeltaAngle(lastYaw, yaw) / Time.deltaTime : 0f;
                lastYaw = yaw;
                float turn = motor.HorizontalSpeed > 0.4f ? Mathf.Clamp(rate / 90f, -1f, 1f) : 0f;
                animator.SetFloat(TurnHash, turn, 0.2f, Time.deltaTime);
            }
            if (parameters.Contains(CrouchHash)) animator.SetBool(CrouchHash, motor.IsCrouching);
            if (parameters.Contains(GroundedHash)) animator.SetBool(GroundedHash, motor.IsGrounded);

            // A full-body action is cancelled as soon as Lwano starts moving.
            if (motor.HorizontalSpeed > movingThreshold && !animator.IsInTransition(0) &&
                animator.GetCurrentAnimatorStateInfo(0).IsTag("Action"))
            {
                string back = motor.IsCrouching && animator.HasState(0, CrouchStateHash) ? "Crouch" : "Locomotion";
                animator.CrossFadeInFixedTime(back, 0.12f, 0);
            }
        }

        /// <summary>Plays a named state (for story scripts: "Scared", "Throw Object"...). Returns false if it does not exist.</summary>
        public bool PlayAction(string stateName)
        {
            if (!Ready() || string.IsNullOrEmpty(stateName)) return false;
            int hash = Animator.StringToHash(stateName);
            bool moving = motor != null && motor.HorizontalSpeed > movingThreshold;

            // Moving: upper body only (layer 1), legs keep walking/running.
            if (moving && animator.layerCount > 1 && animator.HasState(1, hash))
            {
                animator.CrossFadeInFixedTime(hash, actionFade, 1);
                return true;
            }

            // Standing still: full-body version.
            if (animator.HasState(0, hash))
            {
                animator.CrossFadeInFixedTime(hash, actionFade, 0);
                return true;
            }
            if (animator.layerCount > 1 && animator.HasState(1, hash))
            {
                animator.CrossFadeInFixedTime(hash, actionFade, 1);
                return true;
            }
            return false;
        }

        private void OnJumped()
        {
            if (Ready() && parameters.Contains(JumpHash)) animator.SetTrigger(JumpHash);
        }

        private void OnInteracted(IInteractable target)
        {
            if (target is ItemPickup) PlayAction(pickUpState);
            else if (target is Door) PlayAction(doorState);
        }

        private bool Ready()
        {
            return animator != null && animator.runtimeAnimatorController != null && animator.isActiveAndEnabled;
        }

        private void CacheParameters()
        {
            parameters.Clear();
            if (animator == null || animator.runtimeAnimatorController == null) return;
            foreach (AnimatorControllerParameter p in animator.parameters) parameters.Add(p.nameHash);
        }
    }
}

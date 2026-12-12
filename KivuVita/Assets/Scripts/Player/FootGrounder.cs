using UnityEngine;

namespace KivuVita.Player
{
    /// <summary>
    /// Keeps Lwano's feet on the ground. After each animation frame it finds the ground under
    /// the player and shifts the visible model up or down so the lower foot rests on it.
    /// Fixes floating (CharacterController skin width, clip foot height) and sinking, for every
    /// animation. Costs one short raycast per frame. Put it on the model (the object with the Animator).
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class FootGrounder : MonoBehaviour
    {
        [SerializeField] private CharacterController controller;
        [Tooltip("Height of the ankle joint above the sole when standing flat (measured by the setup tool).")]
        [SerializeField] private float ankleHeight = 0.08f;
        [Tooltip("Largest correction allowed, in metres.")]
        [SerializeField] private float maxAdjust = 0.2f;
        [SerializeField] private float adjustSpeed = 12f;
        [SerializeField] private LayerMask groundMask = ~(1 << 2);

        private Animator animator;
        private Transform leftFoot;
        private Transform rightFoot;
        private float baseY;
        private float offset;

        private void Start()
        {
            animator = GetComponent<Animator>();
            if (animator.isHuman)
            {
                leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
            }
            baseY = transform.localPosition.y;
        }

        private void LateUpdate()
        {
            if (leftFoot == null || rightFoot == null || controller == null) return;

            float target = 0f;
            if (controller.isGrounded)
            {
                Vector3 origin = controller.transform.position + Vector3.up * 0.5f;
                if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 1.2f, groundMask, QueryTriggerInteraction.Ignore))
                {
                    // Feet positions without this frame's correction.
                    float lowestAnkle = Mathf.Min(leftFoot.position.y, rightFoot.position.y) - offset;
                    target = Mathf.Clamp(hit.point.y + ankleHeight - lowestAnkle, -maxAdjust, maxAdjust);
                }
            }

            offset = Mathf.Lerp(offset, target, 1f - Mathf.Exp(-adjustSpeed * Time.deltaTime));
            Vector3 p = transform.localPosition;
            p.y = baseY + offset;
            transform.localPosition = p;
        }
    }
}

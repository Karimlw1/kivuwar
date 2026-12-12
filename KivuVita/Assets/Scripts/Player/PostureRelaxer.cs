using UnityEngine;

namespace KivuVita.Player
{
    /// <summary>
    /// Small after-animation correction so Lwano looks relaxed: lowers the collarbones and lets the
    /// upper arms hang slightly closer to the body. Mixamo clips retargeted onto a different skeleton
    /// often end up with shoulders held a little high. Angles are in degrees and can be tuned live.
    /// Put it on the model (the object with the Animator).
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class PostureRelaxer : MonoBehaviour
    {
        [Tooltip("How far the collarbones drop, in degrees (slopes the shoulders down).")]
        [Range(0f, 25f)]
        [SerializeField] private float shoulderDrop = 6f;
        [Tooltip("How far the upper arms move in toward the body, in degrees. Negative moves them out " +
                 "(use it with a big shoulder drop so the shoulders slope but the hands clear the legs).")]
        [Range(-15f, 15f)]
        [SerializeField] private float upperArmDrop = 3f;

        private Transform leftShoulder;
        private Transform rightShoulder;
        private Transform leftUpperArm;
        private Transform rightUpperArm;

        private void Start()
        {
            Animator animator = GetComponent<Animator>();
            if (!animator.isHuman) return;
            leftShoulder = animator.GetBoneTransform(HumanBodyBones.LeftShoulder);
            rightShoulder = animator.GetBoneTransform(HumanBodyBones.RightShoulder);
            leftUpperArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            rightUpperArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
        }

        private void LateUpdate()
        {
            // Rotations around the character's forward axis: positive lowers the left side,
            // negative lowers the right side (character faces its +Z).
            Vector3 forward = transform.forward;
            Drop(leftShoulder, shoulderDrop, forward);
            Drop(rightShoulder, -shoulderDrop, forward);
            Drop(leftUpperArm, upperArmDrop, forward);
            Drop(rightUpperArm, -upperArmDrop, forward);
        }

        private static void Drop(Transform bone, float degrees, Vector3 axis)
        {
            if (bone == null || Mathf.Approximately(degrees, 0f)) return;
            bone.rotation = Quaternion.AngleAxis(degrees, axis) * bone.rotation;
        }
    }
}

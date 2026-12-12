using UnityEngine;

namespace KivuVita.Weapons
{
    /// <summary>
    /// Puts Lwano's hands on the weapon (right hand on the grip, left hand on the front, or on the magazine while
    /// reloading) and turns his head and chest a little towards where he aims. Needs IK Pass on the base layer.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class WeaponIK : MonoBehaviour
    {
        private IWeaponHands loadout;
        private Animator anim;
        private float weight;

        public void Bind(IWeaponHands l) => loadout = l;

        private int ikLayer = -1;

        private void Awake() => anim = GetComponent<Animator>();

        private void OnAnimatorIK(int layerIndex)
        {
            // The hands go on the weapon after the aiming poses: on the Weapon layer when there is one.
            if (ikLayer < 0) { ikLayer = anim.GetLayerIndex("Weapon"); if (ikLayer < 0) ikLayer = 0; }
            if (layerIndex != ikLayer || loadout == null) return;
            Transform r = loadout.GripRight;
            weight = Mathf.MoveTowards(weight, r != null ? 1f : 0f, Time.deltaTime * 6f);
            if (weight <= 0.001f) return;

            WeaponDefinition w = loadout.Current;
            Transform l = loadout.GripLeft;
            Transform root = anim.transform;
            if (r != null)
            {
                anim.SetIKPositionWeight(AvatarIKGoal.RightHand, weight);
                anim.SetIKPosition(AvatarIKGoal.RightHand, r.position);
                anim.SetIKHintPositionWeight(AvatarIKHint.RightElbow, weight * 0.6f);
                anim.SetIKHintPosition(AvatarIKHint.RightElbow, r.position + root.right * 0.25f - root.up * 0.35f - root.forward * 0.15f);
            }
            bool twoHands = l != null && w != null && w.kind != WeaponKind.Melee;
            anim.SetIKPositionWeight(AvatarIKGoal.LeftHand, twoHands ? weight : 0f);
            if (twoHands)
            {
                anim.SetIKPosition(AvatarIKGoal.LeftHand, l.position);
                anim.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, weight * 0.6f);
                anim.SetIKHintPosition(AvatarIKHint.LeftElbow, l.position - root.right * 0.25f - root.up * 0.4f);
            }
            if (w != null && !w.IsMelee)
            {
                Vector3 look = loadout.LookPoint;
                anim.SetLookAtWeight(weight * (loadout.IsAiming ? 0.9f : 0.5f), 0.35f, 0.8f, 0.5f, 0.6f);
                anim.SetLookAtPosition(look);
            }
        }
    }
}

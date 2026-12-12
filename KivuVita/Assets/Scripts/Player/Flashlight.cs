using UnityEngine;
using KivuVita.Items;
using KivuVita.UI;

namespace KivuVita.Player
{
    /// <summary>
    /// Press F to turn the flashlight on or off. Only works while a flashlight is in the inventory.
    /// The light itself is a spot light on the camera, so it points where the player looks.
    /// </summary>
    public class Flashlight : MonoBehaviour
    {
        [SerializeField] private PlayerInputReader input;
        [SerializeField] private Inventory inventory;
        [SerializeField] private Light spotLight;
        [SerializeField] private string requiredItemId = "flashlight";

        [Header("Audio (optional)")]
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip clickClip;

        public bool IsOn => spotLight != null && spotLight.enabled;

        private Transform lightHome;
        private Vector3 homeLocalPos;
        private Quaternion homeLocalRot;
        private Cameras.CameraModeController cam;
        private Animator body;

        private void Start()
        {
            SetOn(false);
            if (spotLight != null) { lightHome = spotLight.transform.parent; homeLocalPos = spotLight.transform.localPosition; homeLocalRot = spotLight.transform.localRotation; }
            cam = FindFirstObjectByType<Cameras.CameraModeController>();
            body = GetComponentInChildren<Animator>();
        }

        /// <summary>
        /// Third person: the torch is held in front of Lwano's chest, so it lights the way and not his own back.
        /// First person: it stays on the camera.
        /// </summary>
        private void LateUpdate()
        {
            if (spotLight == null || cam == null) return;
            Transform l = spotLight.transform;
            if (cam.IsFirstPerson || body == null)
            {
                if (l.parent != lightHome) { l.SetParent(lightHome, false); l.localPosition = homeLocalPos; l.localRotation = homeLocalRot; }
                return;
            }
            if (l.parent != null) l.SetParent(null, true);
            Transform chest = body.isHuman ? (body.GetBoneTransform(HumanBodyBones.UpperChest) ?? body.GetBoneTransform(HumanBodyBones.Chest)) : null;
            Vector3 look = cam.transform.forward;
            Vector3 flat = new Vector3(look.x, 0f, look.z).normalized;
            Vector3 from = (chest != null ? chest.position : transform.position + Vector3.up * 1.35f) + flat * 0.45f + transform.right * 0.18f;
            l.SetPositionAndRotation(from, Quaternion.LookRotation(look));
        }

        private void Update()
        {
            if (input != null && input.FlashlightPressed)
            {
                Toggle();
            }

            // Dropped the flashlight while it was on.
            if (IsOn && inventory != null && !inventory.Contains(requiredItemId))
            {
                SetOn(false);
            }
        }

        public void Toggle()
        {
            if (inventory != null && !inventory.Contains(requiredItemId))
            {
                HudMessages.Show("msg.no_flashlight");
                return;
            }

            SetOn(!IsOn);
            if (audioSource != null && clickClip != null)
            {
                audioSource.PlayOneShot(clickClip);
            }
        }

        public void SetOn(bool on)
        {
            if (spotLight != null) spotLight.enabled = on;
        }
    }
}

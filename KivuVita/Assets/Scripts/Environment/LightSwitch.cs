using UnityEngine;
using KivuVita.Player;

namespace KivuVita.Environment
{
    /// <summary>
    /// A wall switch that turns one or more lights on and off.
    /// Story scripts can cut the power with SetPower(false): the switch then clicks but nothing happens.
    /// </summary>
    public class LightSwitch : MonoBehaviour, IInteractable
    {
        [SerializeField] private Light[] lights = new Light[0];
        [SerializeField] private bool isOn = true;
        [SerializeField] private bool hasPower = true;

        [Header("Prompt keys")]
        [SerializeField] private string turnOnKey = "interact.light.on";
        [SerializeField] private string turnOffKey = "interact.light.off";
        [SerializeField] private string noPowerKey = "interact.light.nopower";

        [Header("Audio (optional)")]
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip clickClip;

        public bool IsOn => isOn;
        public bool HasPower => hasPower;

        private void Start()
        {
            Apply();
        }

        public string GetPromptKey()
        {
            if (!hasPower) return noPowerKey;
            return isOn ? turnOffKey : turnOnKey;
        }

        public bool CanInteract(Interactor interactor) => true;

        public void Interact(Interactor interactor)
        {
            if (audioSource != null && clickClip != null)
            {
                audioSource.PlayOneShot(clickClip);
            }

            if (!hasPower) return;

            isOn = !isOn;
            Apply();
        }

        public void SetPower(bool powered)
        {
            hasPower = powered;
            Apply();
        }

        private void Apply()
        {
            bool lit = isOn && hasPower;
            foreach (Light l in lights)
            {
                if (l != null) l.enabled = lit;
            }
        }
    }
}

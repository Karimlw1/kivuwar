using UnityEngine;
using UnityEngine.InputSystem;
using KivuVita.Localization;
using KivuVita.Player;

namespace KivuVita.Story
{
    /// <summary>
    /// The family's letter on the table in their house. E (gamepad: A) when close to it, or looking at the table,
    /// while the objective is "read the letter".
    /// </summary>
    public class FamilyLetter : MonoBehaviour, IInteractable, IPromptText
    {
        [SerializeField] private float reach = 1.9f;
        private float hintAt;

        public string GetPromptKey() => "interact.letter";
        public string GetPromptText() => Loc.Get("interact.letter");
        public bool CanInteract(Interactor interactor) => Ready;
        public void Interact(Interactor interactor) { if (Ready) Read(); }

        private static bool Ready => ObjectiveManager.Instance != null && ObjectiveManager.Instance.IsCurrent("read_letter") && ActOneNight.Instance != null;

        private void Update()
        {
            if (!Ready) return;
            GameObject p = GameObject.FindWithTag("Player");
            if (p == null) return;
            Vector3 d = p.transform.position - transform.position; d.y = 0f;
            if (d.magnitude > reach) return;
            if (Time.unscaledTime > hintAt) { UI.HudMessages.ShowText(Loc.Get("hint.read_letter")); hintAt = Time.unscaledTime + 2.5f; }
            var k = Keyboard.current; var g = Gamepad.current;
            if ((k != null && k.eKey.wasPressedThisFrame) || (g != null && g.buttonSouth.wasPressedThisFrame)) Read();
        }

        private void Read() { if (ActOneNight.Instance != null) ActOneNight.Instance.ReadFamilyLetter(); }
    }
}

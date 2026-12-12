using UnityEngine;
using KivuVita.Items;
using KivuVita.Localization;
using KivuVita.Player;

namespace KivuVita.Combat
{
    /// <summary>On each bandit: E = hand over your things (only while they are demanding).</summary>
    public class BanditDemand : MonoBehaviour, IInteractable, IPromptText
    {
        public string GetPromptKey() => "interact.handover";
        public string GetPromptText() => Loc.Get("interact.handover");
        public bool CanInteract(Interactor interactor) => BanditGangs.Instance != null && BanditGangs.Instance.Demanding;
        public void Interact(Interactor interactor)
        {
            Inventory inv = interactor != null ? interactor.GetComponentInParent<Inventory>() : null;
            if (inv == null) inv = FindFirstObjectByType<Inventory>();
            BanditGangs.Instance.HandOver(inv);
        }
    }
}

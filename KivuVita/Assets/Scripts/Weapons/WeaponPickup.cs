using UnityEngine;
using KivuVita.Localization;
using KivuVita.Player;

namespace KivuVita.Weapons
{
    /// <summary>A weapon lying around: E takes it ("Take AK-47 - tier 2"). Extra loose rounds can come with it.</summary>
    public class WeaponPickup : MonoBehaviour, IInteractable, IPromptText
    {
        [SerializeField] private WeaponDefinition weapon;
        [Tooltip("Rounds in the magazine (-1 = full).")]
        [SerializeField] private int ammoInMag = -1;
        [SerializeField] private int looseRounds;

        public void Setup(WeaponDefinition w, int mag, int loose)
        {
            weapon = w; ammoInMag = mag; looseRounds = loose;
        }

        public string GetPromptKey() => "interact.take";

        public string GetPromptText()
        {
            if (weapon == null) return Loc.Get("interact.take");
            return $"{Loc.Get("interact.take")} {Loc.Get(weapon.nameKey)}  <size=70%>({Loc.Get("weapon.tier")} {weapon.tier})</size>";
        }

        public bool CanInteract(Interactor interactor) => weapon != null;

        public void Interact(Interactor interactor)
        {
            WeaponLoadout loadout = interactor.GetComponentInParent<WeaponLoadout>();
            if (loadout == null) loadout = FindFirstObjectByType<WeaponLoadout>();
            if (loadout == null) return;
            loadout.Pickup(weapon, ammoInMag, transform.position);
            if (looseRounds > 0 && weapon.UsesAmmo)
            {
                var ammo = Resources.Load<KivuVita.Items.ItemDefinition>("Items/Item_" + weapon.ammoItemId);
                var inv = interactor.GetComponentInParent<KivuVita.Items.Inventory>();
                if (inv == null) inv = FindFirstObjectByType<KivuVita.Items.Inventory>();
                if (ammo != null && inv != null) inv.TryAdd(ammo, looseRounds);
            }
            Destroy(gameObject);
        }

        /// <summary>Drops a weapon in the world (it falls and can be picked up again).</summary>
        public static WeaponPickup Spawn(WeaponDefinition w, int inMag, Vector3 position, Quaternion rotation)
        {
            var go = new GameObject("Pickup_" + w.id);
            go.transform.SetPositionAndRotation(position, rotation);
            if (w.model != null)
            {
                GameObject m = Instantiate(w.model, go.transform);
                m.transform.localPosition = Vector3.zero;
                m.transform.localRotation = Quaternion.identity;
            }
            Bounds b = new Bounds(position, Vector3.one * 0.2f);
            bool first = true;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
            {
                if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
            }
            BoxCollider c = go.AddComponent<BoxCollider>();
            c.center = go.transform.InverseTransformPoint(b.center);
            Vector3 size = go.transform.InverseTransformVector(b.size);
            c.size = new Vector3(Mathf.Max(0.05f, Mathf.Abs(size.x)), Mathf.Max(0.05f, Mathf.Abs(size.y)), Mathf.Max(0.05f, Mathf.Abs(size.z)));
            Rigidbody rb = go.AddComponent<Rigidbody>();
            rb.mass = 3f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            var p = go.AddComponent<WeaponPickup>();
            p.Setup(w, inMag, 0);
            return p;
        }
    }
}
